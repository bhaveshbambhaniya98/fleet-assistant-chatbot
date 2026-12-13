namespace FleetAssistant.Api.Entities;

public static class Roles
{
    public const string Admin = "Admin";
    public const string Employee = "Employee";
}

public class User
{
    public int Id { get; set; }
    public string Name { get; set; } = "";
    public string Email { get; set; } = "";
    public string PasswordHash { get; set; } = "";
    public string Role { get; set; } = Roles.Employee;
    public DateTime CreatedAt { get; set; }
}

public class Vehicle
{
    public int Id { get; set; }
    public string VehicleNo { get; set; } = "";
    public string Type { get; set; } = "";
    public decimal CapacityTons { get; set; }
    public bool IsActive { get; set; } = true;
    public List<Trip> Trips { get; set; } = new();
    public List<FuelEntry> FuelEntries { get; set; } = new();
}

public class Trip
{
    public int Id { get; set; }
    public int VehicleId { get; set; }
    public Vehicle? Vehicle { get; set; }
    public string LrNo { get; set; } = "";
    public string FromCity { get; set; } = "";
    public string ToCity { get; set; } = "";
    public DateTime StartDate { get; set; }
    public DateTime? EndDate { get; set; }
    public decimal DistanceKm { get; set; }
}

public class FuelEntry
{
    public int Id { get; set; }
    public int VehicleId { get; set; }
    public Vehicle? Vehicle { get; set; }
    public int? TripId { get; set; }
    public Trip? Trip { get; set; }
    public string PumpName { get; set; } = "";
    public decimal Litres { get; set; }
    public decimal Amount { get; set; }
    public DateTime EntryDate { get; set; }
}

public class Conversation
{
    public int Id { get; set; }
    public int UserId { get; set; }
    public User? User { get; set; }
    public string Title { get; set; } = "";
    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }
    public List<Message> Messages { get; set; } = new();
}

public class Message
{
    public int Id { get; set; }
    public int ConversationId { get; set; }
    public Conversation? Conversation { get; set; }
    public string Role { get; set; } = "user";
    public string Content { get; set; } = "";
    public string? Sources { get; set; }
    /// <summary>JSON array of the tool calls (and their results) behind an assistant answer, replayed in later prompts.</summary>
    public string? ToolCalls { get; set; }
    public DateTime CreatedAt { get; set; }
}

public class Document
{
    public int Id { get; set; }
    public string FileName { get; set; } = "";
    public string ContentType { get; set; } = "";
    public int UploadedByUserId { get; set; }
    public User? UploadedBy { get; set; }
    public DateTime UploadedAt { get; set; }
    public int ChunkCount { get; set; }
    /// <summary>The original uploaded file, for viewing and downloading. Null for documents uploaded before this was stored.</summary>
    public byte[]? Content { get; set; }
    public List<DocumentChunk> Chunks { get; set; } = new();
}

public class DocumentChunk
{
    public int Id { get; set; }
    public int DocumentId { get; set; }
    public Document? Document { get; set; }
    public int ChunkIndex { get; set; }
    public string Text { get; set; } = "";
    /// <summary>JSON array of floats.</summary>
    public string Embedding { get; set; } = "";
}

public static class ReportStatus
{
    public const string PendingApproval = "PendingApproval";
    public const string Approved = "Approved";
    public const string Rejected = "Rejected";
}

public class Report
{
    public int Id { get; set; }
    /// <summary>"YYYY-MM".</summary>
    public string Month { get; set; } = "";
    /// <summary>Markdown produced by the agent.</summary>
    public string Content { get; set; } = "";
    public string Status { get; set; } = ReportStatus.PendingApproval;
    public int CreatedByUserId { get; set; }
    public User? CreatedBy { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime? ReviewedAt { get; set; }
}
