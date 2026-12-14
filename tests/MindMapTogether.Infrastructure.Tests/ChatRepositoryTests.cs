using MindMapTogether.Domain.Chat;
using MindMapTogether.Domain.Maps;
using static MindMapTogether.Infrastructure.Tests.TestMap;

namespace MindMapTogether.Infrastructure.Tests;

public sealed class ChatRepositoryTests(CosmosFixture cosmos)
{
    private readonly string _tenantId = NewTenant();

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Messages_come_back_in_order_and_in_pages()
    {
        var sent = new List<ChatMessage>();
        for (var i = 0; i < 5; i++)
        {
            sent.Add(await cosmos.Chat.AddAsync(_tenantId, Message(i, Alice, $"c{i}"), Cancel));
        }

        var latest = await cosmos.Chat.GetLatestAsync(_tenantId, "map", null, 2, Cancel);
        latest.Select(message => message.Content).ShouldBe(["Message 3", "Message 4"]);
        latest[0].ShouldHaveContentOf(sent[3]);

        (await cosmos.Chat.GetLatestAsync(_tenantId, "map", latest[0].Id, 10, Cancel))
            .Select(message => message.Content).ShouldBe(["Message 0", "Message 1", "Message 2"]);
    }

    [Fact]
    public async Task Resent_message_gives_the_first_one_back()
    {
        var first = await cosmos.Chat.AddAsync(_tenantId, Message(0, Alice, "same"), Cancel);
        var again = await cosmos.Chat.AddAsync(_tenantId, Message(1, Alice, "same"), Cancel);
        var other = await cosmos.Chat.AddAsync(_tenantId, Message(2, Bob, "same"), Cancel);

        again.ShouldHaveContentOf(first);
        other.Content.ShouldBe("Message 2");
        (await cosmos.Chat.GetLatestAsync(_tenantId, "map", null, 10, Cancel)).Count.ShouldBe(2);
    }

    private ChatMessage Message(int number, Actor author, string clientMessageId)
    {
        var time = DateTimeOffset.UnixEpoch.AddMinutes(number);
        return new ChatMessage(
            Guid.CreateVersion7(time).ToString(), _tenantId, "map", author, MessageKind.Message, $"Message {number}",
            ["bob"], ["node"], null, clientMessageId, time, [new HumanQuestion("Who is it for?", ["Children", "Adults"])]);
    }
}
