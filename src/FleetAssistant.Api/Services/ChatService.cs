using System.Diagnostics;
using FleetAssistant.Api.AI;
using FleetAssistant.Api.Options;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Options;

namespace FleetAssistant.Api.Services;

public class AiUnavailableException(string message, Exception? inner = null) : Exception(message, inner);

/// <summary>
/// Phase 1: single-turn, stateless chat. Conversation persistence, history and auth arrive in phase 2.
/// </summary>
public class ChatService(IChatClient chatClient, FleetTools fleetTools, IOptions<AiOptions> aiOptions,
    TimeProvider time, ILogger<ChatService> logger)
{
    public async Task<string> AskAsync(string question, CancellationToken ct)
    {
        var opts = aiOptions.Value;
        List<ChatMessage> messages =
        [
            new(ChatRole.System, SystemPrompts.Chat(time.GetUtcNow().UtcDateTime)),
            new(ChatRole.User, question.Trim()),
        ];
        var chatOptions = new ChatOptions { Tools = [.. fleetTools.AsAIFunctions()] };

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(opts.RequestTimeoutSeconds));
        var sw = Stopwatch.StartNew();
        try
        {
            var response = await chatClient.GetResponseAsync(messages, chatOptions, timeout.Token);
            var tools = response.Messages.SelectMany(m => m.Contents).OfType<FunctionCallContent>().Select(c => c.Name).ToList();
            logger.LogInformation("Chat answered in {Ms} ms; tools: {Tools}; tokens in/out: {In}/{Out}",
                sw.ElapsedMilliseconds, string.Join(",", tools), response.Usage?.InputTokenCount, response.Usage?.OutputTokenCount);
            return response.Text;
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            throw new AiUnavailableException("The AI service is not responding. Please try again.");
        }
        catch (System.ClientModel.ClientResultException ex)
        {
            logger.LogError(ex, "AI provider returned status {Status}", ex.Status);
            throw new AiUnavailableException("The AI service is not responding. Please try again.", ex);
        }
    }
}
