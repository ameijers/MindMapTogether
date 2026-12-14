using System.Globalization;
using System.Text;
using MindMapTogether.Domain.Maps;

namespace MindMapTogether.Agents.Context;

/// <summary>Writes the outcome as text for the Builder, with short ids for the items.</summary>
internal static class OutcomeText
{
    /// <summary>An id is only unique within its section.</summary>
    public static string KeyOf(OutcomeSection section, string itemId) => $"{section}/{itemId}";

    public static string Write(Outcome outcome, NodeAliases items, NodeAliases nodes)
    {
        var text = new StringBuilder("Summary")
            .Append(ByPerson(outcome.SummaryEditedBy)).Append(": ")
            .Append(outcome.Summary.Length > 0 ? UntrustedText.OneLine(outcome.Summary) : "(empty)");
        WriteItems(OutcomeSection.KeyIdeas, "Key ideas", outcome.KeyIdeas, item => item.Detail);
        WriteItems(OutcomeSection.Decisions, "Decisions", outcome.Decisions, item => item.Detail);
        WriteItems(OutcomeSection.OpenQuestions, "Open questions and risks", outcome.OpenQuestions, item => item.Detail);
        WriteItems(OutcomeSection.NextSteps, "Next steps", outcome.NextSteps, step => string.Join(
            ", ",
            new[]
            {
                step.Owner is null ? null : $"owner {step.Owner}",
                step.DueDate is { } date ? $"due {date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)}" : null,
            }.OfType<string>()));

        if (outcome.Removed is { Count: > 0 } removed)
        {
            text.Append("\nTaken out by people, so leave it out:");
            foreach (var item in removed)
            {
                text.Append("\n- ").Append(UntrustedText.OneLine(item.Text));
            }
        }

        return text.ToString();

        void WriteItems<T>(OutcomeSection section, string title, IReadOnlyList<T> list, Func<T, string?> detailOf)
            where T : IOutcomeItem
        {
            text.Append('\n').Append(title).Append(list.Count > 0 ? ":" : ": (empty)");
            foreach (var item in list)
            {
                text.Append("\n- ").Append(items.Of(KeyOf(section, item.Id))).Append(ByPerson(item.EditedBy))
                    .Append(' ').Append(UntrustedText.OneLine(item.Text));
                if (detailOf(item) is { Length: > 0 } detail)
                {
                    text.Append(" | ").Append(UntrustedText.OneLine(detail));
                }

                if (item.NodeId is { } nodeId)
                {
                    text.Append(" | from ").Append(nodes.Of(nodeId));
                }
            }
        }
    }

    private static string? ByPerson(Actor? editedBy) => editedBy is null ? null : " (by a person, keep it)";
}
