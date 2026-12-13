using MindMapTogether.Domain.Maps;
using MindMapTogether.Domain.Operations;

namespace MindMapTogether.Application.Operations;

/// <summary>The ordered operation log of each map. Every read is limited to one tenant.</summary>
public interface IOperationRepository
{
    /// <summary>
    /// Saves an operation and the state it leads to, both or neither. Returns false without saving
    /// when the stored map is no longer at the version just before this operation.
    /// </summary>
    Task<bool> TryAppendAsync(AppliedOperation operation, MapState newState, CancellationToken cancellationToken);

    Task<AppliedOperation?> FindAsync(
        string tenantId, string mapId, string operationId, CancellationToken cancellationToken);

    /// <summary>Finds an operation by the id its sender gave it. Those ids are unique per actor only.</summary>
    Task<AppliedOperation?> FindByClientOpIdAsync(
        string tenantId, string mapId, Actor actor, string clientOpId, CancellationToken cancellationToken);

    /// <summary>All operations after a version, in order, for clients that missed some.</summary>
    Task<IReadOnlyList<AppliedOperation>> GetSinceAsync(
        string tenantId, string mapId, long version, CancellationToken cancellationToken);
}
