namespace MindMapTogether.Domain.Documents;

public enum DocumentStatus { Uploading, Processing, Ready, Failed }

public sealed record DocumentInfo(
    string Id,
    string TenantId,
    string MapId,
    string FileName,
    string BlobPath,
    long SizeBytes,
    DocumentStatus Status,
    string? Error,
    DateTimeOffset UploadedAt);
