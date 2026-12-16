using MindMapTogether.Application.Documents;
using MindMapTogether.Application.Operations;
using MindMapTogether.Application.Security;
using MindMapTogether.Domain.Maps;
using MindMapTogether.Domain.Operations;

namespace MindMapTogether.Application.Maps;

public sealed record NewMap(string Title, string? Goal = null, OutcomeType OutcomeType = OutcomeType.Free);

/// <param name="HasMore">There are more operations after the last one; ask again from there.</param>
public sealed record OperationPage(IReadOnlyList<AppliedOperation> Operations, bool HasMore);

/// <summary>
/// Creates, lists and manages maps. What is on a map only changes through the <see cref="OperationEngine"/>.
/// </summary>
public sealed class MapService(
    IMapRepository maps, IOperationRepository operations, IMapAuthorization authorization, DocumentBacklog documents,
    TimeProvider timeProvider)
{
    public const int MaxBudget = 1_000;
    public const int MaxAgents = 20;
    public const int OperationPageSize = 200;

    /// <summary>How long an owner can bring back a map that they deleted.</summary>
    public static readonly TimeSpan RestorePeriod = TimeSpan.FromDays(30);

    private static readonly string WrongBudget = $"A budget must be between 0 and {MaxBudget}.";
    private const string WrongLayout = "This layout does not exist.";

    /// <summary>Used until the owner changes them. The agents are those of README section 5.1.</summary>
    public static MapSettings DefaultSettings { get; } = new(
        RunBudget: 1m,
        MapBudget: 10m,
        WebResearchEnabled: false,
        AcceptancePolicy.ReviewAtCheckpoint,
        ["facilitator", "explorer", "researcher", "critic", "structurer", "builder"]);

    public async Task<ServiceResult<Map>> CreateAsync(
        ICurrentUser user, NewMap request, CancellationToken cancellationToken)
    {
        var title = request.Title?.Trim() ?? string.Empty;
        if (Validate(new MapUpdate(title, request.Goal, request.OutcomeType)) is { } error)
        {
            return ServiceResult.Invalid<Map>(error);
        }

        var now = timeProvider.GetUtcNow();
        var map = new Map(
            Guid.CreateVersion7(now).ToString(), user.TenantId, title, request.Goal?.Trim() ?? string.Empty,
            request.OutcomeType, Phase.Seed, user.UserId,
            [new MapMember(user.UserId, user.DisplayName, MapRole.Owner)], DefaultSettings,
            Version: 0, now, now);
        var state = MapState.Create(
            user.TenantId, map.Id, Guid.CreateVersion7(now).ToString(), map.Title, user.Actor, now);

        await maps.CreateAsync(user.TenantId, map, state, cancellationToken);
        return ServiceResult.Ok(map);
    }

    public Task<IReadOnlyList<Map>> ListAsync(ICurrentUser user, CancellationToken cancellationToken) =>
        maps.ListForMemberAsync(user.TenantId, user.UserId, cancellationToken);

    public async Task<ServiceResult<Map>> GetAsync(
        ICurrentUser user, string mapId, CancellationToken cancellationToken)
    {
        if (await RefuseAsync<Map>(user, mapId, MapAccess.Read, cancellationToken) is { } refusal)
        {
            return refusal;
        }

        return OkOrNotFound(await maps.GetAsync(user.TenantId, mapId, cancellationToken));
    }

    /// <summary>The map, for somebody who may change what is on it.</summary>
    public async Task<ServiceResult<Map>> GetToEditAsync(
        ICurrentUser user, string mapId, CancellationToken cancellationToken)
    {
        if (await RefuseAsync<Map>(user, mapId, MapAccess.Edit, cancellationToken) is { } refusal)
        {
            return refusal;
        }

        return OkOrNotFound(await maps.GetAsync(user.TenantId, mapId, cancellationToken));
    }

    public async Task<ServiceResult<Map>> UpdateAsync(
        ICurrentUser user, string mapId, MapUpdate update, CancellationToken cancellationToken)
    {
        // Everybody who edits the map uses its layout; the other settings are the owner's.
        var access = update.IsForEditors ? MapAccess.Edit : MapAccess.Manage;
        if (await RefuseAsync<Map>(user, mapId, access, cancellationToken) is { } refusal)
        {
            return refusal;
        }

        if (update == new MapUpdate())
        {
            return ServiceResult.Invalid<Map>("There is nothing to update.");
        }

        if (Validate(update) is { } error)
        {
            return ServiceResult.Invalid<Map>(error);
        }

        var trimmed = update with
        {
            Title = update.Title?.Trim(),
            Goal = update.Goal?.Trim(),
            Brief = update.Brief?.Trim(),
        };
        return OkOrNotFound(await maps.UpdateAsync(
            user.TenantId, mapId, trimmed, timeProvider.GetUtcNow(), cancellationToken));
    }

    /// <summary>Returns the map that was deleted. Its documents are removed in the background.</summary>
    public async Task<ServiceResult<Map>> DeleteAsync(
        ICurrentUser user, string mapId, CancellationToken cancellationToken)
    {
        if (await RefuseAsync<Map>(user, mapId, MapAccess.Manage, cancellationToken) is { } refusal)
        {
            return refusal;
        }

        var map = await maps.GetAsync(user.TenantId, mapId, cancellationToken);
        if (map is null
            || !await maps.DeleteAsync(user.TenantId, mapId, timeProvider.GetUtcNow(), cancellationToken))
        {
            return ServiceResult.NotFound<Map>();
        }

        documents.CleanUpMap(user.TenantId, mapId);
        return ServiceResult.Ok(map);
    }

    /// <summary>The maps that this person deleted as their owner and can still bring back.</summary>
    public Task<IReadOnlyList<DeletedMap>> ListDeletedAsync(ICurrentUser user, CancellationToken cancellationToken) =>
        maps.ListDeletedAsync(
            user.TenantId, user.UserId, timeProvider.GetUtcNow() - RestorePeriod, cancellationToken);

    /// <summary>
    /// Brings back a deleted map with its nodes, chat and history. Its documents were removed with it.
    /// Only the owner can, and only within <see cref="RestorePeriod"/>.
    /// </summary>
    public async Task<ServiceResult<Map>> RestoreAsync(
        ICurrentUser user, string mapId, CancellationToken cancellationToken)
    {
        // A deleted map does not exist for anybody else, so another person gets "not found" too.
        var deleted = await ListDeletedAsync(user, cancellationToken);
        if (!deleted.Any(entry => entry.Map.Id == mapId))
        {
            return ServiceResult.NotFound<Map>();
        }

        return OkOrNotFound(await maps.RestoreAsync(user.TenantId, mapId, cancellationToken));
    }

    public async Task<ServiceResult<MapState>> GetStateAsync(
        ICurrentUser user, string mapId, CancellationToken cancellationToken)
    {
        if (await RefuseAsync<MapState>(user, mapId, MapAccess.Read, cancellationToken) is { } refusal)
        {
            return refusal;
        }

        return OkOrNotFound(await maps.GetStateAsync(user.TenantId, mapId, cancellationToken));
    }

    public async Task<ServiceResult<OperationPage>> GetOperationsSinceAsync(
        ICurrentUser user, string mapId, long version, CancellationToken cancellationToken)
    {
        if (await RefuseAsync<OperationPage>(user, mapId, MapAccess.Read, cancellationToken) is { } refusal)
        {
            return refusal;
        }

        if (version < 0)
        {
            return ServiceResult.Invalid<OperationPage>("A version cannot be negative.");
        }

        var found = await operations.GetSinceAsync(
            user.TenantId, mapId, version, OperationPageSize + 1, cancellationToken);
        return ServiceResult.Ok(new OperationPage(
            [.. found.Take(OperationPageSize)], found.Count > OperationPageSize));
    }

    private async Task<ServiceResult<T>?> RefuseAsync<T>(
        ICurrentUser user, string mapId, MapAccess access, CancellationToken cancellationToken)
        where T : class =>
        ServiceResult.Refuse<T>(
            await authorization.CheckAsync(user.TenantId, mapId, user.Actor, access, cancellationToken));

    private static ServiceResult<T> OkOrNotFound<T>(T? value)
        where T : class => value is null ? ServiceResult.NotFound<T>() : ServiceResult.Ok(value);

    private static string? Validate(MapUpdate update)
    {
        if (update.Title is { } title
            && (string.IsNullOrWhiteSpace(title) || title.Trim().Length > PayloadLimits.MaxLabelLength))
        {
            return $"A title must have 1 to {PayloadLimits.MaxLabelLength} characters.";
        }

        if (update.Goal?.Trim().Length > PayloadLimits.MaxTextLength)
        {
            return $"A goal can have at most {PayloadLimits.MaxTextLength} characters.";
        }

        if (update.OutcomeType is { } outcomeType && !Enum.IsDefined(outcomeType))
        {
            return "This outcome type does not exist.";
        }

        if (update.RunBudget is < 0 or > MaxBudget || update.MapBudget is < 0 or > MaxBudget)
        {
            return WrongBudget;
        }

        if (update.Brief?.Trim().Length > MapSettings.MaxBriefLength)
        {
            return $"A brief can have at most {MapSettings.MaxBriefLength} characters.";
        }

        if (update.AgentModels is { } choices
            && (choices.Count > 20 || choices.Any(choice => !Enum.IsDefined(choice.Thinking)
                || string.IsNullOrWhiteSpace(choice.AgentId) || string.IsNullOrWhiteSpace(choice.Deployment)
                || choice.AgentId.Length > 50 || choice.Deployment.Length > 100)
            || choices.DistinctBy(choice => choice.AgentId, StringComparer.OrdinalIgnoreCase).Count() != choices.Count))
        {
            return "These choices of models are not valid.";
        }

        if (update.Reach is { } reach && !Enum.IsDefined(reach))
        {
            return "This choice of how far the agents go does not exist.";
        }

        if (update.Layout is { } layout && !Enum.IsDefined(layout))
        {
            return WrongLayout;
        }

        return update.Settings is { } settings ? Validate(settings) : null;
    }

    private static string? Validate(MapSettings settings)
    {
        if (settings.RunBudget is < 0 or > MaxBudget || settings.MapBudget is < 0 or > MaxBudget)
        {
            return WrongBudget;
        }

        if (!Enum.IsDefined(settings.Layout))
        {
            return WrongLayout;
        }

        if (!Enum.IsDefined(settings.DefaultAcceptancePolicy))
        {
            return "This acceptance policy does not exist.";
        }

        return settings.EnabledAgents.Count > MaxAgents
            || settings.EnabledAgents.Any(id => string.IsNullOrWhiteSpace(id) || id.Length > PayloadLimits.MaxIdLength)
            ? $"Choose at most {MaxAgents} agents, each with a valid id."
            : null;
    }
}
