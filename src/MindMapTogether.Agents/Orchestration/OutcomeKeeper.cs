using System.Threading.Channels;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using MindMapTogether.Agents.Configuration;
using MindMapTogether.Application.Agents;
using MindMapTogether.Domain.Maps;
using MindMapTogether.Domain.Operations;

namespace MindMapTogether.Agents.Orchestration;

/// <summary>
/// Keeps the outcome up to date while people work on the map: waits until they pause, and not more
/// often than needed. Works next to the chat, so nobody waits for it. What is waiting when the app
/// stops is lost; the next change on that map covers it.
/// </summary>
public sealed partial class OutcomeKeeper : BackgroundService
{
    private static readonly TimeSpan CheckInterval = TimeSpan.FromMilliseconds(200);

    private readonly Channel<(MapKey Key, string UserId)> _changes =
        Channel.CreateUnbounded<(MapKey, string)>(new UnboundedChannelOptions { SingleReader = true });

    private readonly Lock _lock = new();
    private readonly Dictionary<MapKey, Waiting> _waiting = [];
    private readonly Dictionary<MapKey, long> _updatedAt = [];
    private readonly Dictionary<MapKey, Task> _workers = [];
    private readonly SemaphoreSlim _places;

    private readonly OutcomeWriter _writer;
    private readonly IChatModelFactory _models;
    private readonly OutcomeKeeperOptions _options;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger<OutcomeKeeper> _logger;

    internal OutcomeKeeper(
        OutcomeWriter writer,
        IChatModelFactory models,
        OutcomeKeeperOptions options,
        TimeProvider timeProvider,
        ILogger<OutcomeKeeper> logger)
    {
        _writer = writer;
        _models = models;
        _options = options;
        _timeProvider = timeProvider;
        _logger = logger;
        _places = new SemaphoreSlim(options.MaxParallelUpdates);
    }

    /// <summary>Returns immediately. Most operations do not matter for the outcome.</summary>
    public void OperationApplied(AppliedOperation applied)
    {
        var operation = applied.Operation;
        if (_models.IsAvailable && operation.Actor.Kind == ActorKind.Human && IsSignificant(applied.Changes))
        {
            MapChanged(new MapKey(operation.TenantId, operation.MapId), operation.Actor.Id);
        }
    }

    /// <summary>For a run that was allowed to put things on the map without review: once, when it is ready.</summary>
    internal void MapChanged(MapKey key, string userId) => _changes.Writer.TryWrite((key, userId));

    public override void Dispose()
    {
        _places.Dispose();
        base.Dispose();
    }

    /// <summary>
    /// Whether what people agreed on has changed. Where a node is on the canvas or in the tree says
    /// nothing about the result, and a ghost is not agreed on yet.
    /// </summary>
    internal static bool IsSignificant(ChangeSet changes) =>
        changes.Nodes.Any(change => (IsAgreed(change.Before) || IsAgreed(change.After))
            && Essence(change.Before) != Essence(change.After));

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            await foreach (var (key, userId) in _changes.Reader.ReadAllAsync(stoppingToken))
            {
                Add(key, userId, stoppingToken);
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // The app is stopping.
        }

        Task[] workers;
        lock (_lock)
        {
            workers = [.. _workers.Values];
        }

        await Task.WhenAll(workers);
    }

    private static bool IsAgreed(Node? node) =>
        node is { Status: SuggestionStatus.Accepted, IsDeleted: false };

    private static (string?, string?, NodeType?, Priority?, bool) Essence(Node? node) =>
        (node?.Label, node?.Body, node?.Type, node?.Priority, IsAgreed(node));

    private void Add(MapKey key, string userId, CancellationToken stoppingToken)
    {
        var now = _timeProvider.GetTimestamp();
        lock (_lock)
        {
            if (_waiting.TryGetValue(key, out var waiting))
            {
                _waiting[key] = new Waiting(waiting.First ?? now, now, userId);
                return;
            }

            _waiting.Add(key, new Waiting(now, now, userId));
            foreach (var (old, updatedAt) in _updatedAt)
            {
                if (_timeProvider.GetElapsedTime(updatedAt) > _options.MinInterval)
                {
                    _updatedAt.Remove(old);
                }
            }

            _workers.Add(key, Task.Run(() => WorkAsync(key, stoppingToken), CancellationToken.None));
        }
    }

    private async Task WorkAsync(MapKey key, CancellationToken stoppingToken)
    {
        try
        {
            do
            {
                await UpdateWhenReadyAsync(key, stoppingToken);
            }
            while (!TryFinish(key));
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // The app is stopping, and nothing new is handed out any more.
        }
    }

    private async Task UpdateWhenReadyAsync(MapKey key, CancellationToken stoppingToken)
    {
        try
        {
            var pause = await _writer.IsInLeadPhaseAsync(key.TenantId, key.MapId, stoppingToken)
                ? _options.PauseInLeadPhase
                : _options.Pause;
            while (!IsReady(key, pause))
            {
                await Task.Delay(CheckInterval, _timeProvider, stoppingToken);
            }

            await _places.WaitAsync(stoppingToken);
            try
            {
                if (await _writer.WriteAsync(key.TenantId, key.MapId, Take(key), stoppingToken))
                {
                    lock (_lock)
                    {
                        _updatedAt[key] = _timeProvider.GetTimestamp();
                    }
                }
            }
            finally
            {
                _places.Release();
            }
        }
        catch (Exception exception) when (!stoppingToken.IsCancellationRequested)
        {
            // One map must not stop the others.
            LogFailed(exception, key.MapId);
            Take(key);
        }
    }

    private bool IsReady(MapKey key, TimeSpan pause)
    {
        lock (_lock)
        {
            var waiting = _waiting[key];
            var isQuiet = _timeProvider.GetElapsedTime(waiting.Last) >= pause
                || _timeProvider.GetElapsedTime(waiting.First ?? waiting.Last) >= _options.MaxWait;
            return isQuiet && (!_updatedAt.TryGetValue(key, out var updatedAt)
                || _timeProvider.GetElapsedTime(updatedAt) >= _options.MinInterval);
        }
    }

    /// <summary>From here on, changes are for the next update. Returns who made the last change.</summary>
    private string Take(MapKey key)
    {
        lock (_lock)
        {
            var waiting = _waiting[key];
            _waiting[key] = waiting with { First = null };
            return waiting.UserId;
        }
    }

    private bool TryFinish(MapKey key)
    {
        lock (_lock)
        {
            if (_waiting[key].First is not null)
            {
                return false;
            }

            _waiting.Remove(key);
            _workers.Remove(key);
            return true;
        }
    }

    [LoggerMessage(LogLevel.Error, "The outcome of map {MapId} could not be kept up to date.")]
    private partial void LogFailed(Exception exception, string mapId);

    /// <param name="First">When the first change came that is not in the outcome yet; null when there is none.</param>
    /// <param name="Last">When the last change came.</param>
    private sealed record Waiting(long? First, long Last, string UserId);
}
