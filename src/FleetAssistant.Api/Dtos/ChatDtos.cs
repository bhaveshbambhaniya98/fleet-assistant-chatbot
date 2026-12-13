namespace FleetAssistant.Api.Dtos;

public record ChatRequest(int? ConversationId, string Message);
public record ChatResponse(int? ConversationId, string Answer, string[] Sources);
