using MindMapTogether.Domain.Chat;
using MindMapTogether.Domain.Documents;
using MindMapTogether.Domain.Maps;
using MindMapTogether.Domain.Operations;
using MindMapTogether.Domain.Runs;

namespace MindMapTogether.Application.Live;

/// <summary>Tells everybody who has a map open what has happened on it.</summary>
public interface IMapNotifier
{
    Task OperationAppliedAsync(AppliedOperation operation);

    Task MessagePostedAsync(ChatMessage message);

    Task MessageDeltaAsync(MessageDelta delta);

    Task DocumentChangedAsync(DocumentChange change);

    Task TeamStatusChangedAsync(TeamStatus status);

    /// <summary>The owner has changed the settings of the map.</summary>
    Task MapSettingsChangedAsync(Map map);

    /// <summary>A run of "Let the team work" has started, gone a step further or ended.</summary>
    Task RunChangedAsync(AgentRun run);

    Task UsageChangedAsync(UsageChange change);
}

/// <summary>Something was used that costs money.</summary>
/// <param name="MapCost">The total of the map until now.</param>
public sealed record UsageChange(string TenantId, string MapId, decimal MapCost, string Currency);

/// <summary>A document was added, is being read, is ready or was deleted.</summary>
/// <param name="Status">Null when the document is no longer there.</param>
public sealed record DocumentChange(
    string TenantId, string MapId, string DocumentId, DocumentStatus? Status, string? Error);

/// <summary>
/// A piece of a message that an agent is still writing. The first one has no text and says that the
/// agent has started. Nothing of this is stored; the complete message follows with the same id.
/// </summary>
/// <param name="Offset">Where this piece belongs, so that somebody who missed the start can tell.</param>
/// <param name="IsCancelled">No message will follow.</param>
public sealed record MessageDelta(
    string TenantId, string MapId, string MessageId, Actor Author, int Offset, string Text, bool IsCancelled = false);
