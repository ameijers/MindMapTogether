using MindMapTogether.Application.Documents;
using MindMapTogether.Domain.Documents;
using MindMapTogether.Domain.Maps;

namespace MindMapTogether.Api.Contracts;

/// <param name="IsAvailable">False when the services for documents are not set up.</param>
/// <param name="IsInternetAvailable">Whether the owner can let the agents search the internet.</param>
public sealed record DocumentListResponse(
    bool IsAvailable, bool IsInternetAvailable, int MaxFileMegabytes, int MaxDocuments, int MaxPages, IReadOnlyList<DocumentResponse> Documents);

/// <param name="HasText">Whether the text can be read, also while the document is being read again.</param>
public sealed record DocumentResponse(
    string Id,
    DocumentKind Kind,
    DocumentFormat Format,
    string Title,
    string? Url,
    long SizeBytes,
    DocumentStatus Status,
    string? Error,
    bool HasText,
    int? PageCount,
    bool IsTruncated,
    Actor AddedBy,
    DateTimeOffset AddedAt,
    DateTimeOffset? ReadAt)
{
    public static DocumentResponse From(DocumentInfo document) => new(
        document.Id, document.Kind, document.Format, document.Title, document.Url, document.SizeBytes, document.Status,
        document.Error, document.HasText(), document.PageCount, document.IsTruncated, document.AddedBy,
        document.AddedAt, document.ReadAt);
}

public sealed record DocumentTextResponse(DocumentResponse Document, IReadOnlyList<DocumentPassage> Passages)
{
    public static DocumentTextResponse From(LibraryDocument document) =>
        new(DocumentResponse.From(document.Document), document.Passages);
}

public sealed record NewLinkRequest(string? Url);
