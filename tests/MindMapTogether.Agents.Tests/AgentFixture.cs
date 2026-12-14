using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using MindMapTogether.Agents.Configuration;
using MindMapTogether.Agents.Orchestration;
using MindMapTogether.Agents.Tools;
using MindMapTogether.Application.Chat;
using MindMapTogether.Application.Live;
using MindMapTogether.Application.Operations;
using MindMapTogether.Application.Security;
using MindMapTogether.Application.Tests.InMemory;
using MindMapTogether.Domain.Chat;
using MindMapTogether.Domain.Maps;
using MindMapTogether.Domain.Operations;

namespace MindMapTogether.Agents.Tests;

/// <summary>
/// The agents of the real configuration around a fake model, with a map of Alice (owner), Bob
/// (editor) and Victor (viewer). The same map id also exists in another tenant.
/// </summary>
internal sealed class AgentFixture : IDisposable
{
    public const string Tenant = "tenant-1";
    public const string OtherTenant = "tenant-2";
    public const string MapId = "map";
    public const string Root = "root";

    public static readonly Actor Alice = new(ActorKind.Human, "alice", "Alice");
    public static readonly Actor Bob = new(ActorKind.Human, "bob", "Bob");
    public static readonly Actor Victor = new(ActorKind.Human, "victor", "Victor");

    public AgentFixture(params string[] enabledAgents)
    {
        var now = Time.GetUtcNow();
        foreach (var tenantId in new[] { Tenant, OtherTenant })
        {
            Store.Add(
                new Map(
                    MapId, tenantId, "Lunch club", "More people at lunch", OutcomeType.Plan, Phase.Seed, Alice.Id,
                    [
                        new MapMember(Alice.Id, Alice.DisplayName, MapRole.Owner),
                        new MapMember(Bob.Id, Bob.DisplayName, MapRole.Editor),
                        new MapMember(Victor.Id, Victor.DisplayName, MapRole.Viewer),
                    ],
                    new MapSettings(
                        1m, 10m, false, AcceptancePolicy.ReviewAtCheckpoint,
                        enabledAgents.Length > 0 ? enabledAgents : ["facilitator", "explorer"]),
                    0, now, now),
                MapState.Create(tenantId, MapId, Root, "Lunch club", Alice, now));
        }

        Engine = new OperationEngine(new MapAuthorization(Store), Store, Store, Store, Time);
        Chat = new ChatService(new MapAuthorization(Store), Store, Time);
    }

    public static IConfigurationRoot Configuration { get; } = new ConfigurationBuilder()
        .SetBasePath(AppContext.BaseDirectory)
        .AddJsonFile("appsettings.json")
        .Build();

    public static AgentRegistry Registry { get; } = AgentRegistry.Load(Configuration);

    public static AgentDefinition Facilitator { get; } = Registry.All.Single(agent => agent.Id == "facilitator");

    public static AgentDefinition Explorer { get; } = Registry.All.Single(agent => agent.Id == "explorer");

    public InMemoryMapStore Store { get; } = new();

    public FakeChatModel Model { get; init; } = new();

    public RecordingNotifier Notifier { get; } = new();

    public FakeActivity Activity { get; } = new();

    public TimeProvider Time { get; } = new SteppingTimeProvider();

    public AgentRuntimeOptions Options { get; } = new()
    {
        SpeakerChoiceDeployment = "fast-model",
        Pause = TimeSpan.FromMilliseconds(1),
        MaxWaitForTyping = TimeSpan.FromSeconds(30),
        StreamInterval = TimeSpan.Zero,
    };

    public OperationEngine Engine { get; }

    public ChatService Chat { get; }

    public ToolServices Tools => new(Store, Engine, Chat, Notifier, Options, Time);

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    private AgentDispatcher? _dispatcher;

    public RoundRunner CreateRunner() => new(
        Registry, Options, Model, new SpeakerChooser(Options, NullLogger<SpeakerChooser>.Instance), Store, Store,
        Store, Store, Engine, Chat, Notifier, Time, NullLogger<RoundRunner>.Instance);

    public async Task<AgentDispatcher> StartDispatcherAsync()
    {
        _dispatcher = new AgentDispatcher(
            CreateRunner(), Model, Activity, Options, Time, NullLogger<AgentDispatcher>.Instance);
        await _dispatcher.StartAsync(Cancel);
        return _dispatcher;
    }

    /// <summary>Somebody says something, and the agents react to it in one round.</summary>
    public async Task SayAsync(Actor author, string content, params string[] mentions)
    {
        var message = await PostAsync(author, content, mentions);
        await CreateRunner().RunAsync(
            [new AgentTrigger(Tenant, MapId, author.Id, message.Id)], new HashSet<string>(), Cancel);
    }

    public Task StartMapAsync() => CreateRunner().RunAsync(
        [new AgentTrigger(Tenant, MapId, Alice.Id)], new HashSet<string>(), Cancel);

    public async Task<ChatMessage> PostAsync(
        Actor author, string content, string[]? mentions = null, string[]? linkedNodeIds = null)
    {
        var now = Time.GetUtcNow();
        return await Store.AddAsync(
            Tenant,
            new ChatMessage(
                Guid.CreateVersion7(now).ToString(), Tenant, MapId, author, MessageKind.Message, content,
                mentions ?? [], linkedNodeIds ?? [], null, null, now),
            Cancel);
    }

    public async Task ApplyAsync(Actor actor, OperationPayload payload) =>
        (await Engine.SubmitAsync(new OperationIntent(Tenant, MapId, actor, null, 0, payload), Cancel))
            .ShouldBeOfType<SubmitResult.Applied>();

    public Task AddNodeAsync(string id, string label, string parentId = Root, string? body = null) =>
        ApplyAsync(Alice, new AddNodePayload(id, parentId, label, Body: body));

    public async Task<MapState> StateAsync(string tenantId = Tenant) =>
        (await Store.GetStateAsync(tenantId, MapId, Cancel)).ShouldNotBeNull();

    public Task<IReadOnlyList<ChatMessage>> MessagesAsync(string tenantId = Tenant) =>
        Store.GetLatestAsync(tenantId, MapId, null, 100, Cancel);

    public void Dispose() => _dispatcher?.Dispose();

    /// <summary>The real time, but never the same twice, so that messages have a fixed order.</summary>
    private sealed class SteppingTimeProvider : TimeProvider
    {
        private readonly Lock _lock = new();
        private DateTimeOffset _last = System.GetUtcNow();

        public override DateTimeOffset GetUtcNow()
        {
            lock (_lock)
            {
                var now = System.GetUtcNow();
                _last = now > _last.AddMilliseconds(1) ? now : _last.AddMilliseconds(1);
                return _last;
            }
        }
    }
}

/// <summary>Remembers everything that people on the map would have seen, in order.</summary>
internal sealed class RecordingNotifier : IMapNotifier
{
    private readonly Lock _lock = new();
    private readonly List<object> _events = [];

    public IReadOnlyList<object> Events
    {
        get
        {
            lock (_lock)
            {
                return [.. _events];
            }
        }
    }

    public IReadOnlyList<MessageDelta> Deltas => [.. Events.OfType<MessageDelta>()];

    public IReadOnlyList<ChatMessage> Messages => [.. Events.OfType<ChatMessage>()];

    public IReadOnlyList<AppliedOperation> Operations => [.. Events.OfType<AppliedOperation>()];

    public Task OperationAppliedAsync(AppliedOperation operation) => Add(operation);

    public Task MessagePostedAsync(ChatMessage message) => Add(message);

    public Task MessageDeltaAsync(MessageDelta delta) => Add(delta);

    private Task Add(object item)
    {
        lock (_lock)
        {
            _events.Add(item);
        }

        return Task.CompletedTask;
    }
}

internal sealed class FakeActivity : IMapActivity
{
    public volatile bool IsTyping;

    public bool IsAnyoneTyping(string tenantId, string mapId) => IsTyping;
}
