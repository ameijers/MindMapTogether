using MindMapTogether.Agents.Orchestration;
using MindMapTogether.Domain.Maps;
using MindMapTogether.Domain.Runs;
using static MindMapTogether.Agents.Tests.FakeChatModel;

namespace MindMapTogether.Agents.Tests;

/// <summary>When the agents start, and what happens in the meantime.</summary>
public sealed class AgentDispatcherTests : IDisposable
{
    private readonly AgentFixture _fixture = new();

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    public void Dispose() => _fixture.Dispose();

    [Fact]
    public async Task Agents_wait_while_somebody_is_typing()
    {
        _fixture.Activity.IsTyping = true;
        _fixture.Model.Script("explorer", Text("Hi"));
        var dispatcher = await _fixture.StartDispatcherAsync();

        await SendAsync(_fixture, dispatcher, AgentFixture.Alice, "Hello");
        await Task.Delay(600, Cancel);
        _fixture.Model.Calls.ShouldBeEmpty();

        _fixture.Activity.IsTyping = false;
        await UntilAsync(() => _fixture.Notifier.Messages.Count == 1);
    }

    [Fact]
    public async Task Agents_do_not_wait_forever()
    {
        _fixture.Activity.IsTyping = true;
        _fixture.Options.MaxWaitForTyping = TimeSpan.FromMilliseconds(300);
        _fixture.Model.Script("explorer", Text("Hi"));
        var dispatcher = await _fixture.StartDispatcherAsync();

        await SendAsync(_fixture, dispatcher, AgentFixture.Alice, "Hello");

        await UntilAsync(() => _fixture.Notifier.Messages.Count == 1);
    }

    [Fact]
    public async Task Messages_shortly_after_each_other_get_one_answer()
    {
        _fixture.Activity.IsTyping = true;
        _fixture.Model.Script("explorer", Text("Both"));
        var dispatcher = await _fixture.StartDispatcherAsync();

        await SendAsync(_fixture, dispatcher, AgentFixture.Alice, "First");
        await SendAsync(_fixture, dispatcher, AgentFixture.Bob, "Second");
        _fixture.Activity.IsTyping = false;
        await UntilAsync(() => _fixture.Notifier.Messages.Count == 1);
        await dispatcher.StopAsync(Cancel);

        var input = _fixture.Model.Calls.ShouldHaveSingleItem().Input;
        input.ShouldContain("First");
        input.ShouldContain("Second");
    }

    [Fact]
    public async Task Message_during_an_answer_gets_its_own_round_afterwards()
    {
        var isAnswering = new TaskCompletionSource();
        var mayFinish = new TaskCompletionSource();
        _fixture.Model.Script(
            "explorer",
            async (call, cancel) =>
            {
                isAnswering.SetResult();
                await mayFinish.Task.WaitAsync(cancel);
                return await Text("One")(call, cancel);
            },
            Text("Two"));
        var dispatcher = await _fixture.StartDispatcherAsync();

        await SendAsync(_fixture, dispatcher, AgentFixture.Alice, "First");
        await isAnswering.Task.WaitAsync(Cancel);
        await SendAsync(_fixture, dispatcher, AgentFixture.Bob, "Second");
        await Task.Delay(300, Cancel);
        _fixture.Model.Calls.Count.ShouldBe(1);

        mayFinish.SetResult();
        await UntilAsync(() => _fixture.Notifier.Messages.Count == 2);
        _fixture.Notifier.Messages.Select(message => message.Content).ShouldBe(["One", "Two"]);
    }

    [Fact]
    public async Task Failure_does_not_stop_the_next_round()
    {
        _fixture.Model.Script("explorer", Fail(), Text("Better"));
        var dispatcher = await _fixture.StartDispatcherAsync();

        await SendAsync(_fixture, dispatcher, AgentFixture.Alice, "First");
        await UntilAsync(() => _fixture.Notifier.Messages.Count == 1);
        dispatcher.Enqueue(new AgentTrigger(AgentFixture.Tenant, "deleted-map", "alice", AgentTriggerKind.NewMap));
        await SendAsync(_fixture, dispatcher, AgentFixture.Alice, "Second");

        await UntilAsync(() => _fixture.Notifier.Messages.Count == 2);
        _fixture.Notifier.Messages[^1].Content.ShouldBe("Better");
    }

    [Fact]
    public async Task Stopping_the_app_breaks_off_the_answer()
    {
        var isAnswering = new TaskCompletionSource();
        _fixture.Model.Script("explorer", async (_, cancel) =>
        {
            isAnswering.SetResult();
            await Task.Delay(Timeout.Infinite, cancel);
            return [];
        });
        var dispatcher = await _fixture.StartDispatcherAsync();
        await SendAsync(_fixture, dispatcher, AgentFixture.Alice, "Hello");
        await isAnswering.Task.WaitAsync(Cancel);

        await dispatcher.StopAsync(Cancel);

        _fixture.Notifier.Deltas[^1].IsCancelled.ShouldBeTrue();
        _fixture.Store.Runs.ShouldHaveSingleItem().Status.ShouldBe(RunStatus.Stopped);
    }

    [Fact]
    public async Task Without_models_nothing_happens()
    {
        using var fixture = new AgentFixture { Model = new FakeChatModel { IsAvailable = false } };
        var dispatcher = await fixture.StartDispatcherAsync();

        await SendAsync(fixture, dispatcher, AgentFixture.Alice, "Hello");
        await Task.Delay(300, Cancel);

        fixture.Model.Calls.ShouldBeEmpty();
        fixture.Store.Runs.ShouldBeEmpty();
    }

    private static async Task SendAsync(
        AgentFixture fixture, AgentDispatcher dispatcher, Actor author, string text)
    {
        var message = await fixture.PostAsync(author, text, ["explorer"]);
        dispatcher.Enqueue(new AgentTrigger(AgentFixture.Tenant, AgentFixture.MapId, author.Id, AgentTriggerKind.Message, message.Id));
    }

    private static async Task UntilAsync(Func<bool> condition)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(Cancel);
        timeout.CancelAfter(TimeSpan.FromSeconds(20));
        while (!condition())
        {
            await Task.Delay(20, timeout.Token);
        }
    }
}
