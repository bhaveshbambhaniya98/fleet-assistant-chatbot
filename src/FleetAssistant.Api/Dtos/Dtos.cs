namespace FleetAssistant.Api.Dtos;

public record LoginRequest(string Email, string Password);
public record UserDto(int Id, string Name, string Email, string Role);
public record LoginResponse(string Token, DateTime ExpiresAt, UserDto User);

public record ConversationDto(int Id, string Title, DateTime UpdatedAt);
public record MessageDto(int Id, string Role, string Content, string[]? Sources, DateTime CreatedAt);

public record VehicleDto(int Id, string VehicleNo, string Type);

/// <summary>Request for the phase 4 monthly report; its validator exists from phase 2.</summary>
public record MonthlyReportRequest(string Month);

public record ReportDto(int Id, string Month, string Content, string Status, DateTime CreatedAt, DateTime? ReviewedAt);
public record ReportStatusDto(int Id, string Status);
