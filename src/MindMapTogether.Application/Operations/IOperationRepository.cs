using MindMapTogether.Domain.Maps;
using MindMapTogether.Domain.Operations;

namespace MindMapTogether.Application.Operations;

public enum AppendResult
{
    Saved,

    /// <summary>Somebody else saved an operation first.</summary>
    Conflict,

    /// <summary>The operation changes more than the database can save in one go.</summary>
    TooLarge,
}

/// <summary>The ordered operation log of each map. Every call is limited to one tenant.</summary>
public interface IOperationRepository
{
    /// <summary>
    /// Saves an operation and the state it leads to, both or neither. Saves nothing when the stored
    /// map is no longer at the version just before this operation.
    /// </summary>
    Task<AppendResult> TryAppendAsync(
        string tenantId, AppliedOperation operation, MapState newState, CancellationToken cancellationToken);

    Task<AppliedOperation?> FindAsync(
        string tenantId, string mapId, string operationId, CancellationToken cancellationToken);

    /// <summary>Finds an operation by the id its sender gave it. Those ids are unique per actor only.</summary>
    Task<AppliedOperation?> FindByClientOpIdAsync(
        string tenantId, string mapId, Actor actor, string clientOpId, CancellationToken cancellationToken);

    /// <summary>The first operations after a version, in order, for clients that missed some.</summary>
    Task<IReadOnlyList<AppliedOperation>> GetSinceAsync(
        string tenantId, string mapId, long version, int maxCount, CancellationToken cancellationToken);
}
