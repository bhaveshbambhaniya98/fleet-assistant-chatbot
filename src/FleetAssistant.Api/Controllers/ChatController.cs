using FleetAssistant.Api.Dtos;
using FleetAssistant.Api.Services;
using FluentValidation;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.Mvc;

namespace FleetAssistant.Api.Controllers;

[ApiController]
[Route("api/chat")]
public class ChatController(ChatService chat, ICurrentUser currentUser, IValidator<ChatRequest> validator,
    ILogger<ChatController> logger) : ControllerBase
{
    public const string ConversationIdHeader = "X-Conversation-Id";
    public const string SourcesHeader = "X-Sources";

    [HttpPost]
    public async Task<ChatResponse> Post(ChatRequest request, CancellationToken ct)
    {
        await validator.ValidateOrThrowAsync(request, ct);
        var prepared = await chat.PrepareAsync(currentUser.Id, request.ConversationId, request.Message, ct);
        var (answer, sources) = await chat.CompleteAsync(currentUser.Id, prepared, ct);
        Response.Headers[SourcesHeader] = string.Join(",", sources);
        return new ChatResponse(prepared.ConversationId, answer, sources);
    }

    /// <summary>Streams the answer as text/plain. New conversations get their id in X-Conversation-Id.</summary>
    [HttpPost("stream")]
    public async Task Stream(ChatRequest request, CancellationToken ct)
    {
        await validator.ValidateOrThrowAsync(request, ct);
        // The conversation is created and the question saved before anything is streamed.
        var prepared = await chat.PrepareAsync(currentUser.Id, request.ConversationId, request.Message, ct);

        Response.Headers[ConversationIdHeader] = prepared.ConversationId.ToString();
        Response.ContentType = "text/plain; charset=utf-8";
        HttpContext.Features.Get<IHttpResponseBodyFeature>()?.DisableBuffering();

        await using var updates = chat.StreamAsync(currentUser.Id, prepared, ct).GetAsyncEnumerator(ct);
        var started = false;
        while (true)
        {
            try
            {
                if (!await updates.MoveNextAsync()) break;
            }
            catch (AiUnavailableException) when (!started)
            {
                throw; // nothing sent yet: the middleware returns a 503 problem response
            }
            catch (AiUnavailableException ex)
            {
                // Headers are already sent; the client sees a truncated stream and reloads messages.
                logger.LogWarning(ex, "AI failed mid-stream for conversation {ConversationId}", prepared.ConversationId);
                return;
            }

            try
            {
                await Response.WriteAsync(updates.Current, ct);
                await Response.Body.FlushAsync(ct);
                started = true;
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                // Client went away. Keep enumerating with the cancelled token so the service stops the
                // model and saves the partial answer.
            }
        }
    }
}
