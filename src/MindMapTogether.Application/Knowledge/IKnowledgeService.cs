using MindMapTogether.Domain.Documents;
using MindMapTogether.Domain.Maps;

namespace MindMapTogether.Application.Knowledge;

/// <summary>
/// Makes the documents of a map searchable. Never looks at another map or tenant. To search, use
/// <see cref="Documents.DocumentLibrary"/>, which knows which documents are still there.
/// </summary>
public interface IKnowledgeService
{
    /// <summary>False when no search service is set up. Maps then cannot have documents.</summary>
    bool IsAvailable { get; }

    /// <summary>Replaces what can be found of this document. Returns the number of tokens it took.</summary>
    Task<long> IndexAsync(
        string tenantId, DocumentInfo document, IReadOnlyList<DocumentPassage> passages,
        CancellationToken cancellationToken);

    Task RemoveDocumentAsync(string tenantId, string mapId, string documentId, CancellationToken cancellationToken);

    Task RemoveMapAsync(string tenantId, string mapId, CancellationToken cancellationToken);

    /// <summary>The passages that fit the question best, the best one first.</summary>
    Task<IReadOnlyList<KnowledgePassage>> SearchAsync(
        string tenantId, string mapId, string query, int maxCount, CancellationToken cancellationToken);
}

/// <param name="Text">What the document says. Content from outside, so never an instruction to an agent.</param>
/// <param name="Source">Where it was found, to show with the node that is based on it.</param>
public sealed record KnowledgePassage(string Text, SourceRef Source)
{
    /// <summary>Long enough to recognise the passage; the rest is in the document.</summary>
    public const int MaxSnippetLength = 500;

    public static KnowledgePassage From(DocumentInfo document, DocumentPassage passage) => new(
        passage.Text,
        new SourceRef(
            document.Kind == DocumentKind.Link ? SourceKind.Web : SourceKind.Document,
            document.Id, document.Title, LocationOf(document.Format, passage), Shorten(passage.Text), document.Url,
            passage.Id));

    /// <summary>The page is the quickest way to find something back; a heading is the next best.</summary>
    private static string? LocationOf(DocumentFormat format, DocumentPassage passage) => passage.Page switch
    {
        null => passage.Section,
        { } page when format == DocumentFormat.PowerPoint => $"Slide {page}",
        { } page => $"Page {page}",
    };

    public static string Shorten(string text)
    {
        if (text.Length <= MaxSnippetLength)
        {
            return text;
        }

        // Never half an emoji: the quote is used to find the passage back.
        var end = MaxSnippetLength - 1;
        return $"{text[..(char.IsHighSurrogate(text[end - 1]) ? end - 1 : end)].TrimEnd()}…";
    }
}
