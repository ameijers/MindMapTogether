using System.Text.Json;
using System.Text.Json.Serialization;
using MindMapTogether.Application.Operations;
using MindMapTogether.Domain.Maps;
using MindMapTogether.Domain.Operations;
using MindMapTogether.Domain.Runs;

namespace MindMapTogether.Application.Tests.InMemory;

/// <summary>
/// Keeps everything as JSON, like the real database will. So every read gives new objects, and a
/// type that does not survive serialisation fails the tests.
/// </summary>
internal sealed class InMemoryMapStore : IMapRepository, IOperationRepository, IRunRepository
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() },
        RespectNullableAnnotations = true,
        RespectRequiredConstructorParameters = true,
    };

    private readonly Lock _lock = new();
    private readonly Dictionary<(string TenantId, string MapId), StoredMap> _maps = [];
    private readonly Dictionary<(string TenantId, string MapId, string RunId), string> _runs = [];

    /// <summary>Runs just before an operation is saved, to let a test get in between.</summary>
    public Func<Task>? BeforeAppend { get; set; }

    public int AppendAttempts { get; private set; }

    public void Add(Map map, MapState state) =>
        _maps.Add((map.TenantId, map.Id), new StoredMap { Map = Serialize(map), State = Serialize(state) });

    public void Save(AgentRun run) => _runs[(run.TenantId, run.MapId, run.Id)] = Serialize(run);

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

    public async Task<bool> TryAppendAsync(
        AppliedOperation operation, MapState newState, CancellationToken cancellationToken)
    {
        if (BeforeAppend is not null)
        {
            await BeforeAppend();
        }

        lock (_lock)
        {
            AppendAttempts++;
            var stored = _maps[(operation.Operation.TenantId, operation.Operation.MapId)];
            if (stored.Operations.Count != operation.Operation.Seq - 1)
            {
                return false;
            }

            stored.Operations.Add(Serialize(operation));
            stored.State = Serialize(newState);
            return true;
        }
    }

    public async Task<AppliedOperation?> FindAsync(
        string tenantId, string mapId, string operationId, CancellationToken cancellationToken) =>
        (await GetSinceAsync(tenantId, mapId, 0, cancellationToken))
            .SingleOrDefault(entry => entry.Operation.Id == operationId);

    public async Task<AppliedOperation?> FindByClientOpIdAsync(
        string tenantId, string mapId, Actor actor, string clientOpId, CancellationToken cancellationToken) =>
        (await GetSinceAsync(tenantId, mapId, 0, cancellationToken)).SingleOrDefault(entry =>
            entry.Operation.ClientOpId == clientOpId && entry.Operation.Actor.IsSameAs(actor));

    public async Task<IReadOnlyList<AppliedOperation>> GetSinceAsync(
        string tenantId, string mapId, long version, CancellationToken cancellationToken)
    {
        await Task.Yield();
        return Read(tenantId, mapId, stored =>
            stored.Operations.Skip((int)version).Select(Deserialize<AppliedOperation>).ToList()) ?? [];
    }

    async Task<AgentRun?> IRunRepository.GetAsync(
        string tenantId, string mapId, string runId, CancellationToken cancellationToken)
    {
        await Task.Yield();
        return _runs.TryGetValue((tenantId, mapId, runId), out var json) ? Deserialize<AgentRun>(json) : null;
    }

    private T? Read<T>(string tenantId, string mapId, Func<StoredMap, T> read)
        where T : class
    {
        lock (_lock)
        {
            return _maps.TryGetValue((tenantId, mapId), out var stored) ? read(stored) : null;
        }
    }

    private static string Serialize<T>(T value) => JsonSerializer.Serialize(value, JsonOptions);

    private static T Deserialize<T>(string json) => JsonSerializer.Deserialize<T>(json, JsonOptions)!;

    private sealed class StoredMap
    {
        public required string Map { get; init; }

        public required string State { get; set; }

        public List<string> Operations { get; } = [];
    }
}
