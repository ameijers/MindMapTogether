using System.Text;
using System.Text.RegularExpressions;
using AngleSharp.Dom;

namespace MindMapTogether.Infrastructure.Reading;

/// <summary>Turns HTML into Markdown with only text: no links, pictures or styles.</summary>
internal static partial class HtmlText
{
    /// <summary>Deeper than any real page. What is nested deeper is left out, to be safe against made-up pages.</summary>
    private const int MaxDepth = 200;

    private static readonly HashSet<string> Skipped =
    [
        "script", "style", "noscript", "template", "svg", "math", "iframe", "object", "canvas", "form", "button",
        "select", "dialog", "nav", "aside", "footer", "head",
    ];

    private static readonly HashSet<string> Inline =
    [
        "a", "abbr", "b", "bdi", "bdo", "big", "cite", "code", "data", "del", "dfn", "em", "font", "i", "ins", "kbd",
        "label", "mark", "q", "s", "samp", "small", "span", "strong", "sub", "sup", "time", "tt", "u", "var", "wbr",
    ];

    public static string Of(INode root)
    {
        var text = new StringBuilder();
        Write(root, text, depth: 0);
        return TooManyLines().Replace(text.ToString(), "\n\n").Trim();
    }

    public static string TableOf(IElement table)
    {
        var rows = table.QuerySelectorAll("tr").Where(row => !IsHidden(row))
            .Select(row => row.Children.Where(cell => cell.LocalName is "td" or "th").Select(CellOf).ToList())
            .Where(cells => cells.Any(cell => cell.Length > 0))
            .ToList();
        if (rows.Count == 0)
        {
            return string.Empty;
        }

        var width = rows.Max(cells => cells.Count);
        var lines = rows
            .Select(cells => $"| {string.Join(" | ", cells.Concat(Enumerable.Repeat(string.Empty, width - cells.Count)))} |")
            .ToList();
        lines.Insert(1, $"|{string.Concat(Enumerable.Repeat(" --- |", width))}");
        return string.Join('\n', lines);
    }

    private static string CellOf(IElement cell) =>
        Spaces().Replace(Of(cell), " ").Trim().Replace("|", @"\|", StringComparison.Ordinal);

    private static void Write(INode node, StringBuilder text, int depth)
    {
        if (depth > MaxDepth)
        {
            return;
        }

        foreach (var child in node.ChildNodes)
        {
            if (child is IText words)
            {
                var value = Spaces().Replace(words.Data, " ");
                text.Append(text.Length == 0 || char.IsWhiteSpace(text[^1]) ? value.TrimStart() : value);
            }
            else if (child is IElement element && !Skipped.Contains(element.LocalName) && !IsHidden(element))
            {
                WriteElement(element, text, depth);
            }
        }
    }

    private static void WriteElement(IElement element, StringBuilder text, int depth)
    {
        switch (element.LocalName)
        {
            case "br":
                text.Append('\n');
                break;
            case "table" when IsDataTable(element):
                text.Append("\n\n").Append(TableOf(element)).Append("\n\n");
                break;
            case "h1" or "h2" or "h3" or "h4" or "h5" or "h6":
                var heading = Spaces().Replace(Of(element), " ").Trim();
                if (heading.Length > 0)
                {
                    text.Append("\n\n").Append('#', element.LocalName[1] - '0').Append(' ').Append(heading).Append("\n\n");
                }

                break;
            case "li":
                text.Append("\n- ");
                Write(element, text, depth + 1);
                text.Append('\n');
                break;
            case var name when Inline.Contains(name):
                Write(element, text, depth + 1);
                break;
            case "pre":
                text.Append("\n\n```\n").Append(element.TextContent.Trim('\n')).Append("\n```\n\n");
                break;
            default:
                text.Append("\n\n");
                Write(element, text, depth + 1);
                text.Append("\n\n");
                break;
        }
    }

    /// <summary>Old pages use tables to place things next to each other.</summary>
    private static bool IsDataTable(IElement table) =>
        table.GetAttribute("role") != "presentation" && table.QuerySelector("table") is null;

    /// <summary>
    /// What visitors do not see is left out. Not only because it is noise: it is also the place to
    /// hide instructions for an AI.
    /// </summary>
    private static bool IsHidden(IElement element) =>
        element.HasAttribute("hidden")
        || element.GetAttribute("aria-hidden") == "true"
        || element.GetAttribute("role") is "navigation" or "banner" or "contentinfo" or "search" or "dialog"
        || (element.GetAttribute("style") is { } style && HiddenStyle().IsMatch(style));

    [GeneratedRegex(@"\s+")]
    private static partial Regex Spaces();

    [GeneratedRegex(@"(?:[ \t]*\n){3,}")]
    private static partial Regex TooManyLines();

    [GeneratedRegex(@"display\s*:\s*none|visibility\s*:\s*hidden|font-size\s*:\s*0|opacity\s*:\s*0\s*(?:;|$)", RegexOptions.IgnoreCase)]
    private static partial Regex HiddenStyle();
}
