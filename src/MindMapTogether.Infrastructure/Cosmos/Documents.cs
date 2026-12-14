using MindMapTogether.Domain.Chat;
using MindMapTogether.Domain.Documents;
using MindMapTogether.Domain.Maps;
using MindMapTogether.Domain.Operations;
using MindMapTogether.Domain.Runs;
using MindMapTogether.Domain.Usage;

namespace MindMapTogether.Infrastructure.Cosmos;

// How things are stored. Each document has the properties of its partition key at the top level.

/// <summary>A map in the maps container.</summary>
internal sealed record MapDocument(string Id, string TenantId, Map Map, DateTimeOffset? DeletedAt = null);

/// <summary>
/// The start of a snapshot: everything but the items, plus the version of each part. A part that is
/// not listed does not exist.
/// </summary>
internal sealed record SnapshotHeaderDocument(
    string Id,
    string TenantId,
    string MapId,
    string Type,
    long Version,
    string RootNodeId,
    Phase Phase,
    Outcome Outcome,
    IReadOnlyDictionary<int, long> PartVersions)
{
    public const string TypeName = "snapshot";
    public const string DocumentId = "snapshot";
}

/// <summary>Some of the items of a snapshot (see <see cref="SnapshotParts"/>).</summary>
/// <param name="Version">The operation that last changed this part.</param>
internal sealed record SnapshotPartDocument(
    string Id,
    string TenantId,
    string MapId,
    string Type,
    int Number,
    long Version,
    IReadOnlyList<Node> Nodes,
    IReadOnlyList<Edge> Edges,
    IReadOnlyList<ProposedChange> ProposedChanges)
{
    public const string TypeName = "snapshotPart";

    public static string DocumentId(int number) => $"snapshot-part-{number}";
}

/// <summary>One entry of the operation log. The id contains the sequence number, so each number is used once.</summary>
internal sealed record OperationDocument(
    string Id,
    string TenantId,
    string MapId,
    string Type,
    long Seq,
    string OperationId,
    string? ClientOpId,
    ActorKind ActorKind,
    string ActorId,
    AppliedOperation Entry)
{
    public const string TypeName = "operation";

    public static string DocumentId(long seq) => $"operation-{seq}";
}

internal sealed record ChatMessageDocument(
    string Id,
    string TenantId,
    string MapId,
    string Type,
    string MessageId,
    ChatMessage Message)
{
    public const string TypeName = "message";
}

/// <summary>A file or link that was added to a map. Its content is in blob storage.</summary>
internal sealed record AddedDocument(
    string Id,
    string TenantId,
    string MapId,
    string Type,
    DocumentInfo Document)
{
    public const string TypeName = "document";

    public static string DocumentId(string id) => $"document-{id}";
}

internal sealed record UsageDocument(string Id, string TenantId, string MapId, UsageRecord Usage);

internal sealed record RunDocument(string Id, string TenantId, string MapId, AgentRun Run);
