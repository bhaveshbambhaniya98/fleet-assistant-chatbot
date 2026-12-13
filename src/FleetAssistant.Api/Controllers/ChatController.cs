using FleetAssistant.Api.Dtos;
using FleetAssistant.Api.Services;
using Microsoft.AspNetCore.Mvc;

namespace FleetAssistant.Api.Controllers;

[ApiController]
[Route("api/chat")]
public class ChatController(ChatService chat) : ControllerBase
{
    // Phase 1: no auth yet (added in phase 2).
    [HttpPost]
    public async Task<ActionResult<ChatResponse>> Post(ChatRequest request, CancellationToken ct)
    {
        var message = request.Message?.Trim() ?? "";
        if (message.Length is 0 or > 2000)
            return ValidationProblem(new ValidationProblemDetails(new Dictionary<string, string[]>
                { ["message"] = ["Message must be 1-2000 characters."] }));
        try
        {
            var answer = await chat.AskAsync(message, ct);
            return new ChatResponse(request.ConversationId, answer, []);
        }
        catch (AiUnavailableException ex)
        {
            return Problem(ex.Message, statusCode: StatusCodes.Status503ServiceUnavailable);
        }
    }
}
