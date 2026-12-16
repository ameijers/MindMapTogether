using System.Text.Json;
using MindMapTogether.Application.Chat;
using MindMapTogether.Application.Maps;
using MindMapTogether.Application.Operations;
using MindMapTogether.Application.Usage;
using MindMapTogether.Domain.Chat;
using MindMapTogether.Domain.Maps;
using MindMapTogether.Domain.Operations;
using MindMapTogether.Domain.Runs;
using MindMapTogether.Domain.Usage;

namespace MindMapTogether.Application.Tests.InMemory;

/// <summary>
/// Keeps everything as JSON, like the real database will. So every read gives new objects, and a
/// type that does not survive serialisation fails the tests.
/// </summary>
internal sealed class InMemoryMapStore
    : IMapRepository, IOperationRepository, IChatRepository, IRunRepository, IUsageRepository
{
    private static readonly JsonSerializerOptions JsonOptions = MapJson.CreateOptions();

    private readonly Lock _lock = new();
    private readonly Dictionary<(string TenantId, string MapId), StoredMap> _maps = [];
    private readonly Dictionary<(string TenantId, string MapId, string RunId), string> _runs = [];
    private readonly List<UsageRecord> _usage = [];

    /// <summary>Runs just before an operation is saved, to let a test get in between.</summary>
    public Func<Task>? BeforeAppend { get; set; }

    public int AppendAttempts { get; private set; }

    /// <summary>Makes the store behave as if every operation is too large to save.</summary>
    public bool IsFull { get; set; }

    /// <summary>All maps of all tenants, deleted ones too.</summary>
    public int MapCount
    {
        get
        {
            lock (_lock)
            {
                return _maps.Count;
            }
        }
    }

    public void Add(Map map, MapState state) =>
        _maps.Add((map.TenantId, map.Id), new StoredMap { Map = Serialize(map), State = Serialize(state) });

    public IReadOnlyList<AgentRun> Runs
    {
        get
        {
            lock (_lock)
            {
                return [.. _runs.Values.Select(Deserialize<AgentRun>).OrderBy(run => run.Id, StringComparer.Ordinal)];
            }
        }
    }

    public IReadOnlyList<UsageRecord> Usage
    {
        get
        {
            lock (_lock)
            {
                return [.. _usage];
            }
        }
    }

    public void Save(AgentRun run)
    {
        lock (_lock)
        {
            _runs[(run.TenantId, run.MapId, run.Id)] = Serialize(run);
        }
    }

    public async Task<Map?> GetAsync(string tenantId, string mapId, CancellationToken cancellationToken)
    {
        await Task.Yield();
        return Read(tenantId, mapId, stored => Deserialize<Map>(stored.Map));
    }

    public async Task<MapState?> GetStateAsync(string tenantId, string mapId, CancellationToken cancellationToken)
    {
        await Task.Yield();
        return Read(tenantId, mapId, stored => Deserialize<MapState>(stored.State));
    }

    public async Task<IReadOnlyList<Map>> ListForMemberAsync(
        string tenantId, string userId, CancellationToken cancellationToken)
    {
        await Task.Yield();
        lock (_lock)
        {
            return [.. _maps
                .Where(entry => entry.Key.TenantId == tenantId && !entry.Value.IsDeleted)
                .Select(entry => Deserialize<Map>(entry.Value.Map))
                .Where(map => map.RoleOf(userId) is not null)
                .OrderByDescending(map => map.UpdatedAt)];
        }
    }

    public async Task CreateAsync(string tenantId, Map map, MapState state, CancellationToken cancellationToken)
    {
        await Task.Yield();
        map.TenantId.ShouldBe(tenantId);
        lock (_lock)
        {
            Add(map, state);
        }
    }

    public async Task<Map?> UpdateAsync(
        string tenantId, string mapId, MapUpdate update, DateTimeOffset updatedAt, CancellationToken cancellationToken)
    {
        await Task.Yield();
        return Read(tenantId, mapId, stored =>
        {
            var map = Deserialize<Map>(stored.Map);
            map = map with
            {
                Title = update.Title ?? map.Title,
                Goal = update.Goal ?? map.Goal,
                OutcomeType = update.OutcomeType ?? map.OutcomeType,
                Settings = update.Settings ?? map.Settings,
                UpdatedAt = updatedAt,
            };
            map = map with
            {
                Settings = map.Settings with
                {
                    WebResearchEnabled = update.WebResearchEnabled ?? map.Settings.WebResearchEnabled,
                    RunBudget = update.RunBudget ?? map.Settings.RunBudget,
                    MapBudget = update.MapBudget ?? map.Settings.MapBudget,
                    Layout = update.Layout ?? map.Settings.Layout,
                    SuggestRelations = update.SuggestRelations ?? map.Settings.SuggestRelations,
                    Reach = update.Reach ?? map.Settings.Reach,
                    Brief = update.Brief ?? map.Settings.Brief,
                    AgentModels = update.AgentModels ?? map.Settings.AgentModels,
                },
            };
            stored.Map = Serialize(map);
            return map;
        });
    }

    public async Task<bool> DeleteAsync(
        string tenantId, string mapId, DateTimeOffset deletedAt, CancellationToken cancellationToken)
    {
        await Task.Yield();
        return Read(tenantId, mapId, stored =>
        {
            stored.DeletedAt = deletedAt;
            return stored;
        }) is not null;
    }

    public async Task<IReadOnlyList<DeletedMap>> ListDeletedAsync(
        string tenantId, string ownerId, DateTimeOffset since, CancellationToken cancellationToken)
    {
        await Task.Yield();
        lock (_lock)
        {
            return [.. _maps
                .Where(entry => entry.Key.TenantId == tenantId && entry.Value.DeletedAt >= since)
                .Select(entry => new DeletedMap(Deserialize<Map>(entry.Value.Map), entry.Value.DeletedAt!.Value))
                .Where(deleted => deleted.Map.OwnerId == ownerId)
                .OrderByDescending(deleted => deleted.DeletedAt)];
        }
    }

    public async Task<Map?> RestoreAsync(string tenantId, string mapId, CancellationToken cancellationToken)
    {
        await Task.Yield();
        lock (_lock)
        {
            if (!_maps.TryGetValue((tenantId, mapId), out var stored) || !stored.IsDeleted)
            {
                return null;
            }

            stored.DeletedAt = null;
            return Deserialize<Map>(stored.Map);
        }
    }

    public async Task<ChatMessage> AddAsync(string tenantId, ChatMessage message, CancellationToken cancellationToken)
    {
        await Task.Yield();
        message.TenantId.ShouldBe(tenantId);
        return Read(tenantId, message.MapId, stored =>
        {
            var earlier = stored.Messages.Select(Deserialize<ChatMessage>).FirstOrDefault(other =>
                message.ClientMessageId is not null
                && other.ClientMessageId == message.ClientMessageId
                && other.Author.IsSameAs(message.Author));
            if (earlier is null)
            {
                stored.Messages.Add(Serialize(message));
            }

            return earlier ?? message;
        }).ShouldNotBeNull();
    }

    public async Task<IReadOnlyList<ChatMessage>> GetLatestAsync(
        string tenantId, string mapId, string? before, int maxCount, CancellationToken cancellationToken)
    {
        await Task.Yield();
        return Read(tenantId, mapId, stored => stored.Messages
            .Select(Deserialize<ChatMessage>)
            .Where(message => before is null || string.CompareOrdinal(message.Id, before) < 0)
            .OrderBy(message => message.Id, StringComparer.Ordinal)
            .TakeLast(maxCount)
            .ToList()) ?? [];
    }

    public async Task<AppendResult> TryAppendAsync(
        string tenantId, AppliedOperation operation, MapState newState, CancellationToken cancellationToken)
    {
        if (BeforeAppend is not null)
        {
            await BeforeAppend();
        }

        operation.Operation.TenantId.ShouldBe(tenantId);
        lock (_lock)
        {
            AppendAttempts++;
            if (IsFull)
            {
                return AppendResult.TooLarge;
            }

            var stored = _maps[(operation.Operation.TenantId, operation.Operation.MapId)];
            if (stored.Operations.Count != operation.Operation.Seq - 1)
            {
                return AppendResult.Conflict;
            }

            stored.Operations.Add(Serialize(operation));
            stored.State = Serialize(newState);
            stored.Map = Serialize(Deserialize<Map>(stored.Map) with
            {
                Version = newState.Version,
                Phase = newState.Phase,
                UpdatedAt = operation.Operation.Timestamp,
            });
            return AppendResult.Saved;
        }
    }

    public async Task<AppliedOperation?> FindAsync(
        string tenantId, string mapId, string operationId, CancellationToken cancellationToken) =>
        (await GetSinceAsync(tenantId, mapId, 0, int.MaxValue, cancellationToken))
            .SingleOrDefault(entry => entry.Operation.Id == operationId);

    public async Task<AppliedOperation?> FindByClientOpIdAsync(
        string tenantId, string mapId, Actor actor, string clientOpId, CancellationToken cancellationToken) =>
        (await GetSinceAsync(tenantId, mapId, 0, int.MaxValue, cancellationToken)).SingleOrDefault(entry =>
            entry.Operation.ClientOpId == clientOpId && entry.Operation.Actor.IsSameAs(actor));

    public async Task<IReadOnlyList<AppliedOperation>> GetSinceAsync(
        string tenantId, string mapId, long version, int maxCount, CancellationToken cancellationToken)
    {
        await Task.Yield();
        return Read(tenantId, mapId, stored =>
            stored.Operations
                .Skip((int)version)
                .Take(maxCount)
                .Select(Deserialize<AppliedOperation>)
                .ToList()) ?? [];
    }

    async Task<AgentRun?> IRunRepository.GetAsync(
        string tenantId, string mapId, string runId, CancellationToken cancellationToken)
    {
        await Task.Yield();
        lock (_lock)
        {
            return _runs.TryGetValue((tenantId, mapId, runId), out var json) ? Deserialize<AgentRun>(json) : null;
        }
    }

    public async Task<IReadOnlyList<AgentRun>> ListLatestAsync(
        string tenantId, string mapId, RunMode mode, int maxCount, CancellationToken cancellationToken)
    {
        await Task.Yield();
        return [.. Runs.Reverse()
            .Where(run => run.TenantId == tenantId && run.MapId == mapId && run.Mode == mode).Take(maxCount)];
    }

    public async Task SaveAsync(string tenantId, AgentRun run, CancellationToken cancellationToken)
    {
        await Task.Yield();
        run.TenantId.ShouldBe(tenantId);
        Save(run);
    }

    public async Task AddAsync(string tenantId, UsageRecord record, CancellationToken cancellationToken)
    {
        await Task.Yield();
        record.TenantId.ShouldBe(tenantId);
        lock (_lock)
        {
            _usage.Add(record);
        }
    }

    public async Task<IReadOnlyList<UsageSum>> SumForMapAsync(
        string tenantId, string mapId, CancellationToken cancellationToken)
    {
        await Task.Yield();
        return Sum(record => record.TenantId == tenantId && record.MapId == mapId);
    }

    public async Task<IReadOnlyList<UsageSum>> SumForUserAsync(
        string tenantId, string userId, DateTimeOffset from, DateTimeOffset until, CancellationToken cancellationToken)
    {
        await Task.Yield();
        return Sum(record => record.TenantId == tenantId && record.UserId == userId
            && record.Timestamp >= from && record.Timestamp < until);
    }

    private IReadOnlyList<UsageSum> Sum(Func<UsageRecord, bool> isWanted) =>
        [.. Usage.Where(isWanted).GroupBy(record => (record.Agent, record.Deployment)).Select(group =>
        {
            var unpriced = group.Where(record => record.EstimatedCost is null).Select(UsageAmounts.Of).ToList();
            return new UsageSum(
                group.Key.Agent, group.Key.Deployment, group.Sum(record => record.EstimatedCost ?? 0),
                new UsageAmounts(
                    unpriced.Sum(item => item.InputTokens), unpriced.Sum(item => item.CachedInputTokens),
                    unpriced.Sum(item => item.CacheWriteTokens), unpriced.Sum(item => item.OutputTokens),
                    unpriced.Sum(item => item.Pages), unpriced.Sum(item => item.Searches),
                    unpriced.Sum(item => item.DocumentSearches)));
        })];

    private T? Read<T>(string tenantId, string mapId, Func<StoredMap, T> read)
        where T : class
    {
        lock (_lock)
        {
            return _maps.TryGetValue((tenantId, mapId), out var stored) && !stored.IsDeleted
                ? read(stored)
                : null;
        }
    }

    private static string Serialize<T>(T value) => JsonSerializer.Serialize(value, JsonOptions);

    private static T Deserialize<T>(string json) => JsonSerializer.Deserialize<T>(json, JsonOptions)!;

    private sealed class StoredMap
    {
        public required string Map { get; set; }

        public required string State { get; set; }

        public List<string> Operations { get; } = [];

        public List<string> Messages { get; } = [];

        public DateTimeOffset? DeletedAt { get; set; }

        public bool IsDeleted => DeletedAt is not null;
    }
}
