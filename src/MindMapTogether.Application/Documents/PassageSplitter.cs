using System.Text;
using System.Text.RegularExpressions;
using MindMapTogether.Domain.Documents;

namespace MindMapTogether.Application.Documents;

/// <summary>
/// Cuts the text of a document into passages. A passage never runs over two pages, so that its page
/// number is right, and preferably starts at a heading.
/// </summary>
public static partial class PassageSplitter
{
    public const int MaxLength = 2_000;

    /// <summary>A heading starts a new passage, unless the one before it would become very small.</summary>
    private const int MinLength = 300;

    private const int MaxSectionLength = 200;

    private const string AndMore = " and the sections after it";

    public static IReadOnlyList<DocumentPassage> Split(IReadOnlyList<DocumentPage> pages)
    {
        var passages = new List<DocumentPassage>();
        var text = new StringBuilder();
        var hasBody = false;
        var hasMoreSections = false;
        string? heading = null;
        string? section = null;

        foreach (var page in pages)
        {
            foreach (var block in BlocksOf(page.Markdown))
            {
                var newHeading = HeadingIn(block);
                if ((newHeading is not null && text.Length >= MinLength) || text.Length + block.Length + 2 > MaxLength)
                {
                    Finish(page.Number);
                }

                heading = newHeading ?? heading;
                if (!hasBody)
                {
                    section = heading;
                }
                else
                {
                    hasMoreSections |= newHeading is not null;
                }

                hasBody |= newHeading is null;
                text.Append(text.Length == 0 ? string.Empty : "\n\n").Append(block);
            }

            Finish(page.Number);
        }

        return passages;

        void Finish(int? page)
        {
            if (text.Length > 0)
            {
                // Who looks it up should not stop at the end of the first section.
                passages.Add(new DocumentPassage(
                    $"p{passages.Count + 1}", text.ToString(), page,
                    section is not null && hasMoreSections ? $"{section}{AndMore}" : section));
            }

            text.Clear();
            hasBody = false;
            hasMoreSections = false;
            section = heading;
        }
    }

    /// <summary>Paragraphs, headings, lists and tables; one that is too long is cut into pieces.</summary>
    private static IEnumerable<string> BlocksOf(string markdown) =>
        BlankLines().Split(markdown.ReplaceLineEndings("\n"))
            .SelectMany(SeparateHeading)
            .Select(block => block.Trim())
            .SelectMany(Cut);

    /// <summary>Markdown does not need an empty line under a heading.</summary>
    private static IEnumerable<string> SeparateHeading(string block)
    {
        var rest = block.Trim();
        while (rest.IndexOf('\n', StringComparison.Ordinal) is > 0 and var end && HeadingIn(rest[..end]) is not null)
        {
            yield return rest[..end];
            rest = rest[end..].TrimStart();
        }

        yield return rest;
    }

    private static IEnumerable<string> Cut(string block)
    {
        while (block.Length > MaxLength)
        {
            var end = EndOfPiece(block);
            yield return block[..end].TrimEnd();
            block = block[end..].TrimStart();
        }

        if (block.Length > 0)
        {
            yield return block;
        }
    }

    /// <summary>Preferably at the end of a line, then of a sentence, then of a word.</summary>
    private static int EndOfPiece(string block)
    {
        var piece = block[..MaxLength];
        foreach (var end in (string[])["\n", ". ", " "])
        {
            var at = piece.LastIndexOf(end, StringComparison.Ordinal);
            if (at > MaxLength / 2)
            {
                return at + 1;
            }
        }

        return char.IsHighSurrogate(piece[^1]) ? MaxLength - 1 : MaxLength;
    }

    private static string? HeadingIn(string block)
    {
        var text = Heading().Match(block).Groups[1].Value.Trim('#', '*', '_', ' ', '\t');
        return text.Length switch
        {
            0 => null,
            > MaxSectionLength => text[..MaxSectionLength],
            _ => text,
        };
    }

    [GeneratedRegex(@"\A#{1,6}[ \t]+(.+)\z")]
    private static partial Regex Heading();

    [GeneratedRegex(@"\n[ \t]*\n")]
    private static partial Regex BlankLines();
}
