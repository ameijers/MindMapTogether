using System.Collections.Immutable;
using MindMapTogether.Domain.Maps;

namespace MindMapTogether.Domain.Operations;

/// <summary>
/// Undo works per field: every field the original operation changed goes back to its old value, as
/// long as nobody changed that same field since. Other fields keep their later changes.
/// </summary>
internal static class UndoRules
{
    private static readonly ImmutableArray<IField<Node>> NodeFields =
    [
        Field<Node>.Of(node => node.ParentId, (node, value) => node with { ParentId = value }),
        Field<Node>.Of(node => node.Label, (node, value) => node with { Label = value }),
        Field<Node>.Of(node => node.Body, (node, value) => node with { Body = value }),
        Field<Node>.Of(node => node.Type, (node, value) => node with { Type = value }),
        Field<Node>.Of(node => node.Status, (node, value) => node with { Status = value }),
        Field<Node>.Of(node => node.Priority, (node, value) => node with { Priority = value }),
        Field<Node>.Of(node => node.ManualPosition, (node, value) => node with { ManualPosition = value }),
        Field<Node>.OfList(node => node.Sources, (node, value) => node with { Sources = value }),
        Field<Node>.OfList(node => node.Tags, (node, value) => node with { Tags = value }),
        Field<Node>.Of(node => node.IsDeleted, (node, value) => node with { IsDeleted = value }),
        // The parts of a task one by one, so that undoing a tick leaves a new owner alone.
        Field<Node>.Of(node => node.Task?.Done ?? false, (node, value) => WithTask(node, task => task with { Done = value })),
        Field<Node>.Of(node => node.Task?.Owner, (node, value) => WithTask(node, task => task with { Owner = value })),
        Field<Node>.Of(node => node.Task?.DueDate, (node, value) => WithTask(node, task => task with { DueDate = value })),
        // The look too: undoing a new colour leaves a new icon alone.
        Field<Node>.Of(node => node.Style?.Color, (node, value) => WithStyle(node, style => style with { Color = value })),
        Field<Node>.Of(node => node.Style?.Icon, (node, value) => WithStyle(node, style => style with { Icon = value })),
        Field<Node>.Of(node => node.Style?.Shape, (node, value) => WithStyle(node, style => style with { Shape = value })),
        Field<Node>.OfList(
            node => node.ExtraParentsOf(), (node, value) => node with { ExtraParentIds = value.Count == 0 ? null : value }),
        Field<Node>.OfList(node => node.GroupsOf(), (node, value) => node with { Groups = value.Count == 0 ? null : value }),
        // Siblings can be renumbered by somebody else's insert. That must not block an undo.
        Field<Node>.Of(node => node.Order, (node, value) => node with { Order = value }, canConflict: false),
    ];

    private static readonly ImmutableArray<IField<Edge>> EdgeFields =
    [
        Field<Edge>.Of(edge => edge.FromId, (edge, value) => edge with { FromId = value }),
        Field<Edge>.Of(edge => edge.ToId, (edge, value) => edge with { ToId = value }),
        Field<Edge>.Of(edge => edge.Status, (edge, value) => edge with { Status = value }),
        Field<Edge>.Of(edge => edge.IsDeleted, (edge, value) => edge with { IsDeleted = value }),
    ];

    private static readonly ImmutableArray<IField<ProposedChange>> ProposedChangeFields =
    [
        Field<ProposedChange>.Of(change => change.Status, (change, value) => change with { Status = value }),
    ];

    private static readonly ImmutableArray<IField<Outcome>> OutcomeFields =
    [
        Field<Outcome>.Of(outcome => outcome.Summary, (outcome, value) => outcome with { Summary = value }),
        Field<Outcome>.Of(
            outcome => outcome.SummaryEditedBy, (outcome, value) => outcome with { SummaryEditedBy = value }),
    ];

    private interface IField<T>
    {
        bool AreEqual(T left, T right);

        /// <summary>Whether the field still has the value the original operation gave it.</summary>
        bool IsUnchanged(T current, T after);

        T Copy(T source, T target);
    }

    public static Step Undo(MapState state, Operation operation, UndoPayload payload)
    {
        if (payload.Original is not { } original)
        {
            return PayloadLimits.Invalid("An undo must contain the changes of the original operation.");
        }

        var nodes = RevertAll(
            state.Nodes, original.Nodes, NodeFields, node => node.Id, node => node with { IsDeleted = true });
        var edges = RevertAll(
            state.Edges, original.Edges, EdgeFields, edge => edge.Id, edge => edge with { IsDeleted = true });
        var changes = RevertAll(
            state.ProposedChanges, original.ProposedChanges, ProposedChangeFields, change => change.Id,
            change => change with { Status = SuggestionStatus.Rejected });

        if (nodes is null || edges is null || changes is null
            || (original.Phase is { } phase && state.Phase != phase.After))
        {
            return Conflict();
        }

        var outcome = state.Outcome;
        if (original.Outcome is { Before: { } before } outcomeChange)
        {
            if (RevertOutcome(outcome, before, outcomeChange.After) is not { } reverted)
            {
                return Conflict();
            }

            outcome = reverted with { UpdatedAt = operation.Timestamp };
        }

        var next = OperationRules.DiscardOrphanedProposals(state with
        {
            Nodes = nodes,
            Edges = edges,
            ProposedChanges = changes,
            Phase = original.Phase?.Before ?? state.Phase,
            Outcome = outcome,
        });

        // Others may have built on the original, for example by adding a child to a node that would go.
        return MapInvariants.FindViolations(next).Count == 0 ? next : Conflict();
    }

    /// <summary>Returns null when somebody has changed one of the same fields since.</summary>
    private static ImmutableDictionary<string, T>? RevertAll<T>(
        ImmutableDictionary<string, T> items,
        IReadOnlyList<ItemChange<T>> changes,
        ImmutableArray<IField<T>> fields,
        Func<T, string> getId,
        Func<T, T> remove)
        where T : class
    {
        var result = items.ToBuilder();
        foreach (var change in changes)
        {
            var id = getId(change.After);
            if (!items.TryGetValue(id, out var current))
            {
                return null;
            }

            T? reverted;
            if (change.Before is { } before)
            {
                reverted = Revert(current, before, change.After, fields);
            }
            else
            {
                // An added item has no earlier value. Remove it, but only if it is still as it was added.
                reverted = fields.All(field => field.IsUnchanged(current, change.After)) ? remove(current) : null;
            }

            if (reverted is null)
            {
                return null;
            }

            result[id] = reverted;
        }

        return result.ToImmutable();
    }

    /// <summary>
    /// The lists go back item by item: the Builder often works on the same list at the same time, and
    /// that must not stop somebody from undoing a change to one item.
    /// </summary>
    private static Outcome? RevertOutcome(Outcome current, Outcome before, Outcome after)
    {
        if (Revert(current, before, after, OutcomeFields) is not { } result
            || RevertItems(current.KeyIdeas, before.KeyIdeas, after.KeyIdeas) is not { } keyIdeas
            || RevertItems(current.Decisions, before.Decisions, after.Decisions) is not { } decisions
            || RevertItems(current.OpenQuestions, before.OpenQuestions, after.OpenQuestions) is not { } openQuestions
            || RevertItems(current.NextSteps, before.NextSteps, after.NextSteps) is not { } nextSteps)
        {
            return null;
        }

        var removedBefore = before.Removed ?? [];
        var removedAfter = after.Removed ?? [];
        List<RemovedOutcomeItem> removed =
        [
            .. (current.Removed ?? [])
                .Where(item => removedBefore.Contains(item) || !removedAfter.Contains(item))
                .Union(removedBefore.Except(removedAfter)),
        ];
        return result with
        {
            KeyIdeas = keyIdeas,
            Decisions = decisions,
            OpenQuestions = openQuestions,
            NextSteps = nextSteps,
            Removed = removed.Count > 0 ? removed : null,
        };
    }

    private static List<T>? RevertItems<T>(
        IReadOnlyList<T> current, IReadOnlyList<T> before, IReadOnlyList<T> after)
        where T : class, IOutcomeItem
    {
        var result = current.ToList();
        foreach (var id in before.Concat(after).Select(item => item.Id).Distinct(StringComparer.Ordinal))
        {
            var (old, changed) = (Find(before, id), Find(after, id));
            if (Equals(old, changed))
            {
                continue;
            }

            var index = result.FindIndex(item => item.Id == id);
            if (!Equals(index < 0 ? null : result[index], changed))
            {
                return null;
            }

            if (index >= 0)
            {
                result.RemoveAt(index);
            }

            if (old is not null)
            {
                var place = index >= 0 ? index : before.TakeWhile(item => item.Id != id).Count();
                result.Insert(Math.Min(place, result.Count), old);
            }
        }

        return result;

        static T? Find(IReadOnlyList<T> items, string id) => items.FirstOrDefault(item => item.Id == id);
    }

    private static T? Revert<T>(T current, T before, T after, ImmutableArray<IField<T>> fields)
        where T : class
    {
        var result = current;
        foreach (var field in fields.Where(field => !field.AreEqual(before, after)))
        {
            if (!field.IsUnchanged(current, after))
            {
                return null;
            }

            result = field.Copy(before, result);
        }

        return result;
    }

    private static Node WithTask(Node node, Func<NodeTask, NodeTask> change)
    {
        var task = change(node.Task ?? new NodeTask(Done: false, Owner: null, DueDate: null));
        return node with { Task = task.IsEmpty ? null : task };
    }

    private static Node WithStyle(Node node, Func<NodeStyle, NodeStyle> change)
    {
        var style = change(node.Style ?? new NodeStyle(Color: null, Icon: null, Shape: null));
        return node with { Style = style.IsEmpty ? null : style };
    }

    private static Step Conflict() => Step.Reject(
        RejectionReason.UndoConflict, "This can no longer be undone, because the map has changed since.");

    private static class Field<T>
    {
        public static IField<T> Of<TValue>(
            Func<T, TValue> get, Func<T, TValue, T> set, bool canConflict = true) =>
            new Accessor<TValue>(get, set, EqualityComparer<TValue>.Default.Equals, canConflict);

        // Lists compare by content: after loading from storage they are different objects.
        public static IField<T> OfList<TItem>(
            Func<T, IReadOnlyList<TItem>> get, Func<T, IReadOnlyList<TItem>, T> set) =>
            new Accessor<IReadOnlyList<TItem>>(get, set, (left, right) => left.SequenceEqual(right), CanConflict: true);

        private sealed record Accessor<TValue>(
            Func<T, TValue> Get, Func<T, TValue, T> Set, Func<TValue, TValue, bool> Equal, bool CanConflict) : IField<T>
        {
            public bool AreEqual(T left, T right) => Equal(Get(left), Get(right));

            public bool IsUnchanged(T current, T after) => !CanConflict || AreEqual(current, after);

            public T Copy(T source, T target) => Set(target, Get(source));
        }
    }
}
