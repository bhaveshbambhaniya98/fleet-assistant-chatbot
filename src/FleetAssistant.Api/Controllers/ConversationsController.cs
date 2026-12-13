using FleetAssistant.Api.Dtos;
using FleetAssistant.Api.Services;
using Microsoft.AspNetCore.Mvc;

namespace FleetAssistant.Api.Controllers;

[ApiController]
[Route("api/conversations")]
public class ConversationsController(ConversationService conversations, ICurrentUser currentUser) : ControllerBase
{
    [HttpGet]
    public Task<List<ConversationDto>> List(CancellationToken ct) => conversations.ListAsync(currentUser.Id, ct);

    [HttpGet("{id:int}/messages")]
    public Task<List<MessageDto>> Messages(int id, CancellationToken ct) => conversations.GetMessagesAsync(currentUser.Id, id, ct);

    [HttpDelete("{id:int}")]
    public async Task<IActionResult> Delete(int id, CancellationToken ct)
    {
        await conversations.DeleteAsync(currentUser.Id, id, ct);
        return NoContent();
    }
}
