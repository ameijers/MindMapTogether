using MindMapTogether.Agents.Orchestration;
using MindMapTogether.Application.Live;
using MindMapTogether.Domain.Operations;
using static MindMapTogether.Agents.Tests.FakeChatModel;

namespace MindMapTogether.Agents.Tests;

/// <summary>What people see about whose turn it is, and how the conversation goes on after their part.</summary>
public sealed class TeamConversationTests : IDisposable
{
    private readonly AgentFixture _fixture = new();

    private FakeChatModel Model => _fixture.Model;

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    private IEnumerable<string> Seen => _fixture.Notifier.Team.Select(Describe);

    public void Dispose() => _fixture.Dispose();

    [Fact]
    public async Task People_see_who_is_working_and_who_is_next()
    {
        await _fixture.HasStartedAsync();
        Model.Script(Chooser, Choice(("explorer", "Ideas"), ("critic", "React")));
        Model.Script("explorer", Text("Soup."));
        Model.Script("critic", Text("Cold soup?"));

        await _fixture.SayAsync(AgentFixture.Alice, "What do you think?");

        Seen.ShouldBe(["Choosing", "Working: explorer, critic", "Working: critic", "Idle"]);
        _fixture.Notifier.Team.ShouldAllBe(status => status.TenantId == AgentFixture.Tenant);
    }

    [Fact]
    public async Task People_hear_that_nobody_has_to_answer()
    {
        await _fixture.HasStartedAsync();
        Model.Script(Chooser, Choice());

        await _fixture.SayAsync(AgentFixture.Alice, "Thanks!");

        Seen.ShouldBe(["Choosing", "Idle, nothing to add"]);
        _fixture.Notifier.Messages.ShouldBeEmpty("it is not worth a message");
    }

    [Fact]
    public async Task Nobody_keeps_waiting_after_a_failure()
    {
        Model.Script("explorer", Fail());

        await _fixture.SayAsync(AgentFixture.Alice, "Ideas?", "explorer");

        Seen.ShouldBe(["Working: explorer", "Idle"]);
    }

    [Fact]
    public async Task Agents_say_that_they_wait_but_not_when_somebody_only_opens_the_map()
    {
        var dispatcher = await _fixture.StartDispatcherAsync();
        dispatcher.Enqueue(Trigger(AgentTriggerKind.PersonJoined));
        await UntilAsync(() => _fixture.Notifier.Team.Count == 1);
        Seen.ShouldBe(["Idle"]);

        Model.Script("explorer", Text("Soup."));
        var message = await _fixture.PostAsync(AgentFixture.Alice, "Ideas?", ["explorer"]);
        dispatcher.Enqueue(Trigger(AgentTriggerKind.Message) with { MessageId = message.Id });
        await UntilAsync(() => _fixture.Notifier.Team.Count == 4);
        Seen.Skip(1).ShouldBe(["Waiting", "Working: explorer", "Idle"]);
    }

    [Fact]
    public async Task Second_agent_reacts_to_the_first()
    {
        await _fixture.HasStartedAsync();
        Model.Script(Chooser, Choice(("explorer", "Ideas"), ("critic", "React")));
        Model.Script("explorer", Text("Soup every day."));
        Model.Script("critic", Text("The Explorer forgets the summer."));

        await _fixture.SayAsync(AgentFixture.Alice, "What do you think?");

        Model.CallsOf("explorer").ShouldHaveSingleItem().Input.ShouldNotContain("has just spoken");
        var input = Model.CallsOf("critic").ShouldHaveSingleItem().Input;
        input.ShouldContain("Soup every day.");
        input.ShouldContain("The Explorer has just spoken");
    }

    [Fact]
    public async Task Facilitator_says_what_is_next_when_the_last_suggestion_is_reviewed()
    {
        var (soup, bread) = await SuggestTwoAsync();
        await _fixture.ApplyAsync(AgentFixture.Alice, new AcceptSuggestionPayload(soup));
        await ReviewedAsync();
        Model.CallsOf("facilitator").ShouldBeEmpty("there is still one to review");

        await _fixture.ApplyAsync(AgentFixture.Alice, new RejectSuggestionPayload(bread));
        Model.Script("facilitator", Text("Soup it is. Who cooks?"));
        await ReviewedAsync();

        var call = Model.CallsOf("facilitator").ShouldHaveSingleItem();
        call.Deployment.ShouldBe("fast-model");
        call.Input.ShouldContain("Accepted nodes: Soup");
        call.Input.ShouldContain("Rejected nodes: Bread");
        call.Options.Tools.ShouldNotBeNull().Select(tool => tool.Name).ShouldBe(["set_phase"]);
        _fixture.Notifier.Messages[^1].Content.ShouldBe("Soup it is. Who cooks?");

        // Somebody who changes their mind does not get the same advice again.
        await ReviewedAsync();
        Model.CallsOf("facilitator").Count.ShouldBe(1);
    }

    [Fact]
    public async Task New_message_is_more_important_than_the_review()
    {
        var (soup, bread) = await SuggestTwoAsync();
        await _fixture.ApplyAsync(AgentFixture.Alice, new AcceptSuggestionPayload(soup));
        await _fixture.ApplyAsync(AgentFixture.Alice, new AcceptSuggestionPayload(bread));
        var message = await _fixture.PostAsync(AgentFixture.Alice, "Risks?", ["critic"]);
        Model.Script("critic", Text("Salt."));

        await _fixture.CreateRunner().RunAsync(
            [
                Trigger(AgentTriggerKind.SuggestionReviewed),
                Trigger(AgentTriggerKind.Message) with { MessageId = message.Id },
            ],
            new HashSet<string>(), Cancel);

        Model.CallsOf("facilitator").ShouldBeEmpty();
        _fixture.Notifier.Messages[^1].Content.ShouldBe("Salt.");
    }

    [Fact]
    public async Task Review_starts_the_Facilitator_but_not_now_to_a_phase_does_not()
    {
        var (soup, bread) = await SuggestTwoAsync();
        Model.Script("facilitator", Text("Nice."), Use(("set_phase", new { phase = "Diverge" })), Text("On to ideas?"));
        var dispatcher = await _fixture.StartDispatcherAsync();
        dispatcher.OperationApplied(await _fixture.ApplyAsync(AgentFixture.Alice, new AcceptSuggestionPayload(soup)));
        dispatcher.OperationApplied(await _fixture.ApplyAsync(AgentFixture.Alice, new AcceptSuggestionPayload(bread)));
        await UntilAsync(() => _fixture.Notifier.Messages[^1].Content == "Nice."
            && _fixture.Notifier.Team[^1].Activity == TeamActivity.Idle);

        await _fixture.SayAsync(AgentFixture.Alice, "Next?", "facilitator");
        var advice = (await _fixture.StateAsync()).ProposedChanges.Values.ShouldHaveSingleItem();
        var count = _fixture.Notifier.Team.Count;
        dispatcher.OperationApplied(
            await _fixture.ApplyAsync(AgentFixture.Alice, new RejectSuggestionPayload(advice.Id)));
        await Task.Delay(400, Cancel);

        _fixture.Notifier.Team.Count.ShouldBe(count, "nobody looked");
    }

    private static string Describe(TeamStatus status)
    {
        List<string> names = [.. status.Speaker is { } speaker ? [speaker.Id] : Array.Empty<string>()];
        names.AddRange((status.Next ?? []).Select(next => next.Id));
        return $"{status.Activity}{(names.Count > 0 ? $": {string.Join(", ", names)}" : null)}"
            + (status.HasNothingToAdd ? ", nothing to add" : null);
    }

    private static AgentTrigger Trigger(AgentTriggerKind kind) =>
        new(AgentFixture.Tenant, AgentFixture.MapId, AgentFixture.Alice.Id, kind);

    private Task ReviewedAsync() => _fixture.TriggerAsync(AgentTriggerKind.SuggestionReviewed, AgentFixture.Alice);

    private async Task<(string First, string Second)> SuggestTwoAsync()
    {
        Model.Script("explorer", Use(("propose_nodes", new
        {
            nodes = new[]
            {
                new { parentId = "n1", label = "Soup", type = "Idea" },
                new { parentId = "n1", label = "Bread", type = "Idea" },
            },
        })), Text("Two ideas."));
        await _fixture.SayAsync(AgentFixture.Alice, "Ideas?", "explorer");
        var ids = _fixture.Notifier.Messages[^1].LinkedNodeIds;
        return (ids[0], ids[1]);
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
