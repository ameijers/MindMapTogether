using System.Text.Json;
using MindMapTogether.Domain.Maps;

namespace MindMapTogether.Domain.Tests;

/// <summary>Turns a state into text, so that two states can be compared by content.</summary>
internal static class Snapshot
{
    private static readonly JsonSerializerOptions Indented = new() { WriteIndented = true };

    /// <summary>Everything in the state.</summary>
    public static string Of(MapState state) => ToText(new
    {
        state.TenantId,
        state.MapId,
        state.RootNodeId,
        state.Version,
        state.Phase,
        Nodes = state.Nodes.Values.OrderBy(node => node.Id, StringComparer.Ordinal),
        Edges = state.Edges.Values.OrderBy(edge => edge.Id, StringComparer.Ordinal),
        Changes = state.ProposedChanges.Values.OrderBy(change => change.Id, StringComparer.Ordinal),
        state.Outcome,
    });

    /// <summary>Only what a user sees: no removed items, version or timestamps.</summary>
    public static string VisibleContentOf(MapState state) => ToText(new
    {
        state.Phase,
        Nodes = state.Nodes.Values.Where(node => node.IsActive()).OrderBy(node => node.Id, StringComparer.Ordinal),
        Edges = state.Edges.Values.Where(edge => edge.IsActive()).OrderBy(edge => edge.Id, StringComparer.Ordinal),
        Changes = state.ProposedChanges.Values
            .Where(change => change.Status == SuggestionStatus.Proposed)
            .OrderBy(change => change.Id, StringComparer.Ordinal),
        Outcome = state.Outcome with { UpdatedAt = default },
    });

    private static string ToText(object value) => JsonSerializer.Serialize(value, Indented);
}
