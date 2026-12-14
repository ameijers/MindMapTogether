using System.Threading.Channels;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using MindMapTogether.Agents.Configuration;
using MindMapTogether.Application.Agents;
using MindMapTogether.Application.Live;
using MindMapTogether.Domain.Maps;
using MindMapTogether.Domain.Operations;

namespace MindMapTogether.Agents.Orchestration;

/// <summary>
/// Lets agents work in the background, so that nobody waits for them. A map has one round at a time;
/// what people say in the meantime goes into the next one. The queue is in memory: what is waiting
/// when the app stops is lost, and people can simply ask again.
/// </summary>
public sealed partial class AgentDispatcher : BackgroundService
{
    private const int MaxWaitingTriggers = 1_000;
    private static readonly TimeSpan CheckInterval = TimeSpan.FromMilliseconds(200);

    private readonly Channel<AgentTrigger> _queue = Channel.CreateBounded<AgentTrigger>(
        new BoundedChannelOptions(MaxWaitingTriggers) { SingleReader = true });

    private readonly Lock _lock = new();
    private readonly Dictionary<MapKey, List<AgentTrigger>> _waiting = [];
    private readonly Dictionary<MapKey, Task> _workers = [];
    private readonly SemaphoreSlim _places;

    private readonly RoundRunner _runner;
    private readonly IChatModelFactory _models;
    private readonly IMapActivity _activity;
    private readonly IMapNotifier _notifier;
    private readonly AgentRuntimeOptions _options;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger<AgentDispatcher> _logger;

    internal AgentDispatcher(
        RoundRunner runner,
        IChatModelFactory models,
        IMapActivity activity,
        IMapNotifier notifier,
        AgentRuntimeOptions options,
        TimeProvider timeProvider,
        ILogger<AgentDispatcher> logger)
    {
        _runner = runner;
        _models = models;
        _activity = activity;
        _notifier = notifier;
        _options = options;
        _timeProvider = timeProvider;
        _logger = logger;
        _places = new SemaphoreSlim(options.MaxParallelRounds);
    }

    /// <summary>Returns immediately. Does nothing when there are no models.</summary>
    public void Enqueue(AgentTrigger trigger)
    {
        if (_models.IsAvailable && !_queue.Writer.TryWrite(trigger))
        {
            LogQueueFull(trigger.MapId);
        }
    }

    /// <summary>
    /// When a person has changed the phase, the agent that leads it starts. When a person has decided
    /// about a suggestion, the Facilitator may say what is next.
    /// </summary>
    public void OperationApplied(AppliedOperation applied)
    {
        var operation = applied.Operation;
        if (operation.Payload is UndoPayload || operation.Actor.Kind != ActorKind.Human)
        {
            return;
        }

        AgentTriggerKind? kind = applied.Changes.Phase is not null ? AgentTriggerKind.PhaseChanged
            : IsReview(applied) ? AgentTriggerKind.SuggestionReviewed
            : null;
        if (kind is { } found)
        {
            Enqueue(new AgentTrigger(operation.TenantId, operation.MapId, operation.Actor.Id, found));
        }
    }

    /// <summary>Not when somebody says "not now" to another phase: the advice would come back at once.</summary>
    private static bool IsReview(AppliedOperation applied) =>
        applied.Operation.Payload is AcceptSuggestionPayload or RejectSuggestionPayload or AcceptRunPayload or RejectRunPayload
        && (applied.Changes.Nodes.Count > 0 || applied.Changes.Edges.Count > 0
            || applied.Changes.ProposedChanges.Any(change => change.After.Payload is not SetPhasePayload));

    /// <summary>Whether people expect an answer. If not, the agents look without saying so.</summary>
    private static bool IsExpected(AgentTrigger trigger) =>
        trigger.Kind is not (AgentTriggerKind.PersonJoined or AgentTriggerKind.SuggestionReviewed);

    public override void Dispose()
    {
        _places.Dispose();
        base.Dispose();
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!_models.IsAvailable)
        {
            LogNoModels();
        }

        try
        {
            await foreach (var trigger in _queue.Reader.ReadAllAsync(stoppingToken))
            {
                Hand(trigger, stoppingToken);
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

    /// <summary>Gives a trigger to the worker of its map, which starts when there is none.</summary>
    private void Hand(AgentTrigger trigger, CancellationToken stoppingToken)
    {
        var key = new MapKey(trigger.TenantId, trigger.MapId);
        lock (_lock)
        {
            if (_waiting.TryGetValue(key, out var waiting))
            {
                waiting.Add(trigger);
                return;
            }

            _waiting.Add(key, [trigger]);
            _workers.Add(key, Task.Run(() => WorkAsync(key, stoppingToken), CancellationToken.None));
        }
    }

    /// <summary>Works for one map until nothing is waiting any more.</summary>
    private async Task WorkAsync(MapKey key, CancellationToken stoppingToken)
    {
        var handled = new HashSet<string>(StringComparer.Ordinal);
        try
        {
            do
            {
                await WaitForSilenceAsync(key, stoppingToken);
                await _places.WaitAsync(stoppingToken);
                try
                {
                    await RunRoundAsync(key, handled, stoppingToken);
                }
                finally
                {
                    _places.Release();
                }
            }
            while (!TryFinish(key));
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // The app is stopping, and nothing new is handed out any more.
        }
    }

    private bool TryFinish(MapKey key)
    {
        lock (_lock)
        {
            if (_waiting[key].Count > 0)
            {
                return false;
            }

            _waiting.Remove(key);
            _workers.Remove(key);
            return true;
        }
    }

    private async Task RunRoundAsync(MapKey key, HashSet<string> handled, CancellationToken stoppingToken)
    {
        List<AgentTrigger> triggers;
        lock (_lock)
        {
            triggers = [.. _waiting[key].Where(trigger =>
                trigger.MessageId is null || !handled.Contains(trigger.MessageId))];
            _waiting[key].Clear();
        }

        if (triggers.Count == 0)
        {
            await _notifier.TeamStatusChangedAsync(new TeamStatus(key.TenantId, key.MapId, TeamActivity.Idle));
            return;
        }

        try
        {
            await _runner.RunAsync(triggers, handled, stoppingToken);
        }
        catch (Exception exception) when (!stoppingToken.IsCancellationRequested)
        {
            // One map must not stop the agents on all others.
            LogRoundFailed(exception, key.MapId);
        }
    }

    /// <summary>Humans first: waits until nobody has said something for a moment and nobody is typing.</summary>
    private async Task WaitForSilenceAsync(MapKey key, CancellationToken stoppingToken)
    {
        var (count, pause, isNewMap, isExpected) = Look(key);
        var isAnnounced = false;
        await AnnounceAsync();
        if (isNewMap)
        {
            return;
        }

        var start = _timeProvider.GetTimestamp();
        var lastMessage = start;
        while (_timeProvider.GetElapsedTime(start) < _options.MaxWaitForTyping
            && (_timeProvider.GetElapsedTime(lastMessage) < pause
                || _activity.IsAnyoneTyping(key.TenantId, key.MapId)))
        {
            await Task.Delay(CheckInterval, _timeProvider, stoppingToken);
            var latest = Look(key);
            if (latest.Count > count)
            {
                (count, pause, _, isExpected) = latest;
                lastMessage = _timeProvider.GetTimestamp();
                await AnnounceAsync();
            }
        }

        async Task AnnounceAsync()
        {
            if (isExpected && !isAnnounced)
            {
                isAnnounced = true;
                await _notifier.TeamStatusChangedAsync(new TeamStatus(key.TenantId, key.MapId, TeamActivity.Waiting));
            }
        }
    }

    private (int Count, TimeSpan Pause, bool IsNewMap, bool IsExpected) Look(MapKey key)
    {
        lock (_lock)
        {
            var waiting = _waiting[key];
            return (
                waiting.Count,
                waiting.Any(trigger => trigger.Kind == AgentTriggerKind.PhaseChanged)
                    ? _options.PhasePause
                    : waiting.Any(IsExpected) || waiting.Count == 0 ? _options.Pause : _options.ReviewPause,
                waiting.Any(trigger => trigger.Kind == AgentTriggerKind.NewMap),
                waiting.Any(IsExpected));
        }
    }

    [LoggerMessage(LogLevel.Information, "Foundry:Endpoint is not configured, so there are no agents.")]
    private partial void LogNoModels();

    [LoggerMessage(LogLevel.Warning, "Too much is waiting for the agents. A message on map {MapId} is skipped.")]
    private partial void LogQueueFull(string mapId);

    [LoggerMessage(LogLevel.Error, "A round of the agents on map {MapId} failed.")]
    private partial void LogRoundFailed(Exception exception, string mapId);
}

internal sealed record MapKey(string TenantId, string MapId);
