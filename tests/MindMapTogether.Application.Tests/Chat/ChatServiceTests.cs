using MindMapTogether.Application.Chat;
using MindMapTogether.Application.Documents;
using MindMapTogether.Application.Maps;
using MindMapTogether.Application.Security;
using MindMapTogether.Application.Tests.InMemory;
using MindMapTogether.Domain.Chat;
using MindMapTogether.Domain.Maps;

namespace MindMapTogether.Application.Tests.Chat;

public sealed class ChatServiceTests : IAsyncLifetime
{
    private static readonly TestUser Alice = new("alice");
    private static readonly TestUser Bob = new("bob");

    private readonly InMemoryMapStore _store = new();
    private readonly ChatService _chat;
    private string _mapId = "";

    public ChatServiceTests() => _chat = new ChatService(new MapAuthorization(_store), _store, TimeProvider.System);

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        var maps = new MapService(
            _store, _store, new MapAuthorization(_store), new DocumentBacklog(), TimeProvider.System);
        _mapId = (await maps.CreateAsync(Alice, new NewMap("Map"), Cancel)).Value.ShouldNotBeNull().Id;
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    [Fact]
    public async Task Message_is_stored_with_its_author_from_the_token()
    {
        var posted = (await _chat.PostAsync(
            Alice, _mapId, new NewChatMessage("c1", " Hello ", ["bob"], ["node"]), Cancel)).Value.ShouldNotBeNull();

        posted.IsNew.ShouldBeTrue();
        var message = (await LatestAsync()).ShouldHaveSingleItem();
        message.Id.ShouldBe(posted.Message.Id);
        message.Content.ShouldBe("Hello");
        message.Author.Id.ShouldBe("alice");
        message.TenantId.ShouldBe(Alice.TenantId);
        message.Mentions.ShouldBe(["bob"]);
        message.LinkedNodeIds.ShouldBe(["node"]);
    }

    [Fact]
    public async Task Resent_message_is_stored_once()
    {
        var message = new NewChatMessage("c1", "Hello");
        var first = (await _chat.PostAsync(Alice, _mapId, message, Cancel)).Value.ShouldNotBeNull();
        var again = (await _chat.PostAsync(Alice, _mapId, message, Cancel)).Value.ShouldNotBeNull();

        again.IsNew.ShouldBeFalse();
        again.Message.Id.ShouldBe(first.Message.Id);
        (await LatestAsync()).Count.ShouldBe(1);
    }

    [Fact]
    public async Task Invalid_messages_are_refused()
    {
        NewChatMessage[] invalid =
        [
            new("", "Hello"),
            new(new string('x', 101), "Hello"),
            new("c", " "),
            new("c", null!),
            new("c", new string('x', ChatService.MaxContentLength + 1)),
            new("c", "Hello", Mentions: [.. Enumerable.Repeat("x", ChatService.MaxMentions + 1)]),
            new("c", "Hello", LinkedNodeIds: [.. Enumerable.Repeat("x", ChatService.MaxLinkedNodes + 1)]),
            new("c", "Hello", LinkedNodeIds: [""]),
        ];

        foreach (var message in invalid)
        {
            (await _chat.PostAsync(Alice, _mapId, message, Cancel))
                .Status.ShouldBe(ServiceStatus.Invalid, message.ToString());
        }

        (await LatestAsync()).ShouldBeEmpty();
    }

    [Fact]
    public async Task Stranger_can_neither_read_nor_write()
    {
        (await _chat.PostAsync(Bob, _mapId, new NewChatMessage("c1", "Hello"), Cancel))
            .Status.ShouldBe(ServiceStatus.NotFound);
        (await _chat.GetLatestAsync(Bob, _mapId, null, 10, Cancel)).Status.ShouldBe(ServiceStatus.NotFound);
    }

    [Fact]
    public async Task Agent_posts_under_the_id_it_started_writing_with()
    {
        var posted = (await PostAsAgentAsync("explorer", " Two ideas. ")).Value.ShouldNotBeNull();

        posted.Message.Id.ShouldBe("m1");
        var message = (await LatestAsync()).ShouldHaveSingleItem();
        message.Content.ShouldBe("Two ideas.");
        message.Author.Id.ShouldBe("explorer");
        message.RunId.ShouldBe("run");
        message.LinkedNodeIds.ShouldBe(["node"]);
    }

    [Fact]
    public async Task Too_long_message_of_an_agent_is_cut()
    {
        (await PostAsAgentAsync("explorer", new string('x', ChatService.MaxContentLength + 1)))
            .Status.ShouldBe(ServiceStatus.Ok);

        (await LatestAsync()).ShouldHaveSingleItem().Content.Length.ShouldBe(ChatService.MaxContentLength);
    }

    [Fact]
    public async Task Agent_posts_nothing_when_it_is_empty_or_not_on_the_map()
    {
        (await PostAsAgentAsync("explorer", " ")).Status.ShouldBe(ServiceStatus.Invalid);
        (await PostAsAgentAsync("somebody", "Hello")).Status.ShouldNotBe(ServiceStatus.Ok);

        (await LatestAsync()).ShouldBeEmpty();
    }

    [Fact]
    public async Task Notice_comes_from_the_application()
    {
        await _chat.PostNoticeAsync(Alice.TenantId, _mapId, "Something went wrong.", "run", Cancel);

        var message = (await LatestAsync()).ShouldHaveSingleItem();
        message.Author.Kind.ShouldBe(ActorKind.System);
        message.Kind.ShouldBe(MessageKind.System);
        message.RunId.ShouldBe("run");
    }

    [Theory]
    [InlineData(0)]
    [InlineData(ChatService.MaxPageSize + 1)]
    public async Task Page_size_is_limited(int count) =>
        (await _chat.GetLatestAsync(Alice, _mapId, null, count, Cancel)).Status.ShouldBe(ServiceStatus.Invalid);

    private Task<ServiceResult<PostedMessage>> PostAsAgentAsync(string agentId, string content) =>
        _chat.PostAsAgentAsync(
            Alice.TenantId, _mapId, new Actor(ActorKind.Agent, agentId, agentId),
            new NewAgentMessage("m1", MessageKind.Message, content, "run", TimeProvider.System.GetUtcNow(), ["node"]),
            Cancel);

    private async Task<IReadOnlyList<ChatMessage>> LatestAsync() =>
        (await _chat.GetLatestAsync(Alice, _mapId, null, 50, Cancel)).Value.ShouldNotBeNull();
}
