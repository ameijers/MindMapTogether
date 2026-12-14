using System.Text;
using MindMapTogether.Agents.Orchestration;
using MindMapTogether.Application.Documents;
using MindMapTogether.Application.Knowledge;

namespace MindMapTogether.Agents.Context;

/// <summary>The headings of a document and the first part of its text, to make a first draft from.</summary>
internal static class DocumentExcerpt
{
    /// <summary>The part of the budget for the headings, which show what the rest is about.</summary>
    private const int HeadingShare = 6;

    public static string Write(LibraryDocument document, TurnResult result, int maxTokens)
    {
        var text = new StringBuilder("Title: ").Append(UntrustedText.OneLine(document.Document.Title));
        var headings = document.Passages.Select(passage => passage.Section).OfType<string>()
            .Distinct(StringComparer.Ordinal).ToList();
        if (headings.Count > 0)
        {
            text.Append("\nAll headings:");
            AddWhileItFits(text, headings.Select(heading => $"- {UntrustedText.OneLine(heading)}"), maxTokens / HeadingShare);
        }

        text.Append("\nThe first part of the text:");
        AddWhileItFits(
            text,
            document.Passages.Select(passage =>
                result.AddPassage(KnowledgePassage.From(document.Document, passage), PassageSplitter.MaxLength)),
            maxTokens);
        return text.ToString();
    }

    /// <summary>Lines are only made when there is room for them.</summary>
    private static void AddWhileItFits(StringBuilder text, IEnumerable<string> lines, int maxTokens)
    {
        var tokens = 0;
        foreach (var line in lines)
        {
            text.Append('\n').Append(line);
            tokens += UntrustedText.Tokens(line);
            if (tokens >= maxTokens)
            {
                text.Append("\n(There is more.)");
                return;
            }
        }
    }
}
