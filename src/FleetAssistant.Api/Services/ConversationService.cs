using System.Text.Json;
using FleetAssistant.Api.Data;
using FleetAssistant.Api.Dtos;
using FleetAssistant.Api.Entities;
using Microsoft.EntityFrameworkCore;

namespace FleetAssistant.Api.Services;

public class ConversationService(FleetDbContext db)
{
    public async Task<List<ConversationDto>> ListAsync(int userId, CancellationToken ct) =>
        await db.Conversations.AsNoTracking()
            .Where(c => c.UserId == userId)
            .OrderByDescending(c => c.UpdatedAt)
            .Select(c => new ConversationDto(c.Id, c.Title, c.UpdatedAt))
            .ToListAsync(ct);

    public async Task<List<MessageDto>> GetMessagesAsync(int userId, int conversationId, CancellationToken ct)
    {
        await GetOwnedAsync(userId, conversationId, ct);
        var rows = await db.Messages.AsNoTracking()
            .Where(m => m.ConversationId == conversationId)
            .OrderBy(m => m.CreatedAt).ThenBy(m => m.Id)
            .ToListAsync(ct);
        return rows.Select(m => new MessageDto(m.Id, m.Role, m.Content, ParseSources(m.Sources), m.CreatedAt)).ToList();
    }

    public async Task DeleteAsync(int userId, int conversationId, CancellationToken ct)
    {
        var conversation = await GetOwnedAsync(userId, conversationId, ct);
        db.Conversations.Remove(conversation);
        await db.SaveChangesAsync(ct);
    }

    /// <summary>Returns the conversation, or throws 404 if it does not exist or belongs to another user.</summary>
    public async Task<Conversation> GetOwnedAsync(int userId, int conversationId, CancellationToken ct) =>
        await db.Conversations.FirstOrDefaultAsync(c => c.Id == conversationId && c.UserId == userId, ct)
        ?? throw new NotFoundException("Conversation not found.");

    public static string[]? ParseSources(string? json) =>
        string.IsNullOrEmpty(json) ? null : JsonSerializer.Deserialize<string[]>(json);
}
