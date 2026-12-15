using System.Globalization;
using System.Text;
using System.Xml;
using MindMapTogether.Application.Export;
using MindMapTogether.Domain.Maps;

namespace MindMapTogether.Infrastructure.Export;

/// <summary>Words and small helpers that every format uses the same way.</summary>
internal static class ExportText
{
    public const string Summary = "Summary";
    public const string KeyIdeas = "Key ideas";
    public const string Decisions = "Decisions";
    public const string OpenQuestions = "Open questions and risks";
    public const string NextSteps = "Next steps";
    public const string Outline = "The whole map";
    public const string Links = "Links between ideas";
    public const string Sources = "Sources";
    public const string Step = "Step";
    public const string Owner = "Owner";
    public const string Due = "Due";
    public const string Image = "The map";

    public static string Type(NodeType type) => type.ToString();

    public static string Relation(RelationType relation) => relation switch
    {
        RelationType.DependsOn => "depends on",
        RelationType.Contradicts => "contradicts",
        RelationType.Supports => "supports",
        _ => "is related to",
    };

    public static string OutcomeType(OutcomeType type) => type switch
    {
        Domain.Maps.OutcomeType.ProductConcept => "Product concept",
        Domain.Maps.OutcomeType.BusinessCase => "Business case",
        _ => type.ToString(),
    };

    public static string Priority(Priority priority) => $"{priority} priority";

    public static string Date(DateTimeOffset moment) =>
        moment.ToString("d MMMM yyyy", CultureInfo.InvariantCulture);

    public static string Date(DateOnly date) => date.ToString("d MMMM yyyy", CultureInfo.InvariantCulture);

    public static string Facts(Map map, MapState state, DateTimeOffset exportedAt) =>
        $"Phase: {state.Phase} · Outcome: {OutcomeType(map.OutcomeType)} · Exported on {Date(exportedAt)}";

    public static string People(Map map) => $"People: {string.Join(", ", map.Members.Select(member => member.DisplayName))}";

    public static string? OpenSuggestions(int count) => count switch
    {
        0 => null,
        1 => "1 suggestion was still waiting for review. It is not in this export.",
        _ => $"{count} suggestions were still waiting for review. They are not in this export.",
    };

    /// <summary>What a node is, when it is not just an idea: "Risk", "Question, high priority".</summary>
    public static string? Kind(Node node)
    {
        var parts = new List<string>();
        if (node.Type != NodeType.Idea)
        {
            parts.Add(Type(node.Type));
        }

        if (node.Priority is { } priority)
        {
            parts.Add(Priority(priority).ToLowerInvariant());
        }

        return parts.Count == 0 ? null : string.Join(", ", parts);
    }

    public static string? AlsoUnder(ReportNode node) =>
        node.AlsoUnder is [_, ..] parents ? $"Also under: {string.Join(", ", parents.Select(parent => Line(parent.Label)))}" : null;

    public static string Group(NodeGroup group) => $"Group: {Line(group.Label)}";

    public static string? Tags(Node node) =>
        node.Tags.Count == 0 ? null : $"Tags: {string.Join(", ", node.Tags.Select(tag => Line(tag)))}";

    /// <summary>The task of an action: a box, ticked when it is done, then who and when.</summary>
    public static string? Task(Node node)
    {
        if (node.Type != NodeType.Action || node.Task is not { } task)
        {
            return null;
        }

        var parts = new List<string> { task.Done ? "☑ Done" : "☐ To do" };
        if (task.Owner is { } owner)
        {
            parts.Add($"Owner: {Line(owner)}");
        }

        if (task.DueDate is { } due)
        {
            parts.Add($"Due {Date(due)}");
        }

        return string.Join(" · ", parts);
    }

    public static string Source(SourceRef source)
    {
        var parts = new List<string> { source.Title };
        if (!string.IsNullOrWhiteSpace(source.Location))
        {
            parts.Add(source.Location);
        }

        if (source.DocumentId.Length == 0)
        {
            parts.Add("found on the internet");
        }

        return string.Join(", ", parts);
    }

    /// <summary>Only web addresses, so that nothing else ends up behind a link.</summary>
    public static Uri? WebAddress(string? url) =>
        Uri.TryCreate(url, UriKind.Absolute, out var address)
        && (address.Scheme == Uri.UriSchemeHttps || address.Scheme == Uri.UriSchemeHttp)
            ? address
            : null;

    /// <summary>Removes characters that XML cannot hold, such as most control characters.</summary>
    public static string Clean(string? text)
    {
        if (string.IsNullOrEmpty(text))
        {
            return string.Empty;
        }

        var builder = new StringBuilder(text.Length);
        for (var i = 0; i < text.Length; i++)
        {
            var character = text[i];
            if (char.IsHighSurrogate(character) && i + 1 < text.Length && char.IsLowSurrogate(text[i + 1]))
            {
                builder.Append(character).Append(text[++i]);
            }
            else if (XmlConvert.IsXmlChar(character))
            {
                builder.Append(character);
            }
        }

        return builder.ToString();
    }

    /// <summary>On one line, for labels and titles.</summary>
    public static string Line(string? text) =>
        string.Join(' ', Clean(text).Split(['\r', '\n', '\t'], StringSplitOptions.RemoveEmptyEntries)).Trim();
}
