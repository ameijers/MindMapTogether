using MindMapTogether.Domain.Documents;

namespace MindMapTogether.Application.Documents;

/// <summary>Gets the text out of a document.</summary>
public interface IDocumentReader
{
    bool IsAvailable { get; }

    /// <param name="contentType">What the web server said about it; null for a file.</param>
    /// <exception cref="DocumentProblemException">The document itself cannot be read.</exception>
    Task<DocumentText> ReadAsync(
        DocumentFormat format, byte[] content, string? contentType, CancellationToken cancellationToken);
}

/// <param name="Pages">Markdown, per page when the format has pages.</param>
/// <param name="Title">The title that a web page gives itself.</param>
/// <param name="PaidPages">Pages that the reading service charges for.</param>
public sealed record DocumentText(
    IReadOnlyList<DocumentPage> Pages, string? Title = null, bool IsTruncated = false, int PaidPages = 0);

/// <param name="Number">Null when the format has no pages.</param>
public sealed record DocumentPage(int? Number, string Markdown);
