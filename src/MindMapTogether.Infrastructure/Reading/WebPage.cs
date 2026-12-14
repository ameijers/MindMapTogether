using AngleSharp;
using AngleSharp.Dom;
using MindMapTogether.Application.Documents;

namespace MindMapTogether.Infrastructure.Reading;

/// <summary>Reads the text of a web page. Nothing on the page is run or loaded.</summary>
internal static class WebPage
{
    public const int MaxBytes = 5 * 1024 * 1024;

    /// <summary>A main part that is much smaller than the page is probably not the main part.</summary>
    private const int MinMainLength = 200;

    public static async Task<DocumentText> ReadAsync(
        byte[] content, string? contentType, CancellationToken cancellationToken)
    {
        if (content.Length > MaxBytes)
        {
            throw new DocumentProblemException("This page is too large to read.");
        }

        // Without further configuration, AngleSharp does not run scripts and loads nothing.
        using var context = BrowsingContext.New(Configuration.Default);
        using var document = await context.OpenAsync(
            response => response.Content(new MemoryStream(content, writable: false), shouldDispose: true)
                .Header("Content-Type", contentType ?? "text/html"),
            cancellationToken);

        var title = document.QuerySelector("meta[property='og:title']")?.GetAttribute("content") is { Length: > 0 } name
            ? name
            : document.Title;
        return new DocumentText([new DocumentPage(null, TextOf(document))], title);
    }

    private static string TextOf(IDocument document)
    {
        var main = document.QuerySelector("main, [role='main']") ?? OnlyArticle(document);
        return main is not null && HtmlText.Of(main) is { Length: >= MinMainLength } text
            ? text
            : document.Body is { } body ? HtmlText.Of(body) : string.Empty;
    }

    /// <summary>A page with many articles is a list, of which all parts count.</summary>
    private static IElement? OnlyArticle(IDocument document)
    {
        var articles = document.QuerySelectorAll("article");
        return articles.Length == 1 ? articles[0] : null;
    }
}
