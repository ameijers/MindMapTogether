using System.Text;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using MindMapTogether.Application.Chat;
using MindMapTogether.Application.Cost;
using MindMapTogether.Application.Documents;
using MindMapTogether.Application.Live;
using MindMapTogether.Application.Maps;
using MindMapTogether.Application.Security;
using MindMapTogether.Application.Tests.InMemory;
using MindMapTogether.Domain.Chat;
using MindMapTogether.Domain.Documents;
using MindMapTogether.Domain.Maps;
using MindMapTogether.Domain.Operations;
using MindMapTogether.Domain.Runs;

namespace MindMapTogether.Application.Tests.Documents;

/// <summary>
/// A map of Alice (owner), Bob (editor) and Victor (viewer). The same map id also exists in another
/// tenant, with another owner.
/// </summary>
internal sealed class DocumentFixture : IMapNotifier
{
    public Task TeamStatusChangedAsync(TeamStatus status) => Task.CompletedTask;

    public Task MapSettingsChangedAsync(Map map) => Task.CompletedTask;

    public Task RunChangedAsync(AgentRun run) => Task.CompletedTask;

    public Task UsageChangedAsync(UsageChange change)
    {
        Usage.Add(change);
        return Task.CompletedTask;
    }

    public const string MapId = "map";

    public static readonly TestUser Alice = new("alice");
    public static readonly TestUser Bob = new("bob");
    public static readonly TestUser Victor = new("victor");
    public static readonly TestUser Stranger = new("stranger");
    public static readonly TestUser Intruder = new("tenant-2", "alice", "Alice of somewhere else");

    public DocumentFixture()
    {
        AddMap(Alice, (Alice, MapRole.Owner), (Bob, MapRole.Editor), (Victor, MapRole.Viewer));
        AddMap(Intruder, (Intruder, MapRole.Owner));

        var options = Options.Create(Limits);
        var authorization = new MapAuthorization(Store);
        Library = new DocumentLibrary(Documents, Documents, Documents, Documents);
        Service = new DocumentService(
            authorization, Documents, Documents, Library, Backlog, this, options, TimeProvider.System);
        Maps = new MapService(Store, Store, authorization, Backlog, TimeProvider.System);
        Costs = new CostService(Store, Options.Create(Prices), TimeProvider.System, NullLogger<CostService>.Instance);
        Worker = new DocumentWorker(
            Backlog, Documents, Documents, Documents, Documents, Documents,
            new ChatService(authorization, Store, TimeProvider.System), Store, Costs, this, options, TimeProvider.System,
            NullLogger<DocumentWorker>.Instance);
    }

    public DocumentOptions Limits { get; } = new() { MaxFileMegabytes = 1, MaxDocumentsPerMap = 3 };

    public InMemoryMapStore Store { get; } = new();

    public InMemoryDocuments Documents { get; } = new();

    public DocumentBacklog Backlog { get; } = new();

    public DocumentLibrary Library { get; }

    public DocumentService Service { get; }

    public MapService Maps { get; }

    public DocumentWorker Worker { get; }

    public CostService Costs { get; }

    /// <summary>€1 per page, and nothing for the rest.</summary>
    public static CostOptions Prices { get; } = new()
    {
        Prices =
        {
            ["content-understanding"] = new ServicePrice { Pages = 1_000 },
            ["content-understanding-digital"] = new ServicePrice(),
            ["embedding-model"] = new ServicePrice(),
        },
    };

    public List<UsageChange> Usage { get; } = [];

    public List<DocumentChange> Changes { get; } = [];

    public List<ChatMessage> Messages { get; } = [];

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    public Task<ServiceResult<DocumentInfo>> UploadAsync(
        TestUser user, string name = "notes.md", string content = "# Notes\n\nWarm food.") =>
        Service.AddFileAsync(user, MapId, name, new MemoryStream(Encoding.UTF8.GetBytes(content)), Cancel);

    /// <summary>Does what is in the backlog at this moment.</summary>
    public async Task WorkAsync()
    {
        foreach (var task in TakeTasks())
        {
            await Worker.RunAsync(task, Cancel);
        }
    }

    public List<DocumentTask> TakeTasks()
    {
        var tasks = new List<DocumentTask>();
        while (Backlog.Tasks.TryRead(out var task))
        {
            tasks.Add(task);
        }

        return tasks;
    }

    public async Task<DocumentInfo> OnlyDocumentAsync() =>
        (await Documents.ListAsync(Alice.TenantId, MapId, Cancel)).ShouldHaveSingleItem();

    public Task OperationAppliedAsync(AppliedOperation operation) => Task.CompletedTask;

    public Task MessageDeltaAsync(MessageDelta delta) => Task.CompletedTask;

    public Task MessagePostedAsync(ChatMessage message)
    {
        Messages.Add(message);
        return Task.CompletedTask;
    }

    public Task DocumentChangedAsync(DocumentChange change)
    {
        Changes.Add(change);
        return Task.CompletedTask;
    }

    private void AddMap(TestUser owner, params (TestUser User, MapRole Role)[] members)
    {
        var now = DateTimeOffset.UtcNow;
        Store.Add(
            new Map(
                MapId, owner.TenantId, "Map", "", OutcomeType.Plan, Phase.Seed, owner.UserId,
                [.. members.Select(member => new MapMember(member.User.UserId, member.User.DisplayName, member.Role))],
                MapService.DefaultSettings, 0, now, now),
            MapState.Create(owner.TenantId, MapId, "root", "Map", owner.Actor, now));
    }
}
