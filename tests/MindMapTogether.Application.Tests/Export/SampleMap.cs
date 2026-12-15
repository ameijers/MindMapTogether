using System.Collections.Immutable;
using MindMapTogether.Application.Maps;
using MindMapTogether.Domain.Maps;
using MindMapTogether.Domain.Operations;

namespace MindMapTogether.Application.Tests.Export;

/// <summary>
/// A map with something of everything an export has to handle: suggestions that are still open or were
/// rejected, deleted nodes, links, sources, the Outcome, and text that Markdown and XML must escape.
/// </summary>
internal static class SampleMap
{
    public const string TenantId = "tenant-1";
    public const string MapId = "map-1";
    public const string Root = "root";
    public const string Question = "who";
    public const string Commuters = "commuters";
    public const string Sunday = "sunday";
    public const string Money = "money";
    public const string Rent = "rent";
    public const string Fees = "fees";
    public const string Ghost = "ghost";
    public const string Rejected = "rejected";
    public const string Deleted = "deleted";

    public static readonly Actor Alice = new(ActorKind.Human, "alice", "Alice");
    public static readonly Actor Explorer = new(ActorKind.Agent, "explorer", "Explorer");
    public static readonly DateTimeOffset Moment = new(2026, 12, 15, 10, 0, 0, TimeSpan.Zero);

    public static readonly SourceRef Count = new(
        SourceKind.Document, "doc-1", "Cycle traffic count.pdf", "page 3", "2,400 cyclists pass every working day.",
        Url: null);

    public static readonly SourceRef RentPage = new(
        SourceKind.Web, DocumentId: string.Empty, "Rents in the city", "example.com", "Rents rise by 4% a year.",
        "https://example.com/rents");

    public static Map Map(string? tenantId = null) =>
        new(
            MapId, tenantId ?? TenantId, "Coffee bar: for cyclists?", "Find out whether a coffee bar pays off.",
            OutcomeType.BusinessCase, Phase.Challenge, Alice.Id,
            [new MapMember("alice", "Alice", MapRole.Owner), new MapMember("bob", "Bob", MapRole.Viewer)],
            MapService.DefaultSettings, 12, Moment, Moment);

    public static MapState State(string? tenantId = null)
    {
        Node[] nodes =
        [
            Node(Root, parent: null, "Coffee bar for cyclists", order: 0),
            Node(Question, Root, "Who comes here?", order: 1, type: NodeType.Question) with
            {
                Groups = [new NodeGroup("group-1", "Riders", NodeColor.Teal, [Commuters, Sunday])],
            },
            Node(Commuters, Question, "Commuters on the fast route", order: 1, priority: Priority.High,
                body: "Most pass **before 9**.\n\nThey want to be quick.\u0001", sources: [Count]),
            Node(Sunday, Question, "Sunday groups", order: 2) with { ExtraParentIds = [Money] },
            Node(Money, Root, "Money", order: 2),
            Node(Rent, Money, "Rent goes up after year one", order: 1, type: NodeType.Risk, sources: [RentPage, Count]),
            Node(Fees, Money, "Fees & <taxes> | 10% *net*", order: 2),
            Node(Ghost, Money, "Two rainy months", order: 3, type: NodeType.Risk, status: SuggestionStatus.Proposed),
            Node(Rejected, Root, "A drone delivery", order: 3, status: SuggestionStatus.Rejected),
            Node(Deleted, Root, "Old idea", order: 4) with { IsDeleted = true },
        ];
        Edge[] edges =
        [
            new("edge-1", MapId, Commuters, Money, RelationType.Supports, SuggestionStatus.Accepted, Alice, null),
            new("edge-2", MapId, Sunday, Rent, RelationType.Contradicts, SuggestionStatus.Proposed, Explorer, "run-1"),
            new("edge-3", MapId, Sunday, Deleted, RelationType.RelatedTo, SuggestionStatus.Accepted, Alice, null),
        ];
        var change = new ProposedChange(
            "change-1", 10, new SetPriorityPayload(Sunday, Priority.Low), SuggestionStatus.Proposed, Explorer, null,
            Moment);
        var outcome = new Outcome(
            MapId,
            "We looked at who passes.\n\nThe kiosk at the bridge is the best place.",
            [new OutcomeItem("k1", "Commuters are the main guests", "They pass before 9.", Commuters)],
            [new OutcomeItem("d1", "Rent the kiosk next to the bridge", "Most cyclists pass there.")],
            [new OutcomeItem("q1", "How many still cycle in winter?")],
            [new NextStep("s1", "Ask the council about the permit", "Sam", new DateOnly(2027, 1, 15), Money)],
            Moment);

        return new MapState
        {
            TenantId = tenantId ?? TenantId,
            MapId = MapId,
            RootNodeId = Root,
            Version = 12,
            Phase = Phase.Challenge,
            Nodes = nodes.ToImmutableDictionary(node => node.Id),
            Edges = edges.ToImmutableDictionary(edge => edge.Id),
            ProposedChanges = ImmutableDictionary<string, ProposedChange>.Empty.Add(change.Id, change),
            Outcome = outcome,
        };
    }

    private static Node Node(
        string id, string? parent, string label, int order, NodeType type = NodeType.Idea,
        Priority? priority = null, string? body = null, IReadOnlyList<SourceRef>? sources = null,
        SuggestionStatus status = SuggestionStatus.Accepted) =>
        new(
            id, MapId, parent, label, body, type, status, status == SuggestionStatus.Accepted ? Alice : Explorer,
            sources ?? [], priority, ManualPosition: id == Money ? new Position(400, 120) : null, order,
            Tags: id == Commuters ? ["guests"] : [], RunId: null);
}
