using MindMapTogether.Domain.Maps;

namespace MindMapTogether.Application.Maps;

/// <summary>Stores maps. A map of another tenant, like a deleted map, behaves as if it does not exist.</summary>
public interface IMapRepository
{
    Task<Map?> GetAsync(string tenantId, string mapId, CancellationToken cancellationToken);

    Task<MapState?> GetStateAsync(string tenantId, string mapId, CancellationToken cancellationToken);

    /// <summary>The maps a person takes part in, most recently changed first.</summary>
    Task<IReadOnlyList<Map>> ListForMemberAsync(string tenantId, string userId, CancellationToken cancellationToken);

    /// <summary>Saves a new map with its first state. The map only shows up when both are saved.</summary>
    Task CreateAsync(string tenantId, Map map, MapState state, CancellationToken cancellationToken);

    /// <summary>Changes the given fields and nothing else. Returns null when the map does not exist.</summary>
    Task<Map?> UpdateAsync(
        string tenantId, string mapId, MapUpdate update, DateTimeOffset updatedAt, CancellationToken cancellationToken);

    /// <summary>Hides the map; its content stays in the database. Returns false when the map does not exist.</summary>
    Task<bool> DeleteAsync(
        string tenantId, string mapId, DateTimeOffset deletedAt, CancellationToken cancellationToken);

    /// <summary>The maps of this owner that were deleted at or after <paramref name="since"/>, latest first.</summary>
    Task<IReadOnlyList<DeletedMap>> ListDeletedAsync(
        string tenantId, string ownerId, DateTimeOffset since, CancellationToken cancellationToken);

    /// <summary>Brings a deleted map back. Returns null when the map does not exist or is not deleted.</summary>
    Task<Map?> RestoreAsync(string tenantId, string mapId, CancellationToken cancellationToken);
}

public sealed record DeletedMap(Map Map, DateTimeOffset DeletedAt);

/// <summary>New values for a map. A null field stays as it is.</summary>
/// <param name="WebResearchEnabled">This one setting, whatever the others are. Wins from <paramref name="Settings"/>.</param>
/// <param name="RunBudget">The same for the budget of a run.</param>
/// <param name="MapBudget">The same for the budget of the map.</param>
/// <param name="Layout">The same for the layout. Editors may change only this one.</param>
/// <param name="SuggestRelations">The same for suggesting the relation of a new link.</param>
/// <param name="Reach">The same for how far the agents go.</param>
/// <param name="Brief">The same for the brief. Editors may change it too.</param>
/// <param name="AgentModels">The same for the models of the agents; an empty list goes back to the configuration.</param>
public sealed record MapUpdate(
    string? Title = null, string? Goal = null, OutcomeType? OutcomeType = null, MapSettings? Settings = null,
    bool? WebResearchEnabled = null, decimal? RunBudget = null, decimal? MapBudget = null, MapLayout? Layout = null,
    bool? SuggestRelations = null, AgentReach? Reach = null, string? Brief = null,
    IReadOnlyList<AgentModelChoice>? AgentModels = null)
{
    /// <summary>True when the update only changes what Editors may change: the layout and the brief.</summary>
    public bool IsForEditors => (Layout is not null || Brief is not null)
        && this == new MapUpdate(Layout: Layout, Brief: Brief);
}
