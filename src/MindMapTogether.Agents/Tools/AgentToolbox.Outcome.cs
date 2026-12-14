using System.ComponentModel;
using System.Globalization;
using MindMapTogether.Agents.Context;
using MindMapTogether.Domain.Maps;
using MindMapTogether.Domain.Operations;

namespace MindMapTogether.Agents.Tools;

/// <summary>Writing the outcome, which takes effect directly.</summary>
internal sealed partial class AgentToolbox
{
    /// <summary>Everything in one call: every call sends the whole conversation to the model again.</summary>
    [Description("Writes the outcome. Give only the parts that change, and for each of those the complete new list. What people wrote stays, whatever you give.")]
    public async Task<string> UpdateOutcomeAsync(
        [Description("Three to six sentences: what was explored and what came out of it.")] string? summary = null,
        [Description("The most important ideas.")] IReadOnlyList<OutcomeInput>? keyIdeas = null,
        [Description("What has been decided, with the reason as detail.")] IReadOnlyList<OutcomeInput>? decisions = null,
        [Description("What is still open: questions, and risks with their mitigation as detail.")]
        IReadOnlyList<OutcomeInput>? openQuestions = null,
        [Description("What somebody should do next, in order.")] IReadOnlyList<StepInput>? nextSteps = null,
        CancellationToken cancellationToken = default)
    {
        await round.Gate.WaitAsync(cancellationToken);
        try
        {
            if (await FindStateAsync(cancellationToken) is not { } state)
            {
                return MapIsGone;
            }

            var remarks = new List<string>();
            var before = state.Outcome;
            var payload = new UpdateOutcomePayload(
                Trimmed(summary) is { } text && text != before.Summary && before.SummaryEditedBy is null ? text : null,
                Changed(before.KeyIdeas, ItemsOf(state, OutcomeSection.KeyIdeas, keyIdeas)),
                Changed(before.Decisions, ItemsOf(state, OutcomeSection.Decisions, decisions)),
                Changed(before.OpenQuestions, ItemsOf(state, OutcomeSection.OpenQuestions, openQuestions)),
                Changed(before.NextSteps, nextSteps?
                    .Where(step => !string.IsNullOrWhiteSpace(step.Text))
                    .Select(step => new NextStep(
                        ItemIdOf(OutcomeSection.NextSteps, step.Id), step.Text.Trim(), Trimmed(step.Owner),
                        DateOf(step, remarks), AcceptedNodeOf(state, step.NodeId)))
                    .ToList()));
            if (payload is { Summary: null, KeyIdeas: null, Decisions: null, OpenQuestions: null, NextSteps: null })
            {
                return "Nothing has changed: the outcome was already like this.";
            }

            if (await SubmitAsync(state, payload, cancellationToken) is { } problem)
            {
                return problem;
            }

            result.HasUpdatedOutcome = true;
            remarks.Insert(0, "The outcome has been updated.");
            return string.Join(' ', remarks);
        }
        finally
        {
            round.Gate.Release();
        }
    }

    private List<OutcomeItem>? ItemsOf(MapState state, OutcomeSection section, IReadOnlyList<OutcomeInput>? items) =>
        items?
            .Where(item => !string.IsNullOrWhiteSpace(item.Text))
            .Select(item => new OutcomeItem(
                ItemIdOf(section, item.Id), item.Text.Trim(), Trimmed(item.Detail), AcceptedNodeOf(state, item.NodeId)))
            .ToList();

    /// <summary>Null when the list is the same as the current one, so that nothing is stored or sent for nothing.</summary>
    private static List<T>? Changed<T>(IReadOnlyList<T> current, List<T>? proposed)
        where T : IOutcomeItem =>
        proposed is null || proposed.SequenceEqual(current) ? null : proposed;

    /// <summary>The existing item that the model means, or a new id.</summary>
    private string ItemIdOf(OutcomeSection section, string? alias)
    {
        var start = OutcomeText.KeyOf(section, string.Empty);
        return round.OutcomeAliases.Find(alias) is { } key && key.StartsWith(start, StringComparison.Ordinal)
            ? key[start.Length..]
            : NewId();
    }

    private string? AcceptedNodeOf(MapState state, string? alias) =>
        alias is not null && FindNode(state, alias) is { Status: SuggestionStatus.Accepted } node ? node.Id : null;

    private static DateOnly? DateOf(StepInput step, List<string> remarks)
    {
        if (string.IsNullOrWhiteSpace(step.DueDate))
        {
            return null;
        }

        if (DateOnly.TryParseExact(
            step.DueDate.Trim(), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date))
        {
            return date;
        }

        remarks.Add($"The due date '{step.DueDate}' was left out, because it is not a date.");
        return null;
    }
}

internal sealed record OutcomeInput(
    [property: Description("One short sentence.")] string Text,
    [property: Description("The id of an existing item that you keep or change, such as o3. Leave it out for a new one.")]
    string? Id = null,
    [property: Description("The reason or the mitigation, in one sentence, when it is known.")] string? Detail = null,
    [property: Description("The node it comes from, such as n12.")] string? NodeId = null);

internal sealed record StepInput(
    [property: Description("One action, starting with a verb.")] string Text,
    [property: Description("The id of an existing item that you keep or change, such as o3. Leave it out for a new one.")]
    string? Id = null,
    [property: Description("Who does it. Only when people have said so.")] string? Owner = null,
    [property: Description("When it should be done, as yyyy-MM-dd. Only when people have said so.")] string? DueDate = null,
    [property: Description("The node it comes from, such as n12.")] string? NodeId = null);
