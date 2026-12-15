using System.Text;
using System.Text.RegularExpressions;

namespace MindMapTogether.Infrastructure.Export;

internal enum MarkdownBlockKind
{
    Paragraph,
    Heading,
    Bullet,
    Numbered,
    Quote,
    Code,
}

/// <param name="Level">How deep a list item is, from 0.</param>
/// <param name="Number">The number of a numbered list item.</param>
internal sealed record MarkdownBlock(
    MarkdownBlockKind Kind, IReadOnlyList<MarkdownRun> Runs, int Level = 0, int Number = 0);

/// <param name="Link">Only web addresses; anything else stays text.</param>
internal sealed record MarkdownRun(string Text, bool IsBold = false, bool IsItalic = false, bool IsCode = false, Uri? Link = null);

/// <summary>
/// Reads the common parts of Markdown in an explanation: paragraphs, headings, lists, quotes, code, bold,
/// italic and links. Enough to show notes in Word and as plain text; anything else stays as it is written.
/// </summary>
internal static partial class MarkdownText
{
    public static IReadOnlyList<MarkdownBlock> Read(string? markdown)
    {
        var blocks = new List<MarkdownBlock>();
        var paragraph = new List<string>();
        var code = (List<string>?)null;

        void EndParagraph()
        {
            if (paragraph.Count > 0)
            {
                blocks.Add(new MarkdownBlock(MarkdownBlockKind.Paragraph, Inline(string.Join(' ', paragraph))));
                paragraph.Clear();
            }
        }

        foreach (var raw in ExportText.Clean(markdown).Replace("\r\n", "\n").Split('\n'))
        {
            var line = raw.TrimEnd();
            if (line.TrimStart().StartsWith("```", StringComparison.Ordinal))
            {
                if (code is null)
                {
                    EndParagraph();
                    code = [];
                }
                else
                {
                    blocks.Add(new MarkdownBlock(MarkdownBlockKind.Code, [new MarkdownRun(string.Join('\n', code), IsCode: true)]));
                    code = null;
                }

                continue;
            }

            if (code is not null)
            {
                code.Add(raw);
                continue;
            }

            if (line.Trim().Length == 0)
            {
                EndParagraph();
                continue;
            }

            var level = (line.Length - line.TrimStart().Length) / 2;
            if (HeadingLine().Match(line) is { Success: true } heading)
            {
                EndParagraph();
                blocks.Add(new MarkdownBlock(MarkdownBlockKind.Heading, Inline(heading.Groups[1].Value)));
            }
            else if (BulletLine().Match(line) is { Success: true } bullet)
            {
                EndParagraph();
                blocks.Add(new MarkdownBlock(MarkdownBlockKind.Bullet, Inline(bullet.Groups[1].Value), level));
            }
            else if (NumberedLine().Match(line) is { Success: true } numbered)
            {
                EndParagraph();
                var number = int.TryParse(numbered.Groups[1].Value, out var value) ? value : 1;
                blocks.Add(new MarkdownBlock(MarkdownBlockKind.Numbered, Inline(numbered.Groups[2].Value), level, number));
            }
            else if (QuoteLine().Match(line) is { Success: true } quote)
            {
                EndParagraph();
                blocks.Add(new MarkdownBlock(MarkdownBlockKind.Quote, Inline(quote.Groups[1].Value)));
            }
            else
            {
                paragraph.Add(line.Trim());
            }
        }

        if (code is not null)
        {
            blocks.Add(new MarkdownBlock(MarkdownBlockKind.Code, [new MarkdownRun(string.Join('\n', code), IsCode: true)]));
        }

        EndParagraph();
        return blocks;
    }

    /// <summary>The text without the marks, for formats that have no formatting of their own.</summary>
    public static string Plain(string? markdown)
    {
        var text = new StringBuilder();
        var wasListItem = false;
        foreach (var block in Read(markdown))
        {
            var isListItem = block.Kind is MarkdownBlockKind.Bullet or MarkdownBlockKind.Numbered;
            if (text.Length > 0)
            {
                // List items stay together; everything else is a paragraph of its own.
                text.Append(isListItem && wasListItem ? "\n" : "\n\n");
            }

            text.Append(PlainLine(block));
            wasListItem = isListItem;
        }

        return text.ToString();
    }

    private static string PlainLine(MarkdownBlock block)
    {
        var text = string.Concat(block.Runs.Select(run =>
            run.Link is { } link && run.Text != link.AbsoluteUri ? $"{run.Text} ({link.AbsoluteUri})" : run.Text));
        var indent = new string(' ', block.Level * 2);
        return block.Kind switch
        {
            MarkdownBlockKind.Bullet => $"{indent}- {text}",
            MarkdownBlockKind.Numbered => $"{indent}{block.Number}. {text}",
            _ => text,
        };
    }

    /// <summary>Bold, italic, code and links within one block.</summary>
    internal static IReadOnlyList<MarkdownRun> Inline(string text)
    {
        var runs = new List<MarkdownRun>();
        var current = new StringBuilder();
        bool bold = false, italic = false;

        void Flush()
        {
            if (current.Length > 0)
            {
                runs.Add(new MarkdownRun(current.ToString(), bold, italic));
                current.Clear();
            }
        }

        var i = 0;
        while (i < text.Length)
        {
            var character = text[i];
            if (character == '\\' && i + 1 < text.Length && (char.IsPunctuation(text[i + 1]) || char.IsSymbol(text[i + 1])))
            {
                current.Append(text[i + 1]);
                i += 2;
            }
            else if (character == '`' && text.IndexOf('`', i + 1) is var end and > 0)
            {
                Flush();
                runs.Add(new MarkdownRun(text[(i + 1)..end], bold, italic, IsCode: true));
                i = end + 1;
            }
            else if (character == '[' && LinkAt().Match(text, i) is { Success: true } link && link.Index == i)
            {
                Flush();
                var address = ExportText.WebAddress(link.Groups[2].Value.Trim('<', '>'));
                runs.Add(new MarkdownRun(link.Groups[1].Value, bold, italic, Link: address));
                i += link.Length;
            }
            else if (IsMark(text, i, "**") || IsMark(text, i, "__"))
            {
                var mark = text.Substring(i, 2);
                var canOpen = !bold && OpensAt(text, i + 2) && text.IndexOf(mark, i + 3, StringComparison.Ordinal) > 0;
                var canClose = bold && ClosesAt(text, i);
                if (canOpen || canClose)
                {
                    Flush();
                    bold = !bold;
                }
                else
                {
                    current.Append(mark);
                }

                i += 2;
            }
            else if ((character == '*' || (character == '_' && !IsWordAround(text, i)))
                && (italic ? ClosesAt(text, i) : OpensAt(text, i + 1) && HasClosing(text, i, character)))
            {
                Flush();
                italic = !italic;
                i++;
            }
            else
            {
                current.Append(character);
                i++;
            }
        }

        Flush();
        return runs;
    }

    private static bool IsMark(string text, int index, string mark) =>
        string.CompareOrdinal(text, index, mark, 0, mark.Length) == 0;

    /// <summary>A mark opens only before text, as in "*word" and not in "5 * 3".</summary>
    private static bool OpensAt(string text, int next) => next < text.Length && !char.IsWhiteSpace(text[next]);

    /// <summary>A mark closes only after text.</summary>
    private static bool ClosesAt(string text, int index) => index > 0 && !char.IsWhiteSpace(text[index - 1]);

    private static bool HasClosing(string text, int index, char mark)
    {
        for (var end = text.IndexOf(mark, index + 2); end > 0; end = text.IndexOf(mark, end + 1))
        {
            if (ClosesAt(text, end))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>An underscore between letters, as in snake_case, is not a mark.</summary>
    private static bool IsWordAround(string text, int index) =>
        index > 0 && index + 1 < text.Length
        && char.IsLetterOrDigit(text[index - 1]) && char.IsLetterOrDigit(text[index + 1]);

    [GeneratedRegex(@"^\s*#{1,6}\s+(.*)$")]
    private static partial Regex HeadingLine();

    [GeneratedRegex(@"^\s*[-*+]\s+(.*)$")]
    private static partial Regex BulletLine();

    [GeneratedRegex(@"^\s*(\d{1,4})[.)]\s+(.*)$")]
    private static partial Regex NumberedLine();

    [GeneratedRegex(@"^\s*>\s?(.*)$")]
    private static partial Regex QuoteLine();

    [GeneratedRegex(@"\[([^\]]+)\]\(([^)\s]+)\)")]
    private static partial Regex LinkAt();
}
