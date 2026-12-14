using MindMapTogether.Domain.Maps;

namespace MindMapTogether.Domain.Operations;

/// <summary>
/// People and the Builder write the outcome together, and what people write wins: agents cannot
/// change or remove it, and cannot bring back what people took out (ADR 0007).
/// </summary>
internal static partial class OperationRules
{
    private static Step UpdateOutcome(MapState state, Operation operation, UpdateOutcomePayload payload)
    {
        if (payload is { Summary: null, KeyIdeas: null, Decisions: null, OpenQuestions: null, NextSteps: null })
        {
            return PayloadLimits.Invalid("There is nothing to update.");
        }

        var rejection = PayloadLimits.CheckText(payload.Summary)
            ?? PayloadLimits.CheckItems(payload.KeyIdeas)
            ?? PayloadLimits.CheckItems(payload.Decisions)
            ?? PayloadLimits.CheckItems(payload.OpenQuestions)
            ?? PayloadLimits.CheckItems(payload.NextSteps);
        if (rejection is not null)
        {
            return rejection;
        }

        var outcome = state.Outcome;
        if (operation.Actor.Kind == ActorKind.Human)
        {
            // A list from somebody's screen can be old, and would undo what others did since.
            return payload is { KeyIdeas: null, Decisions: null, OpenQuestions: null, NextSteps: null, Summary: { } text }
                ? state with { Outcome = WithSummaryOf(outcome, operation, text.Trim()) }
                : PayloadLimits.Invalid("People change the items of the outcome one by one.");
        }

        var next = outcome with
        {
            Summary = outcome.SummaryEditedBy is null ? payload.Summary?.Trim() ?? outcome.Summary : outcome.Summary,
            KeyIdeas = Combine(outcome, OutcomeSection.KeyIdeas, outcome.KeyIdeas, payload.KeyIdeas, Release),
            Decisions = Combine(outcome, OutcomeSection.Decisions, outcome.Decisions, payload.Decisions, Release),
            OpenQuestions = Combine(
                outcome, OutcomeSection.OpenQuestions, outcome.OpenQuestions, payload.OpenQuestions, Release),
            NextSteps = Combine(
                outcome, OutcomeSection.NextSteps, outcome.NextSteps, payload.NextSteps,
                step => step with { EditedBy = null }),
            UpdatedAt = operation.Timestamp,
        };
        return (PayloadLimits.CheckCount(next.KeyIdeas)
            ?? PayloadLimits.CheckCount(next.Decisions)
            ?? PayloadLimits.CheckCount(next.OpenQuestions)
            ?? PayloadLimits.CheckCount(next.NextSteps)) is { } tooMany
                ? tooMany
                : state with { Outcome = next };

        static OutcomeItem Release(OutcomeItem item) => item with { EditedBy = null };
    }

    private static Step SetOutcomeItem(MapState state, Operation operation, SetOutcomeItemPayload payload)
    {
        var isStep = payload.Section == OutcomeSection.NextSteps;
        var rejection = PayloadLimits.CheckDefined<OutcomeSection>(payload.Section)
            ?? PayloadLimits.CheckId(payload.ItemId)
            ?? PayloadLimits.CheckRequiredText(payload.Text)
            ?? PayloadLimits.CheckText(payload.Detail)
            ?? PayloadLimits.CheckOwner(payload.Owner);
        if (rejection is not null)
        {
            return rejection;
        }

        if (isStep ? payload.Detail is not null : payload.Owner is not null || payload.DueDate is not null)
        {
            return PayloadLimits.Invalid("This section does not have such a field.");
        }

        var outcome = state.Outcome;
        var text = payload.Text.Trim();
        var next = isStep
            ? outcome with
            {
                NextSteps = Put(outcome.NextSteps, new NextStep(
                    payload.ItemId, text, NormalizeBody(payload.Owner)?.Trim(), payload.DueDate,
                    NodeOf(outcome.NextSteps), operation.Actor)),
            }
            : outcome.With(payload.Section, Put(outcome.ItemsOf(payload.Section), new OutcomeItem(
                payload.ItemId, text, NormalizeBody(payload.Detail)?.Trim(),
                NodeOf(outcome.ItemsOf(payload.Section)), operation.Actor)));

        // Somebody who writes it again wants it back.
        next = next with
        {
            Removed = outcome.Removed?.Where(removed => removed.Section != payload.Section
                || (removed.Id != payload.ItemId && !IsSameText(removed.Text, text))).ToList(),
            UpdatedAt = operation.Timestamp,
        };
        return (PayloadLimits.CheckCount(next.NextSteps)
            ?? (isStep ? null : PayloadLimits.CheckCount(next.ItemsOf(payload.Section)))) is { } tooMany
                ? tooMany
                : state with { Outcome = next };

        string? NodeOf<T>(IReadOnlyList<T> items)
            where T : IOutcomeItem => items.FirstOrDefault(item => item.Id == payload.ItemId)?.NodeId;
    }

    private static Step RemoveOutcomeItem(MapState state, Operation operation, RemoveOutcomeItemPayload payload)
    {
        if (PayloadLimits.CheckDefined<OutcomeSection>(payload.Section) is { } rejection)
        {
            return rejection;
        }

        var outcome = state.Outcome;
        IReadOnlyList<IOutcomeItem> items = payload.Section == OutcomeSection.NextSteps
            ? outcome.NextSteps
            : outcome.ItemsOf(payload.Section);
        if (items.FirstOrDefault(item => item.Id == payload.ItemId) is not { } removed)
        {
            return Step.Reject(
                RejectionReason.OutcomeItemNotFound, $"Item '{payload.ItemId}' is not in this part of the outcome.");
        }

        var next = payload.Section == OutcomeSection.NextSteps
            ? outcome with { NextSteps = [.. outcome.NextSteps.Where(step => step.Id != removed.Id)] }
            : outcome.With(payload.Section, [.. outcome.ItemsOf(payload.Section).Where(item => item.Id != removed.Id)]);
        return state with
        {
            Outcome = next with
            {
                Removed = [.. (outcome.Removed ?? [])
                    .Append(new RemovedOutcomeItem(payload.Section, removed.Id, removed.Text, removed.NodeId))
                    .TakeLast(PayloadLimits.MaxListItems)],
                UpdatedAt = operation.Timestamp,
            },
        };
    }

    internal static IReadOnlyList<OutcomeItem> ItemsOf(this Outcome outcome, OutcomeSection section) => section switch
    {
        OutcomeSection.KeyIdeas => outcome.KeyIdeas,
        OutcomeSection.Decisions => outcome.Decisions,
        OutcomeSection.OpenQuestions => outcome.OpenQuestions,
        _ => throw new ArgumentOutOfRangeException(nameof(section), section, "This section has other items."),
    };

    internal static Outcome With(this Outcome outcome, OutcomeSection section, IReadOnlyList<OutcomeItem> items) =>
        section switch
        {
            OutcomeSection.KeyIdeas => outcome with { KeyIdeas = items },
            OutcomeSection.Decisions => outcome with { Decisions = items },
            OutcomeSection.OpenQuestions => outcome with { OpenQuestions = items },
            _ => throw new ArgumentOutOfRangeException(nameof(section), section, "This section has other items."),
        };

    /// <summary>An empty summary is an invitation to the Builder to write it again.</summary>
    private static Outcome WithSummaryOf(Outcome outcome, Operation operation, string text) => outcome with
    {
        Summary = text,
        SummaryEditedBy = text.Length > 0 ? operation.Actor : null,
        UpdatedAt = operation.Timestamp,
    };

    /// <summary>The list of an agent, in which everything that belongs to people stays as it is.</summary>
    private static IReadOnlyList<T> Combine<T>(
        Outcome outcome, OutcomeSection section, IReadOnlyList<T> current, IReadOnlyList<T>? proposed, Func<T, T> release)
        where T : IOutcomeItem
    {
        if (proposed is null)
        {
            return current;
        }

        var ofPeople = current.Where(item => item.EditedBy is not null).ToList();
        var removed = (outcome.Removed ?? []).Where(item => item.Section == section).ToList();
        var result = new List<T>();
        foreach (var item in proposed.DistinctBy(item => item.Id, StringComparer.Ordinal))
        {
            if (ofPeople.FirstOrDefault(own => own.Id == item.Id) is { } own)
            {
                result.Add(own);
            }
            else if (!ofPeople.Any(other => IsSame(item, other.Id, other.Text, other.NodeId))
                && !removed.Any(other => IsSame(item, other.Id, other.Text, other.NodeId)))
            {
                result.Add(release(item));
            }
        }

        return [.. result, .. ofPeople.Where(own => result.All(item => item.Id != own.Id))];
    }

    private static bool IsSame(IOutcomeItem item, string id, string text, string? nodeId) =>
        item.Id == id || (nodeId is not null && item.NodeId == nodeId) || IsSameText(item.Text, text);

    private static bool IsSameText(string left, string right) =>
        string.Equals(left.Trim(), right.Trim(), StringComparison.OrdinalIgnoreCase);

    private static IReadOnlyList<T> Put<T>(IReadOnlyList<T> items, T item)
        where T : IOutcomeItem =>
        items.Any(other => other.Id == item.Id)
            ? [.. items.Select(other => other.Id == item.Id ? item : other)]
            : [.. items, item];
}
