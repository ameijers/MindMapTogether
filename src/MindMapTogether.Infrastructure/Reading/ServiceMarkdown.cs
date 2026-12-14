using System.Text.RegularExpressions;
using AngleSharp.Html.Parser;

namespace MindMapTogether.Infrastructure.Reading;

/// <summary>
/// Content Understanding adds HTML to its Markdown: comments, figures and tables. We show HTML as
/// plain text, so it is replaced by ordinary Markdown.
/// </summary>
internal static partial class ServiceMarkdown
{
    public const string PageBreak = "<!-- PageBreak -->";

    public static string Clean(string markdown)
    {
        var text = Comment().Replace(markdown, string.Empty);
        text = Table().Replace(text, match => $"\n\n{ToMarkdown(match.Value)}\n\n");
        text = Image().Replace(text, "$1");
        return FigureTag().Replace(text, string.Empty);
    }

    private static string ToMarkdown(string html)
    {
        var table = new HtmlParser().ParseDocument(html).QuerySelector("table");
        return table is null ? string.Empty : HtmlText.TableOf(table);
    }

    [GeneratedRegex("<!--.*?-->", RegexOptions.Singleline)]
    private static partial Regex Comment();

    [GeneratedRegex("<table.*?</table>", RegexOptions.Singleline)]
    private static partial Regex Table();

    /// <summary>The file names of pictures mean nothing without the pictures.</summary>
    [GeneratedRegex(@"!\[([^\]]*)\]\([^)]*\)")]
    private static partial Regex Image();

    [GeneratedRegex("</?fig(?:ure|caption)[^>]*>")]
    private static partial Regex FigureTag();
}
