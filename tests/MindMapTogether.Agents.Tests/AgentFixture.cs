using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using MindMapTogether.Agents.Configuration;
using MindMapTogether.Agents.Orchestration;
using MindMapTogether.Agents.Tools;
using MindMapTogether.Application.Chat;
using MindMapTogether.Application.Knowledge;
using MindMapTogether.Application.Live;
using MindMapTogether.Application.Maps;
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
                        enabledAgents.Length > 0
                            ? enabledAgents
                            : [.. MapService.DefaultSettings.EnabledAgents]),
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

    public FakeKnowledge Knowledge { get; } = new();

    public ToolServices Tools => new(Store, Knowledge, Engine, Chat, Notifier, Options, Time);

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    private AgentDispatcher? _dispatcher;
    private OutcomeKeeper? _keeper;

    private ModelConnector Connector => new(Model, Store, Time, NullLogger<ModelConnector>.Instance);

    private RunRecorder Recorder => new(Store, Time);

    public static AgentDefinition Agent(string id) => Registry.All.Single(agent => agent.Id == id);

    public RoundRunner CreateRunner() => new(
        Registry, Connector, Recorder, new SpeakerChooser(Options, NullLogger<SpeakerChooser>.Instance),
        new RecapWriter(Registry, Connector, Recorder, Store, Tools, NullLogger<RecapWriter>.Instance),
        Store, Tools, NullLogger<RoundRunner>.Instance);

    public OutcomeWriter CreateOutcomeWriter() => new(
        Registry, Connector, Recorder, Store, Tools, NullLogger<OutcomeWriter>.Instance);

    public async Task<OutcomeKeeper> StartOutcomeKeeperAsync()
    {
        _keeper = new OutcomeKeeper(
            CreateOutcomeWriter(), Model, Options.Outcome, Time, NullLogger<OutcomeKeeper>.Instance);
        await _keeper.StartAsync(Cancel);
        return _keeper;
    }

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
            [new AgentTrigger(Tenant, MapId, author.Id, AgentTriggerKind.Message, message.Id)], new HashSet<string>(), Cancel);
    }

    public Task StartMapAsync() => TriggerAsync(AgentTriggerKind.NewMap, Alice);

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

/// <summary>Documents of a map. A search finds everything there is on that map, whatever the question.</summary>
internal sealed class FakeKnowledge : IKnowledgeService
{
    private readonly List<(string TenantId, string MapId, KnowledgePassage Passage)> _passages = [];

    public void Add(string title, string text, string tenantId = AgentFixture.Tenant) => _passages.Add((
        tenantId, AgentFixture.MapId,
        new KnowledgePassage(text, new SourceRef(SourceKind.Document, title, title, "page 2", Snippet: null, Url: null))));

    public Task<bool> HasDocumentsAsync(string tenantId, string mapId, CancellationToken cancellationToken) =>
        Task.FromResult(Of(tenantId, mapId).Count > 0);

    public Task<IReadOnlyList<KnowledgePassage>> SearchAsync(
        string tenantId, string mapId, string query, int maxCount, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<KnowledgePassage>>([.. Of(tenantId, mapId).Take(maxCount)]);

    private List<KnowledgePassage> Of(string tenantId, string mapId) =>
        [.. _passages.Where(item => item.TenantId == tenantId && item.MapId == mapId).Select(item => item.Passage)];
}

internal sealed class FakeActivity : IMapActivity
{
    public volatile bool IsTyping;

    public bool IsAnyoneTyping(string tenantId, string mapId) => IsTyping;
}
