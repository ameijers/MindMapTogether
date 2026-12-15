using Azure;
using Azure.AI.ContentUnderstanding;
using Azure.Identity;
using Microsoft.Extensions.Options;
using MindMapTogether.Application.Documents;
using MindMapTogether.Infrastructure.Foundry;
using DocumentPage = MindMapTogether.Application.Documents.DocumentPage;

// "DocumentFormat" is also the namespace of the Open XML SDK, which wins from our type.
using FileFormat = MindMapTogether.Domain.Documents.DocumentFormat;

namespace MindMapTogether.Infrastructure.Reading;

/// <summary>
/// Reads PDF, Word and PowerPoint with Content Understanding in our Foundry resource. Web pages and
/// text files are read here, which is free and needs no service.
/// </summary>
internal sealed class DocumentReader : IDocumentReader
{
    /// <summary>Text, tables and pages, without a language model.</summary>
    private const string Analyzer = "prebuilt-layout";

    private readonly DocumentOptions _options;
    private readonly ContentUnderstandingClient? _client;

    /// <param name="endpoint">The Foundry resource; empty means that documents cannot be read.</param>
    public DocumentReader(string? endpoint, IOptions<DocumentOptions> options)
    {
        _options = options.Value;
        if (!string.IsNullOrWhiteSpace(endpoint))
        {
            _client = new ContentUnderstandingClient(
                new Uri(endpoint), new CachedCredential(new DefaultAzureCredential(), TimeProvider.System));
        }
    }

    public bool IsAvailable => _client is not null;

    public async Task<DocumentText> ReadAsync(
        FileFormat format, byte[] content, string? contentType, CancellationToken cancellationToken) =>
        format switch
        {
            FileFormat.WebPage => OnePage(await WebPage.ReadAsync(content, contentType, cancellationToken)),
            FileFormat.Markdown or FileFormat.Text => OnePage(new DocumentText(
                [new DocumentPage(null, FileTypes.DecodeText(content)
                    ?? throw new DocumentProblemException("There is no text in this document."))])),
            _ => await AnalyzeAsync(format, content, cancellationToken),
        };

    private async Task<DocumentText> AnalyzeAsync(
        FileFormat format, byte[] content, CancellationToken cancellationToken)
    {
        var client = _client ?? throw new InvalidOperationException("The Foundry resource is not configured.");

        // One page more than the limit shows whether there is more. Only a PDF costs enough for that.
        ContentRange? range = format == FileFormat.Pdf ? ContentRange.Pages(1, _options.MaxPages + 1) : null;
        AnalysisResult result;
        try
        {
            // The default is to process anywhere in the world; our data stays in the region of the resource.
            result = (await client.AnalyzeBinaryAsync(
                WaitUntil.Completed, Analyzer, new BinaryData(content), range, ContentTypeOf(format),
                ProcessingLocation.Geography, cancellationToken)).Value;
        }
        catch (RequestFailedException exception) when (exception.Status is 200 or 400 or 413 or 415 or 422)
        {
            // A status of 200 means that the analysis was started and then failed.
            throw new DocumentProblemException(
                "This file cannot be read. It may be damaged or protected with a password.", exception);
        }

        return result.Contents.OfType<DocumentContent>().FirstOrDefault() is { Markdown: { } markdown } document
            ? ToText(format, markdown, [.. (document.Pages ?? []).Select(page => new PageStart(
                page.PageNumber, page.Spans?.Count > 0 ? page.Spans.Min(span => span.Offset) : null))],
                format == FileFormat.PowerPoint ? SlideNumbers.WithText(content) : [])
            : throw new DocumentProblemException("There is no text in this document.");
    }

    /// <param name="Offset">Where the page starts in the text; null when there is nothing on it.</param>
    internal sealed record PageStart(int Number, int? Offset);

    /// <param name="slideNumbers">The slides that have text, according to the file itself.</param>
    internal DocumentText ToText(
        FileFormat format, string markdown, IReadOnlyList<PageStart> pages, IReadOnlyList<int> slideNumbers)
    {
        var paid = format != FileFormat.Pdf
            ? Math.Max(1, (markdown.Length + DocumentOptions.CharactersPerPage - 1) / DocumentOptions.CharactersPerPage)
            : Math.Max(pages.Count, 1);

        // For slides the service only says where they end.
        if (format == FileFormat.PowerPoint && pages.Count == 0)
        {
            var slides = markdown.Split(ServiceMarkdown.PageBreak);
            // No number is better than a wrong one.
            var areClear = slides.Length == slideNumbers.Count;
            return new DocumentText(
                [.. slides.Take(_options.MaxPages).Select((text, i) =>
                    new DocumentPage(areClear ? slideNumbers[i] : null, ServiceMarkdown.Clean(text)))],
                IsTruncated: slides.Length > _options.MaxPages, PaidPages: paid);
        }

        // The service also counts pages in a Word file, but people would not find those page numbers.
        if (format == FileFormat.Word || pages.Count == 0)
        {
            return OnePage(new DocumentText([new DocumentPage(null, ServiceMarkdown.Clean(markdown))], PaidPages: paid));
        }

        var found = pages.Where(page => page.Offset is not null).OrderBy(page => page.Offset).ToList();
        var texts = found.Select((page, i) => new DocumentPage(
            page.Number,
            ServiceMarkdown.Clean(markdown[
                (i == 0 ? 0 : page.Offset!.Value)..(i + 1 < found.Count ? found[i + 1].Offset!.Value : markdown.Length)])));
        return new DocumentText(
            [.. texts.Where(page => page.Number <= _options.MaxPages)],
            IsTruncated: pages.Any(page => page.Number > _options.MaxPages), PaidPages: paid);
    }

    /// <summary>Without pages, the same limit counts in characters.</summary>
    private DocumentText OnePage(DocumentText text)
    {
        var markdown = text.Pages[0].Markdown;
        return markdown.Length <= _options.MaxTextLength
            ? text
            : text with
            {
                Pages = [new DocumentPage(null, markdown[.._options.MaxTextLength])],
                IsTruncated = true,
            };
    }

    private static string ContentTypeOf(FileFormat format) => format switch
    {
        FileFormat.Word => "application/vnd.openxmlformats-officedocument.wordprocessingml.document",
        FileFormat.PowerPoint => "application/vnd.openxmlformats-officedocument.presentationml.presentation",
        _ => "application/pdf",
    };
}
