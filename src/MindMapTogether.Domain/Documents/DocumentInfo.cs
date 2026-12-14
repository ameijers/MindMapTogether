using MindMapTogether.Domain.Maps;

namespace MindMapTogether.Domain.Documents;

public enum DocumentKind
{
    File,

    /// <summary>An address on the web that was read once, when it was added or read again.</summary>
    Link,
}

public enum DocumentFormat { Pdf, Word, PowerPoint, Markdown, Text, WebPage }

public enum DocumentStatus
{
    /// <summary>Waiting to be read, or being read.</summary>
    Processing,

    Ready,

    /// <summary>Could not be read, and there is no earlier text either.</summary>
    Failed,
}

/// <summary>A file or a link that was added to a map.</summary>
/// <param name="Title">The name of the file, or the title of the web page.</param>
/// <param name="Url">Only for a link.</param>
/// <param name="Error">What went wrong. A document that was read before keeps its earlier text.</param>
/// <param name="PageCount">Null when the format has no pages, and until it has been read.</param>
/// <param name="IsTruncated">The document was too long, so only the first part was read.</param>
/// <param name="Attempts">How often reading was started since somebody asked for it.</param>
/// <param name="ReadAt">When the text was last read. Null means that there is no text.</param>
public sealed record DocumentInfo(
    string Id,
    string TenantId,
    string MapId,
    DocumentKind Kind,
    DocumentFormat Format,
    string Title,
    string? Url,
    long SizeBytes,
    DocumentStatus Status,
    string? Error,
    int? PageCount,
    bool IsTruncated,
    int Attempts,
    Actor AddedBy,
    DateTimeOffset AddedAt,
    DateTimeOffset? ReadAt)
{
    /// <summary>Whether people and agents can use the text, also while it is being read again.</summary>
    public bool HasText() => ReadAt is not null;
}

/// <summary>A part of the text of a document, small enough to show and to quote from.</summary>
/// <param name="Id">Unique within the document.</param>
/// <param name="Text">Markdown. Content from outside, so never an instruction to an agent.</param>
/// <param name="Page">Page or slide, when the format has them.</param>
/// <param name="Section">The heading above this part.</param>
public sealed record DocumentPassage(string Id, string Text, int? Page, string? Section);
