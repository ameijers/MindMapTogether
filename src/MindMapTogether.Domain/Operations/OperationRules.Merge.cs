using MindMapTogether.Domain.Maps;

namespace MindMapTogether.Domain.Operations;

internal static partial class OperationRules
{
    private static Step MergeNodes(MapState state, MergeNodesPayload payload)
    {
        if (PayloadLimits.CheckLabel(payload.Label) is { } rejection)
        {
            return rejection;
        }

        var ids = payload.NodeIds.Distinct(StringComparer.Ordinal).ToList();
        if (ids.Count is < 2 or > PayloadLimits.MaxListItems)
        {
            return PayloadLimits.Invalid($"A merge needs 2 to {PayloadLimits.MaxListItems} different nodes.");
        }

        var nodes = new List<Node>();
        foreach (var id in ids)
        {
            if (state.FindActiveNode(id) is not { } node)
            {
                return NodeNotFound(id);
            }

            if (node.Id == state.RootNodeId)
            {
                return RootIsProtected();
            }

            if (node.Status != SuggestionStatus.Accepted)
            {
                return StillProposed(node);
            }

            nodes.Add(node);
        }

        var survivor = nodes[0];
        var absorbed = nodes.Skip(1).ToList();
        var absorbedIds = absorbed.Select(node => node.Id).ToHashSet(StringComparer.Ordinal);

        // If the survivor is somewhere below an absorbed node, it takes the place of the highest one.
        // Otherwise it could end up below its own new children.
        var place = state.AncestorsOf(survivor).LastOrDefault(node => absorbedIds.Contains(node.Id)) ?? survivor;

        var merged = survivor with
        {
            ParentId = place.ParentId,
            Order = place.Order,
            Label = payload.Label.Trim(),
            // May exceed the limit for a single edit: losing text would be worse.
            Body = NormalizeBody(string.Join("\n\n", nodes.Select(node => node.Body).Where(body => body is not null))),
            Priority = nodes.Select(node => node.Priority).FirstOrDefault(priority => priority is not null),
            Sources = [.. nodes.SelectMany(node => node.Sources).Distinct()],
            Tags = [.. nodes.SelectMany(node => node.Tags).Distinct(StringComparer.Ordinal)],
            // The groups of children come along with the children.
            Groups = NullIfEmpty([.. nodes.SelectMany(node => node.GroupsOf())]),
        };

        var next = AdoptChildren(state.With(merged), merged.Id, absorbed, absorbedIds);
        next = RedirectEdges(next, merged.Id, absorbed, absorbedIds);
        next = RedirectParents(next, merged.Id, place.ParentId, absorbedIds);
        next = next.With(absorbed.Select(node => node with { IsDeleted = true }));
        return DiscardOrphanedProposals(next);
    }

    private static MapState AdoptChildren(
        MapState state, string survivorId, List<Node> absorbed, HashSet<string> absorbedIds)
    {
        var order = state.ChildrenOf(survivorId).Select(node => node.Order).DefaultIfEmpty(-OrderGap).Max();

        var adopted = absorbed
            .SelectMany(node => state.ChildrenOf(node.Id))
            .Where(child => child.Id != survivorId && !absorbedIds.Contains(child.Id))
            .Select(child => child with { ParentId = survivorId, Order = order += OrderGap })
            .ToList();

        return state.With(adopted);
    }

    /// <summary>
    /// What was also below an absorbed node is now also below the survivor, and an absorbed node in a
    /// group is replaced by the survivor. Loops and duplicates are dropped when the map is tidied.
    /// </summary>
    private static MapState RedirectParents(
        MapState state, string survivorId, string? parentId, HashSet<string> absorbedIds)
    {
        string Redirect(string id) => absorbedIds.Contains(id) ? survivorId : id;

        var changed = state.Nodes.Values
            .Where(node => node.IsActive() && !absorbedIds.Contains(node.Id)
                && node.ExtraParentsOf().Any(absorbedIds.Contains))
            .Select(node => node with { ExtraParentIds = [.. node.ExtraParentsOf().Select(Redirect).Distinct()] })
            .ToList();
        state = state.With(changed);

        if (parentId is not null && state.Nodes.TryGetValue(parentId, out var parent)
            && parent.GroupsOf().Any(group => group.NodeIds.Any(absorbedIds.Contains)))
        {
            state = state.With(parent with
            {
                Groups = [.. parent.GroupsOf().Select(group =>
                    group with { NodeIds = [.. group.NodeIds.Select(Redirect).Distinct()] })],
            });
        }

        return state;
    }

    private static MapState RedirectEdges(
        MapState state, string survivorId, List<Node> absorbed, HashSet<string> absorbedIds)
    {
        // Accepted links go first, so that they win from a proposed duplicate.
        var edges = state.ActiveEdgesOf(absorbed)
            .OrderBy(edge => edge.Status)
            .ThenBy(edge => edge.Id, StringComparer.Ordinal)
            .ToList();

        foreach (var edge in edges)
        {
            var redirected = edge with
            {
                FromId = absorbedIds.Contains(edge.FromId) ? survivorId : edge.FromId,
                ToId = absorbedIds.Contains(edge.ToId) ? survivorId : edge.ToId,
            };

            var duplicate = FindDuplicate(state, redirected);
            if (redirected.FromId == redirected.ToId)
            {
                state = state.With(edge with { IsDeleted = true });
            }
            else if (duplicate is null)
            {
                state = state.With(redirected);
            }
            else if (duplicate.Status == SuggestionStatus.Proposed && edge.Status == SuggestionStatus.Accepted)
            {
                state = state.With(duplicate with { Status = SuggestionStatus.Rejected }).With(redirected);
            }
            else
            {
                state = state.With(edge with { IsDeleted = true });
            }
        }

        return state;
    }
}
