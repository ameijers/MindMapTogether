using System.Text;
using MindMapTogether.Application.Export;
using MindMapTogether.Domain.Maps;

namespace MindMapTogether.Infrastructure.Export;

/// <summary>The Outcome and the whole map as one Markdown file.</summary>
internal static class MarkdownExporter
{
    public static byte[] Create(MapReport report)
    {
        var text = new StringBuilder();
        text.Append("# ").AppendLine(Escape(report.Map.Title)).AppendLine();
        if (!string.IsNullOrWhiteSpace(report.Map.Goal))
        {
            text.AppendLine(Block(report.Map.Goal)).AppendLine();
        }

        text.AppendLine(ExportText.Facts(report.Map, report.State, report.CreatedAt)).AppendLine();
        text.AppendLine(ExportText.People(report.Map)).AppendLine();
        if (ExportText.OpenSuggestions(report.OpenSuggestions) is { } open)
        {
            text.Append("> ").AppendLine(open).AppendLine();
        }

        var outcome = report.Outcome;
        if (!string.IsNullOrWhiteSpace(outcome.Summary))
        {
            Heading(text, ExportText.Summary);
            text.AppendLine(Block(outcome.Summary)).AppendLine();
        }

        Items(text, ExportText.KeyIdeas, outcome.KeyIdeas);
        Items(text, ExportText.Decisions, outcome.Decisions);
        OpenQuestions(text, report);
        NextSteps(text, outcome.NextSteps);

        Heading(text, ExportText.Outline);
        Outline(text, report.Root, depth: 0);
        text.AppendLine();

        if (report.Links.Count > 0)
        {
            Heading(text, ExportText.Links);
            foreach (var link in report.Links)
            {
                text.Append("- ").Append(Escape(link.From.Label)).Append(' ')
                    .Append(ExportText.Relation(link.Relation)).Append(' ').AppendLine(Escape(link.To.Label));
            }

            text.AppendLine();
        }

        Sources(text, report.Sources);
        // The same line endings on every server.
        return Encoding.UTF8.GetBytes(text.ToString().Replace("\r\n", "\n").TrimEnd() + "\n");
    }

    private static void Heading(StringBuilder text, string heading) =>
        text.Append("## ").AppendLine(heading).AppendLine();

    private static void Items(StringBuilder text, string heading, IReadOnlyList<OutcomeItem> items)
    {
        if (items.Count == 0)
        {
            return;
        }

        Heading(text, heading);
        foreach (var item in items)
        {
            text.Append("- ").Append(Escape(item.Text));
            if (!string.IsNullOrWhiteSpace(item.Detail))
            {
                text.Append(": ").Append(Escape(item.Detail));
            }

            text.AppendLine();
        }

        text.AppendLine();
    }

    private static void OpenQuestions(StringBuilder text, MapReport report)
    {
        var questions = report.Outcome.OpenQuestions;
        var risks = report.OtherRisks;
        if (questions.Count == 0 && risks.Count == 0)
        {
            return;
        }

        Heading(text, ExportText.OpenQuestions);
        foreach (var item in questions)
        {
            text.Append("- ").Append(Escape(item.Text));
            if (!string.IsNullOrWhiteSpace(item.Detail))
            {
                text.Append(": ").Append(Escape(item.Detail));
            }

            text.AppendLine();
        }

        foreach (var risk in risks)
        {
            text.Append("- Risk: ").AppendLine(Escape(risk.Label));
        }

        text.AppendLine();
    }

    private static void NextSteps(StringBuilder text, IReadOnlyList<NextStep> steps)
    {
        if (steps.Count == 0)
        {
            return;
        }

        Heading(text, ExportText.NextSteps);
        text.Append("| ").Append(ExportText.Step).Append(" | ").Append(ExportText.Owner).Append(" | ")
            .Append(ExportText.Due).AppendLine(" |");
        text.AppendLine("| --- | --- | --- |");
        foreach (var step in steps)
        {
            text.Append("| ").Append(Cell(step.Text)).Append(" | ").Append(Cell(step.Owner)).Append(" | ")
                .Append(step.DueDate is { } due ? ExportText.Date(due) : string.Empty).AppendLine(" |");
        }

        text.AppendLine();
    }

    private static void Outline(StringBuilder text, ReportNode node, int depth)
    {
        var indent = new string(' ', depth * 2);
        text.Append(indent).Append("- ");
        if (ExportText.Kind(node.Node) is { } kind)
        {
            text.Append('*').Append(kind).Append(":* ");
        }

        text.AppendLine(depth == 0 ? $"**{Escape(node.Node.Label)}**" : Escape(node.Node.Label));
        if (ExportText.Task(node.Node) is { } task)
        {
            text.Append(indent).Append("  ").AppendLine(Escape(task));
        }

        if (ExportText.Tags(node.Node) is { } tags)
        {
            text.Append(indent).Append("  *").Append(Escape(tags)).AppendLine("*");
        }

        if (ExportText.AlsoUnder(node) is { } alsoUnder)
        {
            text.Append(indent).Append("  *").Append(Escape(alsoUnder)).AppendLine("*");
        }

        if (!string.IsNullOrWhiteSpace(node.Node.Body))
        {
            // Under the list item, so that Markdown in the body stays part of this node.
            text.AppendLine();
            foreach (var line in Block(node.Node.Body).Split('\n'))
            {
                text.AppendLine(line.Length == 0 ? string.Empty : $"{indent}  {line}");
            }

            text.AppendLine();
        }

        foreach (var (group, members) in node.ChildrenByGroup())
        {
            var memberDepth = depth + 1;
            if (group is not null)
            {
                text.Append(new string(' ', memberDepth * 2)).Append("- *").Append(Escape(ExportText.Group(group))).AppendLine("*");
                memberDepth++;
            }

            foreach (var child in members)
            {
                Outline(text, child, memberDepth);
            }
        }
    }

    private static void Sources(StringBuilder text, IReadOnlyList<SourceRef> sources)
    {
        if (sources.Count == 0)
        {
            return;
        }

        Heading(text, ExportText.Sources);
        var number = 1;
        foreach (var source in sources)
        {
            text.Append(number++).Append(". ");
            text.Append(ExportText.WebAddress(source.Url) is { } address
                ? $"[{Escape(ExportText.Source(source))}](<{address.AbsoluteUri}>)"
                : Escape(ExportText.Source(source)));
            text.AppendLine();
            if (!string.IsNullOrWhiteSpace(source.Snippet))
            {
                foreach (var line in ExportText.Line(source.Snippet).Split('\n'))
                {
                    text.Append("   > ").AppendLine(Escape(line));
                }
            }
        }

        text.AppendLine();
    }

    /// <summary>Text that may contain Markdown of its own, such as a body or the summary.</summary>
    private static string Block(string text) => ExportText.Clean(text).Replace("\r\n", "\n").Trim();

    /// <summary>A label as plain text: characters that Markdown would read as formatting are escaped.</summary>
    private static string Escape(string? text)
    {
        var line = ExportText.Line(text);
        var builder = new StringBuilder(line.Length);
        foreach (var character in line)
        {
            if (character is '\\' or '`' or '*' or '_' or '[' or ']' or '<' or '>' or '#' or '|')
            {
                builder.Append('\\');
            }

            builder.Append(character);
        }

        return builder.ToString();
    }

    private static string Cell(string? text) => Escape(text);
}
