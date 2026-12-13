namespace FleetAssistant.Api.Dtos;

public record DocumentUploadResult(int Id, string FileName, int ChunkCount);
public record DocumentDto(int Id, string FileName, DateTime UploadedAt, int ChunkCount);
public record DocumentFile(string FileName, string ContentType, byte[] Content);
