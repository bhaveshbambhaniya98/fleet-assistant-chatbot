using System.ClientModel;
using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Text;
using FleetAssistant.Api.AI;
using FleetAssistant.Api.Data;
using FleetAssistant.Api.Entities;
using FleetAssistant.Api.Options;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Options;

namespace FleetAssistant.Api.Services;

/// <summary>A conversation with the user's new question saved, ready to send to the model.</summary>
public record PreparedChat(int ConversationId, List<ChatMessage> Messages);

public class ChatService(
    FleetDbContext db,
    ConversationService conversations,
    IChatClient chatClient,
    FleetTools fleetTools,
    DocumentTools documentTools,
    DocumentSourceCollector sources,
    IOptions<AiOptions> aiOptions,
    TimeProvider time,
    ILogger<ChatService> logger)
{
    public const string Interrupted = " [interrupted]";
    public static readonly TimeSpan RateLimitRetryDelay = TimeSpan.FromSeconds(2);

    /// <summary>
    /// Steps 1-3 of the chat flow: load or create the conversation (checking ownership), save the
    /// user message, and build system prompt + recent history + the new question.
    /// </summary>
    public async Task<PreparedChat> PrepareAsync(int userId, int? conversationId, string message, CancellationToken ct)
    {
        message = message.Trim();
        var now = time.GetUtcNow().UtcDateTime;
        Conversation conversation;
        if (conversationId is { } id)
        {
            conversation = await conversations.GetOwnedAsync(userId, id, ct);
        }
        else
        {
            conversation = new Conversation
            {
                UserId = userId,
                Title = message.Length > 60 ? message[..60] : message,
                CreatedAt = now,
            };
            db.Conversations.Add(conversation);
        }

        // History is loaded before the new message is saved, so it holds only earlier turns.
        var history = conversation.Id == 0
            ? []
            : await db.Messages.AsNoTracking()
                .Where(m => m.ConversationId == conversation.Id)
                .OrderByDescending(m => m.CreatedAt).ThenByDescending(m => m.Id)
                .Take(aiOptions.Value.MaxHistoryMessages)
                .ToListAsync(ct);
        history.Reverse();

        conversation.UpdatedAt = now;
        conversation.Messages.Add(new Message { Role = "user", Content = message, CreatedAt = now });
        await db.SaveChangesAsync(ct);

        List<ChatMessage> messages = [new(ChatRole.System, SystemPrompts.Chat(now))];
        foreach (var m in history)
        {
            if (m.Role == "assistant")
                // Replaying earlier tool calls matters: without them small models copy the pattern
                // "answer directly" and invent figures for follow-up questions.
                messages.AddRange(ToolCallLog.ToMessages(m.ToolCalls));
            messages.Add(new ChatMessage(m.Role == "assistant" ? ChatRole.Assistant : ChatRole.User, m.Content));
        }
        messages.Add(new ChatMessage(ChatRole.User, message));
        return new PreparedChat(conversation.Id, messages);
    }

    public async Task<(string Answer, string[] Sources)> CompleteAsync(int userId, PreparedChat chat, CancellationToken ct)
    {
        var sw = Stopwatch.StartNew();
        using var timeout = TimeoutToken(ct);
        ChatResponse response;
        try
        {
            response = await WithRateLimitRetry(() => chatClient.GetResponseAsync(chat.Messages, ChatOptions(), timeout.Token), timeout.Token);
        }
        catch (Exception ex) when (IsAiFailure(ex, ct))
        {
            throw Unavailable(ex);
        }

        var log = new ToolCallLog();
        foreach (var content in response.Messages.SelectMany(m => m.Contents)) log.Add(content);
        Log(userId, chat.ConversationId, log.Names, sw, response.Usage);
        await SaveAssistantAsync(chat.ConversationId, response.Text, sources.Names, log, CancellationToken.None);
        return (response.Text, sources.Names);
    }

    /// <summary>
    /// Streams answer text. If the caller cancels (client disconnected), stops calling the model and
    /// saves what was produced with " [interrupted]" appended. If the AI fails, nothing is saved.
    /// </summary>
    public async IAsyncEnumerable<string> StreamAsync(int userId, PreparedChat chat, [EnumeratorCancellation] CancellationToken ct)
    {
        var sw = Stopwatch.StartNew();
        var answer = new StringBuilder();
        var log = new ToolCallLog();
        UsageDetails? usage = null;
        using var timeout = TimeoutToken(ct);

        await using var stream = OpenStream(chat, timeout.Token).GetAsyncEnumerator(timeout.Token);
        var interrupted = false;
        while (true)
        {
            ChatResponseUpdate update;
            try
            {
                if (!await stream.MoveNextAsync()) break;
                update = stream.Current;
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                interrupted = true;
                break;
            }
            catch (Exception ex) when (IsAiFailure(ex, ct))
            {
                throw Unavailable(ex);
            }

            foreach (var content in update.Contents)
            {
                log.Add(content);
                if (content is UsageContent u) usage = u.Details;
            }
            if (!string.IsNullOrEmpty(update.Text))
            {
                answer.Append(update.Text);
                yield return update.Text;
            }
        }

        Log(userId, chat.ConversationId, log.Names, sw, usage);
        if (interrupted) answer.Append(Interrupted);
        await SaveAssistantAsync(chat.ConversationId, answer.ToString(), sources.Names, log, CancellationToken.None);
    }

    private async IAsyncEnumerable<ChatResponseUpdate> OpenStream(PreparedChat chat, [EnumeratorCancellation] CancellationToken ct)
    {
        // A 429 can only be retried before any text has been sent to the client.
        var started = false;
        for (var attempt = 0; ; attempt++)
        {
            var enumerator = chatClient.GetStreamingResponseAsync(chat.Messages, ChatOptions(), ct).GetAsyncEnumerator(ct);
            try
            {
                while (true)
                {
                    bool hasNext;
                    try
                    {
                        hasNext = await enumerator.MoveNextAsync();
                    }
                    catch (ClientResultException ex) when (ex.Status == 429 && attempt == 0 && !started)
                    {
                        logger.LogWarning("AI provider rate limited the request; retrying once");
                        break;
                    }
                    if (!hasNext) yield break;
                    started = true;
                    yield return enumerator.Current;
                }
            }
            finally
            {
                await enumerator.DisposeAsync();
            }
            await Task.Delay(RateLimitRetryDelay, ct);
        }
    }

    private async Task<T> WithRateLimitRetry<T>(Func<Task<T>> call, CancellationToken ct)
    {
        try
        {
            return await call();
        }
        catch (ClientResultException ex) when (ex.Status == 429)
        {
            logger.LogWarning("AI provider rate limited the request; retrying once");
            await Task.Delay(RateLimitRetryDelay, ct);
            return await call();
        }
    }

    private ChatOptions ChatOptions() => new() { Tools = [.. fleetTools.AsAIFunctions(), documentTools.AsAIFunction()] };

    private CancellationTokenSource TimeoutToken(CancellationToken ct)
    {
        var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        cts.CancelAfter(TimeSpan.FromSeconds(aiOptions.Value.RequestTimeoutSeconds));
        return cts;
    }

    /// <summary>Timeouts, provider HTTP errors and connection failures; not a cancellation by the caller.</summary>
    private static bool IsAiFailure(Exception ex, CancellationToken callerToken) =>
        !callerToken.IsCancellationRequested &&
        ex is OperationCanceledException or ClientResultException or HttpRequestException;

    private AiUnavailableException Unavailable(Exception ex)
    {
        if (ex is ClientResultException { Status: 401 or 403 } auth)
            logger.LogError(auth, "AI provider rejected the credentials (status {Status}); check AI configuration", auth.Status);
        else
            logger.LogError(ex, "AI provider call failed");
        return new AiUnavailableException(ex);
    }

    private async Task SaveAssistantAsync(int conversationId, string content, string[] sourceNames, ToolCallLog log, CancellationToken ct)
    {
        var now = time.GetUtcNow().UtcDateTime;
        db.Messages.Add(new Message
        {
            ConversationId = conversationId,
            Role = "assistant",
            Content = content,
            Sources = sourceNames.Length == 0 ? null : System.Text.Json.JsonSerializer.Serialize(sourceNames),
            ToolCalls = log.ToJson(),
            CreatedAt = now,
        });
        var conversation = await db.Conversations.FirstAsync(c => c.Id == conversationId, ct);
        conversation.UpdatedAt = now;
        await db.SaveChangesAsync(ct);
    }

    private void Log(int userId, int conversationId, IEnumerable<string> tools, Stopwatch sw, UsageDetails? usage) =>
        logger.LogInformation(
            "Chat user {UserId} conversation {ConversationId}: tools [{Tools}], {Ms} ms, tokens in/out {In}/{Out}",
            userId, conversationId, string.Join(",", tools), sw.ElapsedMilliseconds, usage?.InputTokenCount, usage?.OutputTokenCount);
}
