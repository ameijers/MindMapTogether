using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using MindMapTogether.Agents.Configuration;
using MindMapTogether.Agents.Orchestration;
using MindMapTogether.Agents.Tools;
using MindMapTogether.Application.Chat;
using MindMapTogether.Application.Cost;
using MindMapTogether.Application.Documents;
using MindMapTogether.Application.Live;
using MindMapTogether.Application.Maps;
using MindMapTogether.Application.Operations;
using MindMapTogether.Application.Security;
using MindMapTogether.Application.Tests.InMemory;
using MindMapTogether.Domain.Chat;
using MindMapTogether.Domain.Maps;
using MindMapTogether.Domain.Operations;
using MindMapTogether.Domain.Runs;
using MindMapTogether.Domain.Usage;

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
                        new MapMember(Victor.Id, "Victor Will Jansen", MapRole.Viewer),
                    ],
                    new MapSettings(
                        1m, 10m, false, AcceptancePolicy.ReviewAtCheckpoint,
                        enabledAgents.Length > 0
                            ? enabledAgents
                            : [.. MapService.DefaultSettings.EnabledAgents]),
                    0, now, now),
                MapState.Create(tenantId, MapId, Root, "Lunch club", Alice, now));
        }

        Engine = new OperationEngine(new MapAuthorization(Store), Store, Store, Store, Time);
        Chat = new ChatService(new MapAuthorization(Store), Store, Time);
        var prices = new CostOptions();
        Configuration.GetSection(CostOptions.Section).Bind(prices);
        Costs = new CostService(Store, Microsoft.Extensions.Options.Options.Create(prices), Time, NullLogger<CostService>.Instance);
    }

    public static IConfigurationRoot Configuration { get; } = new ConfigurationBuilder()
        .SetBasePath(AppContext.BaseDirectory)
        .AddJsonFile("appsettings.json")
        .Build();

    public static AgentRegistry Registry { get; } = AgentRegistry.Load(Configuration);

    public static AgentDefinition Facilitator { get; } = Agent("facilitator");

    public static AgentDefinition Explorer { get; } = Agent("explorer");

    public InMemoryMapStore Store { get; } = new();

    public FakeChatModel Model { get; init; } = new();

    public RecordingNotifier Notifier { get; } = new();

    public FakeActivity Activity { get; } = new();

    public TimeProvider Time { get; } = new SteppingTimeProvider();

    public AgentRuntimeOptions Options { get; } = new()
    {
        LightDeployment = "fast-model",
        Pause = TimeSpan.FromMilliseconds(1),
        PhasePause = TimeSpan.FromMilliseconds(1),
        ReviewPause = TimeSpan.FromMilliseconds(1),
        MaxWaitForTyping = TimeSpan.FromSeconds(30),
        StreamInterval = TimeSpan.Zero,
        Outcome =
        {
            Pause = TimeSpan.FromMilliseconds(1),
            PauseInLeadPhase = TimeSpan.FromMilliseconds(1),
            MinInterval = TimeSpan.Zero,
            MinNodes = 1,
        },
    };

    public OperationEngine Engine { get; }

    public ChatService Chat { get; }

    /// <summary>With the real prices.</summary>
    public CostService Costs { get; }

    public InMemoryDocuments Documents { get; } = new();

    public ToolServices Tools => new(
        Store, new DocumentLibrary(Documents, Documents, Documents, Documents), Engine, Chat, Notifier,
        new WebSearcher(Model, Connector, Options, NullLogger<WebSearcher>.Instance), Costs, Options, Time);

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    private AgentDispatcher? _dispatcher;
    private OutcomeKeeper? _keeper;

    private ModelConnector Connector => new(Model, Costs, Time, NullLogger<ModelConnector>.Instance);

    private RunRecorder Recorder => new(Store, Costs, Notifier, Time);

    private GroupChat Group => new(Connector, Tools, NullLogger<GroupChat>.Instance);

    public static AgentDefinition Agent(string id) => Registry.All.Single(agent => agent.Id == id);

    public RoundRunner CreateRunner() => new(
        Registry, Connector, Recorder, new SpeakerChooser(Options, NullLogger<SpeakerChooser>.Instance), Group,
        new RecapWriter(Registry, Connector, Recorder, Store, Tools, NullLogger<RecapWriter>.Instance),
        Store, Tools, NullLogger<RoundRunner>.Instance);

    public OutcomeWriter CreateOutcomeWriter() => new(
        Registry, Connector, Recorder, Store, Tools, NullLogger<OutcomeWriter>.Instance);

    public async Task<OutcomeKeeper> StartOutcomeKeeperAsync()
    {
        _keeper = CreateKeeper();
        await _keeper.StartAsync(Cancel);
        return _keeper;
    }

    private OutcomeKeeper CreateKeeper() => new(
        CreateOutcomeWriter(), Model, Options.Outcome, Time, NullLogger<OutcomeKeeper>.Instance);

    private AutopilotRunner CreateAutopilot() => new(
        Registry, Connector, Recorder, new RoundPlanner(Options, NullLogger<RoundPlanner>.Instance), Group,
        new CheckpointWriter(Connector, Options, NullLogger<CheckpointWriter>.Instance), _keeper ??= CreateKeeper(),
        Store, Tools, NullLogger<AutopilotRunner>.Instance);

    /// <summary>What people use to start and stop a run. Needs a started dispatcher to do something.</summary>
    public AutopilotService CreateService(AgentDispatcher dispatcher) => new(
        new MapAuthorization(Store), Store, Store, Model, Costs, Chat, Notifier, Registry, dispatcher, Options, Time,
        NullLogger<AutopilotService>.Instance);

    /// <summary>Uses something that costs at least this much, before the test starts.</summary>
    public async Task SpendAsync(decimal amount, string userId = "alice", string mapId = MapId) =>
        (await Costs.RecordAsync(Tenant, new UsageRecord(
            Guid.NewGuid().ToString(), Tenant, mapId, null, userId, "documents", "content-understanding", 0, 0, 0, 0,
            null, null, Time.GetUtcNow(), Pages: (int)Math.Ceiling(amount * 1_000 / 4.5577m))))
            .ShouldBeGreaterThanOrEqualTo(amount);

    public async Task<AgentDispatcher> StartDispatcherAsync()
    {
        _dispatcher = new AgentDispatcher(
            CreateRunner(), CreateAutopilot(), Model, Activity, Notifier, Options, Time,
            NullLogger<AgentDispatcher>.Instance);
        await _dispatcher.StartAsync(Cancel);
        return _dispatcher;
    }

    /// <summary>Somebody says something, and the agents react to it in one round.</summary>
    public async Task SayAsync(Actor author, string content, params string[] mentions)
    {
        var message = await PostAsync(author, content, mentions);
        await CreateRunner().RunAsync(
            [new AgentTrigger(Tenant, MapId, author.Id, AgentTriggerKind.Message, message.Id)], new HashSet<string>(), Cancel);
    }

    public Task StartMapAsync() => TriggerAsync(AgentTriggerKind.NewMap, Alice);

    /// <summary>The team has started already, so the next message is an ordinary one.</summary>
    public Task<ChatMessage> HasStartedAsync() => PostAsync(Facilitator.Actor, "Welcome.");

    /// <summary>Puts a document on the map that has already been read. Its id is its title in lower case.</summary>
    public void AddDocument(string title, string text, string tenantId = Tenant) =>
        Documents.AddReady(tenantId, MapId, title, text, title.ToLowerInvariant());

    /// <summary>What the owner does with "Use the internet".</summary>
    /// <summary>What the owner chooses in the Agents dialog.</summary>
    public async Task ChooseModelsAsync(params AgentModelChoice[] choices) => (await Store.UpdateAsync(
        Tenant, MapId, new MapUpdate(AgentModels: choices), Time.GetUtcNow(), Cancel)).ShouldNotBeNull();

    public async Task SwitchInternetAsync(bool isOn) => (await Store.UpdateAsync(
        Tenant, MapId, new MapUpdate(WebResearchEnabled: isOn), Time.GetUtcNow(), Cancel)).ShouldNotBeNull();

    /// <summary>Something else than a message happens.</summary>
    public Task TriggerAsync(AgentTriggerKind kind, Actor person) => CreateRunner().RunAsync(
        [new AgentTrigger(Tenant, MapId, person.Id, kind)], new HashSet<string>(), Cancel);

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

    public async Task<AppliedOperation> ApplyAsync(Actor actor, OperationPayload payload) =>
        (await Engine.SubmitAsync(new OperationIntent(Tenant, MapId, actor, null, 0, payload), Cancel))
            .ShouldBeOfType<SubmitResult.Applied>().Operation;

    public Task<AppliedOperation> AddNodeAsync(
        string id, string label, string parentId = Root, string? body = null) =>
        ApplyAsync(Alice, new AddNodePayload(id, parentId, label, Body: body));

    public async Task<MapState> StateAsync(string tenantId = Tenant) =>
        (await Store.GetStateAsync(tenantId, MapId, Cancel)).ShouldNotBeNull();

    public Task<IReadOnlyList<ChatMessage>> MessagesAsync(string tenantId = Tenant) =>
        Store.GetLatestAsync(tenantId, MapId, null, 100, Cancel);

    public void Dispose()
    {
        _dispatcher?.Dispose();
        _keeper?.Dispose();
    }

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
    private readonly List<TeamStatus> _team = [];
    private readonly List<AgentRun> _runs = [];
    private readonly List<UsageChange> _usage = [];

    /// <summary>Every step of a run that people saw.</summary>
    public IReadOnlyList<AgentRun> Runs
    {
        get
        {
            lock (_lock)
            {
                return [.. _runs];
            }
        }
    }

    public IReadOnlyList<UsageChange> Usage
    {
        get
        {
            lock (_lock)
            {
                return [.. _usage];
            }
        }
    }

    /// <summary>What people saw about whose turn it is. Apart from the rest, because it comes with everything.</summary>
    public IReadOnlyList<TeamStatus> Team
    {
        get
        {
            lock (_lock)
            {
                return [.. _team];
            }
        }
    }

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

    public Task DocumentChangedAsync(DocumentChange change) => Add(change);

    public Task MapSettingsChangedAsync(Map map) => Add(map);

    public Task TeamStatusChangedAsync(TeamStatus status)
    {
        lock (_lock)
        {
            _team.Add(status);
        }

        return Task.CompletedTask;
    }

    public Task RunChangedAsync(AgentRun run) => Add(_runs, run);

    public Task UsageChangedAsync(UsageChange change) => Add(_usage, change);

    private Task Add(object item) => Add(_events, item);

    private Task Add<T>(List<T> list, T item)
    {
        lock (_lock)
        {
            list.Add(item);
        }

        return Task.CompletedTask;
    }
}

internal sealed class FakeActivity : IMapActivity
{
    public volatile bool IsTyping;

    public bool IsAnyoneTyping(string tenantId, string mapId) => IsTyping;
}
