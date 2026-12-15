using System.Collections.Immutable;
using System.Text.Json;
using MindMapTogether.Application.Export;
using MindMapTogether.Application.Security;
using MindMapTogether.Domain.Maps;
using MindMapTogether.Domain.Operations;

namespace MindMapTogether.Application.Maps;

/// <summary>
/// Starts a new map from an exported <see cref="MapFile"/>. The person who imports it is the owner, and
/// everything on it counts as accepted and as theirs. The file is untrusted: every limit of a normal
/// map applies, and all ids are new.
/// </summary>
public sealed class MapImportService(IMapRepository maps, TimeProvider timeProvider)
{
    /// <summary>A new map is saved in one transaction, and Cosmos DB takes at most 2 MB at once.</summary>
    public const int MaxFileBytes = 1_500_000;

    public const int MaxNodes = 2_000;
    public const int MaxLinks = 2_000;

    private const int MaxUrlLength = 2_000;
    private const double MaxCoordinate = 1_000_000;

    private static readonly JsonSerializerOptions Json = MapJson.CreateOptions();

    public async Task<ServiceResult<Map>> ImportAsync(
        ICurrentUser user, Stream content, CancellationToken cancellationToken)
    {
        if (await Upload.ReadAtMostAsync(content, MaxFileBytes, cancellationToken) is not { } bytes)
        {
            return ServiceResult.Invalid<Map>(
                $"This file is too large. A map file can be at most {MaxFileBytes / 1_000_000.0:0.#} MB.");
        }

        MapFile? file;
        try
        {
            file = JsonSerializer.Deserialize<MapFile>(bytes, Json);
        }
        catch (JsonException)
        {
            file = null;
        }

        if (file is null || file.Format != MapFile.FormatName)
        {
            return ServiceResult.Invalid<Map>("This is not a map that was exported from MindMapTogether.");
        }

        if (file.Version != MapFile.CurrentVersion)
        {
            return ServiceResult.Invalid<Map>(file.Version > MapFile.CurrentVersion
                ? "This map was exported by a newer version of MindMapTogether."
                : "This version of the map file is not supported.");
        }

        if (Check(file) is { } error)
        {
            return ServiceResult.Invalid<Map>($"This map file cannot be imported. {error}");
        }

        var (map, state) = Create(user, file, timeProvider.GetUtcNow());
        if (MapInvariants.FindViolations(state) is [var violation, ..])
        {
            return ServiceResult.Invalid<Map>($"This map file cannot be imported. {violation}");
        }

        await maps.CreateAsync(user.TenantId, map, state, cancellationToken);
        return ServiceResult.Ok(map);
    }

    private static string? Check(MapFile file)
    {
        if (string.IsNullOrWhiteSpace(file.Title) || file.Title.Trim().Length > PayloadLimits.MaxLabelLength)
        {
            return $"A title must have 1 to {PayloadLimits.MaxLabelLength} characters.";
        }

        if (file.Goal.Length > PayloadLimits.MaxTextLength)
        {
            return $"A goal can have at most {PayloadLimits.MaxTextLength} characters.";
        }

        if (!Enum.IsDefined(file.OutcomeType) || !Enum.IsDefined(file.Phase) || !Enum.IsDefined(file.Layout))
        {
            return "The outcome type, the phase or the layout does not exist.";
        }

        if (file.Nodes.Count is 0 or > MaxNodes || file.Links.Count > MaxLinks)
        {
            return $"A map can have at most {MaxNodes} nodes and {MaxLinks} links.";
        }

        var ids = new HashSet<string>(StringComparer.Ordinal);
        foreach (var node in file.Nodes)
        {
            if (string.IsNullOrWhiteSpace(node.Id) || node.Id.Length > PayloadLimits.MaxIdLength || !ids.Add(node.Id))
            {
                return "Every node needs an id of its own.";
            }

            if (CheckNode(node) is { } problem)
            {
                return problem;
            }
        }

        if (file.Nodes.Count(node => node.ParentId is null) != 1
            || file.Nodes.SingleOrDefault(node => node.ParentId is null)?.Id != file.RootNodeId)
        {
            return "A map must have exactly one root node.";
        }

        if (file.Nodes.Any(node => node.ParentId is { } parent && !ids.Contains(parent)))
        {
            return "Every node must be below another node of the map.";
        }

        if (file.Nodes.Any(node => (node.ExtraParentIds ?? []).Any(parent => !ids.Contains(parent))
            || (node.Groups ?? []).Any(group => group.NodeIds.Any(member => !ids.Contains(member)))))
        {
            return "A node is also under, or groups, a node that is not on the map.";
        }

        if (file.Links.Any(link =>
            !ids.Contains(link.FromId) || !ids.Contains(link.ToId) || !Enum.IsDefined(link.Relation)))
        {
            return "Every link must connect two nodes of the map.";
        }

        return CheckOutcome(file.Outcome);
    }

    private static string? CheckNode(MapFileNode node)
    {
        if (string.IsNullOrWhiteSpace(node.Label) || node.Label.Length > PayloadLimits.MaxLabelLength)
        {
            return $"The text of a node must have 1 to {PayloadLimits.MaxLabelLength} characters.";
        }

        if (node.Body?.Length > PayloadLimits.MaxTextLength)
        {
            return $"The details of a node can have at most {PayloadLimits.MaxTextLength} characters.";
        }

        if (!Enum.IsDefined(node.Type) || (node.Priority is { } priority && !Enum.IsDefined(priority)))
        {
            return "A node has a type or a priority that does not exist.";
        }

        if (node.Tags.Count > PayloadLimits.MaxListItems || node.Sources.Count > PayloadLimits.MaxListItems
            || node.Tags.Any(tag => string.IsNullOrWhiteSpace(tag) || tag.Length > PayloadLimits.MaxLabelLength))
        {
            return "A node has too many tags or sources, or a tag that is empty or too long.";
        }

        if (node.Position is { } position
            && !(double.IsFinite(position.X) && double.IsFinite(position.Y)
                && Math.Abs(position.X) <= MaxCoordinate && Math.Abs(position.Y) <= MaxCoordinate))
        {
            return "A node has a place outside the map.";
        }

        if (node.Task is { } task
            && (node.Type != NodeType.Action || task.Owner is { } owner
                && (string.IsNullOrWhiteSpace(owner) || owner.Length > PayloadLimits.MaxLabelLength)))
        {
            return "Only an action can be a task, and its owner must have 1 to "
                + $"{PayloadLimits.MaxLabelLength} characters.";
        }

        if (node.Style is { } style
            && !((style.Color is not { } color || Enum.IsDefined(color))
                && (style.Icon is not { } icon || Enum.IsDefined(icon))
                && (style.Shape is not { } shape || Enum.IsDefined(shape))))
        {
            return "A node has a colour, icon or shape that does not exist.";
        }

        if (node.ExtraParentIds is { } parents
            && (parents.Count > PayloadLimits.MaxExtraParents || parents.Distinct(StringComparer.Ordinal).Count() != parents.Count
                || parents.Contains(node.Id, StringComparer.Ordinal) || parents.Contains(node.ParentId, StringComparer.Ordinal)))
        {
            return $"A node can be under at most {PayloadLimits.MaxExtraParents} other nodes, each only once.";
        }

        if (node.Groups is { } groups
            && (groups.Count > PayloadLimits.MaxListItems
                || groups.Any(group => string.IsNullOrWhiteSpace(group.Label) || group.Label.Length > PayloadLimits.MaxLabelLength
                    || !Enum.IsDefined(group.Color) || group.NodeIds.Count is 0 or > PayloadLimits.MaxGroupMembers)))
        {
            return $"A group needs a name of 1 to {PayloadLimits.MaxLabelLength} characters, a colour and 1 to "
                + $"{PayloadLimits.MaxGroupMembers} nodes.";
        }

        return node.Sources.Any(source => !IsValid(source)) ? "A source is not complete or too long." : null;
    }

    private static bool IsValid(MapFileSource source) =>
        Enum.IsDefined(source.Kind)
        && !string.IsNullOrWhiteSpace(source.Title) && source.Title.Length <= PayloadLimits.MaxLabelLength
        && !(source.Location?.Length > PayloadLimits.MaxLabelLength)
        && !(source.Snippet?.Length > PayloadLimits.MaxTextLength)
        && (source.Url is null
            || (source.Url.Length <= MaxUrlLength
                && Uri.TryCreate(source.Url, UriKind.Absolute, out var url)
                && (url.Scheme == Uri.UriSchemeHttps || url.Scheme == Uri.UriSchemeHttp)));

    private static string? CheckOutcome(MapFileOutcome outcome)
    {
        if (outcome.Summary.Length > PayloadLimits.MaxTextLength)
        {
            return $"The summary can have at most {PayloadLimits.MaxTextLength} characters.";
        }

        IReadOnlyList<MapFileOutcomeItem>[] sections = [outcome.KeyIdeas, outcome.Decisions, outcome.OpenQuestions];
        if (sections.Any(items => items.Count > PayloadLimits.MaxListItems)
            || outcome.NextSteps.Count > PayloadLimits.MaxListItems)
        {
            return $"A part of the Outcome can have at most {PayloadLimits.MaxListItems} items.";
        }

        var isValid = sections.SelectMany(items => items)
                .All(item => IsText(item.Text) && !(item.Detail?.Length > PayloadLimits.MaxTextLength))
            && outcome.NextSteps.All(step =>
                IsText(step.Text) && !(step.Owner?.Length > PayloadLimits.MaxLabelLength));
        return isValid ? null : "An item of the Outcome is empty or too long.";
    }

    private static bool IsText(string text) =>
        !string.IsNullOrWhiteSpace(text) && text.Length <= PayloadLimits.MaxTextLength;

    private static (Map Map, MapState State) Create(ICurrentUser user, MapFile file, DateTimeOffset now)
    {
        var me = user.Actor;
        var newIds = file.Nodes.ToDictionary(
            node => node.Id, _ => Guid.CreateVersion7(now).ToString(), StringComparer.Ordinal);
        string? NewId(string? oldId) => oldId is not null && newIds.TryGetValue(oldId, out var id) ? id : null;

        var mapId = Guid.CreateVersion7(now).ToString();
        var map = new Map(
            mapId, user.TenantId, file.Title.Trim(), file.Goal.Trim(), file.OutcomeType, file.Phase, user.UserId,
            [new MapMember(user.UserId, user.DisplayName, MapRole.Owner)],
            MapService.DefaultSettings with { Layout = file.Layout },
            Version: 0, now, now);

        var order = new Dictionary<string, int>(StringComparer.Ordinal);
        var nodes = ImmutableDictionary.CreateBuilder<string, Node>(StringComparer.Ordinal);
        foreach (var node in file.Nodes)
        {
            var parentId = NewId(node.ParentId);
            var place = order[parentId ?? string.Empty] = order.GetValueOrDefault(parentId ?? string.Empty) + 1;
            var id = newIds[node.Id];
            nodes[id] = new Node(
                id, mapId, parentId, node.Label.Trim(), node.Body, node.Type, SuggestionStatus.Accepted, me,
                [.. node.Sources.Select(source => new SourceRef(
                    source.Kind, source.FoundOnInternet ? string.Empty : MapFileSource.ImportedDocumentId, source.Title, source.Location, source.Snippet,
                    source.Url))],
                node.Priority, node.Position, place, [.. node.Tags.Select(tag => tag.Trim())], RunId: null,
                Task: node.Task is { IsEmpty: false } task ? task with { Owner = task.Owner?.Trim() } : null,
                Style: node.Style is { IsEmpty: false } style ? style : null,
                ExtraParentIds: node.ExtraParentIds is [_, ..] parents ? [.. parents.Select(parent => newIds[parent])] : null,
                Groups: node.Groups is [_, ..] groups
                    ? [.. groups.Select(group => new NodeGroup(
                        Guid.CreateVersion7(now).ToString(), group.Label.Trim(), group.Color,
                        [.. group.NodeIds.Select(member => newIds[member])]))]
                    : null);
        }

        var edges = ImmutableDictionary.CreateBuilder<string, Edge>(StringComparer.Ordinal);
        foreach (var link in file.Links.DistinctBy(link => (link.FromId, link.ToId, link.Relation)))
        {
            var id = Guid.CreateVersion7(now).ToString();
            edges[id] = new Edge(
                id, mapId, newIds[link.FromId], newIds[link.ToId], link.Relation, SuggestionStatus.Accepted, me,
                RunId: null);
        }

        OutcomeItem Item(MapFileOutcomeItem item) =>
            new(Guid.CreateVersion7(now).ToString(), item.Text.Trim(), item.Detail, NewId(item.NodeId), me);

        // Brought in by a person, so the agents treat it as written by that person.
        var outcome = new Outcome(
            mapId,
            file.Outcome.Summary.Trim(),
            [.. file.Outcome.KeyIdeas.Select(Item)],
            [.. file.Outcome.Decisions.Select(Item)],
            [.. file.Outcome.OpenQuestions.Select(Item)],
            [.. file.Outcome.NextSteps.Select(step => new NextStep(
                Guid.CreateVersion7(now).ToString(), step.Text.Trim(), step.Owner, step.DueDate, NewId(step.NodeId), me))],
            now,
            SummaryEditedBy: file.Outcome.Summary.Trim().Length > 0 ? me : null);

        var state = new MapState
        {
            TenantId = user.TenantId,
            MapId = mapId,
            RootNodeId = newIds[file.RootNodeId],
            Version = 0,
            Phase = file.Phase,
            Nodes = nodes.ToImmutable(),
            Edges = edges.ToImmutable(),
            ProposedChanges = ImmutableDictionary<string, ProposedChange>.Empty,
            Outcome = outcome,
        };
        return (map, state);
    }
}
