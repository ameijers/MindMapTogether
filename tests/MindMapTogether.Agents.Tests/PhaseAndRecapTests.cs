using MindMapTogether.Agents.Orchestration;
using MindMapTogether.Application.Maps;
using MindMapTogether.Domain.Chat;
using MindMapTogether.Domain.Maps;
using MindMapTogether.Domain.Operations;
using MindMapTogether.Domain.Runs;
using static MindMapTogether.Agents.Tests.FakeChatModel;

namespace MindMapTogether.Agents.Tests;

/// <summary>What a phase does, agents that work at the same time, and recaps.</summary>
public sealed class PhaseAndRecapTests : IDisposable
{
    private readonly AgentFixture _fixture = new();

    private FakeChatModel Model => _fixture.Model;

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    public void Dispose() => _fixture.Dispose();

    [Theory]
    [InlineData(Phase.Challenge, "critic")]
    [InlineData(Phase.Converge, "structurer")]
    [InlineData(Phase.Shape, "builder")]
    public async Task Lead_agent_starts_after_a_change_of_phase(Phase phase, string agent)
    {
        await SetPhaseAsync(phase);
        Model.Script(agent, Text("Here I am."));

        await _fixture.TriggerAsync(AgentTriggerKind.PhaseChanged, AgentFixture.Alice);

        Model.Calls.ShouldHaveSingleItem().Input.ShouldContain("you have the lead in it");
        var messages = _fixture.Notifier.Messages;
        messages.Select(message => message.Author.Id).ShouldBe(["facilitator", agent]);
        messages[0].Content.ShouldStartWith($"**{phase}.**");
        messages[0].Content.ShouldContain($"The {AgentFixture.Agent(agent).Name} ", customMessage: "who starts");
        _fixture.Store.Runs.ShouldHaveSingleItem().Mode.ShouldBe(RunMode.Interactive);
    }

    [Theory]
    [InlineData(Phase.Seed, "tell me what is fixed")]
    [InlineData(Phase.Ground, "let the owner switch on \"Use the internet\"")]
    public async Task Facilitator_says_what_is_needed_when_the_lead_has_nothing_to_do(Phase phase, string advice)
    {
        // A map starts in Seed, so go there from somewhere else.
        await SetPhaseAsync(Phase.Shape);
        await SetPhaseAsync(phase);

        await _fixture.TriggerAsync(AgentTriggerKind.PhaseChanged, AgentFixture.Alice);

        Model.Calls.ShouldBeEmpty("this text is fixed");
        var message = _fixture.Notifier.Messages.ShouldHaveSingleItem();
        message.Author.Id.ShouldBe("facilitator");
        message.Content.ShouldContain(advice);
        _fixture.Store.Runs.ShouldHaveSingleItem().Status.ShouldBe(RunStatus.Completed);
    }

    [Fact]
    public async Task Without_the_Facilitator_the_app_introduces_the_phase()
    {
        using var fixture = new AgentFixture("critic");
        await fixture.ApplyAsync(AgentFixture.Alice, new SetPhasePayload(Phase.Diverge));

        await fixture.TriggerAsync(AgentTriggerKind.PhaseChanged, AgentFixture.Alice);

        var message = fixture.Notifier.Messages.ShouldHaveSingleItem();
        message.Kind.ShouldBe(MessageKind.System);
        message.Content.ShouldNotContain("Explorer", customMessage: "nobody leads this phase here");
    }

    [Fact]
    public async Task Researcher_starts_when_there_are_documents()
    {
        _fixture.AddDocument("Survey", "62% want warm food.");
        await SetPhaseAsync(Phase.Ground);
        Model.Script("researcher", Use(("search_documents", new { query = "food" })), Text("Found something."));

        await _fixture.TriggerAsync(AgentTriggerKind.PhaseChanged, AgentFixture.Alice);

        Model.CallsOf("researcher")[1].ToolResults.ShouldHaveSingleItem().ShouldContain("62% want warm food.");
        _fixture.Notifier.Messages[0].Content.ShouldContain("The Researcher starts with your documents.");
    }

    [Fact]
    public async Task Somebody_who_mentions_an_agent_goes_before_the_lead_of_a_new_phase()
    {
        await SetPhaseAsync(Phase.Challenge);
        var message = await _fixture.PostAsync(AgentFixture.Alice, "Ideas?", ["explorer"]);
        Model.Script("explorer", Text("Soup."));

        await _fixture.CreateRunner().RunAsync(
            [
                Trigger(AgentTriggerKind.PhaseChanged, AgentFixture.Alice),
                new AgentTrigger(
                    AgentFixture.Tenant, AgentFixture.MapId, "alice", AgentTriggerKind.Message, message.Id),
            ],
            new HashSet<string>(), Cancel);

        Model.Calls.ShouldHaveSingleItem().Speaker.ShouldBe("explorer");
    }

    [Fact]
    public async Task Facilitator_knows_who_has_the_lead_and_what_there_is()
    {
        await SetPhaseAsync(Phase.Challenge);
        Model.Script(Chooser, Choice());

        await _fixture.SayAsync(AgentFixture.Alice, "Hm.");

        var input = Model.Calls.ShouldHaveSingleItem().Input;
        input.ShouldContain("The current phase is Challenge. The Critic has the lead in it.");
        input.ShouldContain("- critic: Looks for risks, gaps and contradictions");
        input.ShouldContain("There are no documents on this map.");
    }

    [Fact]
    public async Task Explorers_work_on_several_branches_at_once_and_post_one_message()
    {
        await AddBranchesAsync("Food", "Place", "Price");
        await SetPhaseAsync(Phase.Diverge);
        Model.Script(Chooser, Text("""{"speakers":[{"agent":"explorer","task":"Ideas","branches":["n2","n4"]}]}"""));

        // Both must have started before either of them can go on, and both want the same node.
        var started = 0;
        var both = new TaskCompletionSource();
        Step start = async (call, cancel) =>
        {
            if (Interlocked.Increment(ref started) == 2)
            {
                both.SetResult();
            }

            await both.Task.WaitAsync(TimeSpan.FromSeconds(20), cancel);
            var task = call.Input.Split("Work only below this node; this is what is in it now:")[1].Split("others are working below these nodes:");
            var (parent, own, other) = task[0].Contains("Food", StringComparison.Ordinal)
                ? ("n2", "Food", "Price")
                : ("n4", "Price", "Food");
            task[1].ShouldContain(other);
            task[1].ShouldNotContain(own);
            var nodes = new[]
            {
                new { parentId = parent, label = "Same idea", type = "Idea" },
                new { parentId = parent, label = $"Only {parent}", type = "Idea" },
            };
            return await Use(("propose_nodes", new { nodes }))(call, cancel);
        };
        Model.Script("explorer", start, start, Text("One direction."), Text("Another\ndirection."));

        await _fixture.SayAsync(AgentFixture.Alice, "Lots of ideas please");

        var ghosts = (await _fixture.StateAsync()).Nodes.Values
            .Where(node => node.Status == SuggestionStatus.Proposed).ToList();
        ghosts.Select(node => node.Label).ShouldBe(["Same idea", "Only n2", "Only n4"], ignoreOrder: true);

        var message = _fixture.Notifier.Messages.ShouldHaveSingleItem();
        message.Content.ShouldMatch(@"^- \*\*Food:\*\* (One|Another) direction\.\n- \*\*Price:\*\* (One|Another) direction\.$");
        message.LinkedNodeIds.ShouldBe(ghosts.Select(node => node.Id), ignoreOrder: true);
        _fixture.Store.Runs.ShouldHaveSingleItem();
        Model.CallsOf("explorer")[0].Options.Tools.ShouldNotBeNull()
            .ShouldNotContain(tool => tool.Name == "raise_hand");
    }

    [Fact]
    public async Task Diverge_starts_on_the_branches_with_the_least_in_them()
    {
        await AddBranchesAsync("Food", "Place", "Price", "Time");
        await _fixture.AddNodeAsync("soup", "Soup", "Food");
        await SetReachAsync(AgentReach.Focused);
        await SetPhaseAsync(Phase.Diverge);
        Model.Script("explorer", Text("1"), Text("2"), Text("3"));

        await _fixture.TriggerAsync(AgentTriggerKind.PhaseChanged, AgentFixture.Alice);

        Model.Calls.Count.ShouldBe(3);
        var content = _fixture.Notifier.Messages[^1].Content;
        content.ShouldContain("Place");
        content.ShouldContain("Price");
        content.ShouldContain("Time");
        content.ShouldNotContain("Food");
    }

    [Theory]
    [InlineData(AgentReach.Thorough)]
    [InlineData(AgentReach.Deep)]
    public async Task Thorough_or_deep_starts_on_every_main_branch_and_says_how_far_to_go(AgentReach reach)
    {
        await AddBranchesAsync("Food", "Place", "Price", "Time");
        await SetReachAsync(reach);
        await SetPhaseAsync(Phase.Diverge);
        Model.Script("explorer", Text("1"), Text("2"), Text("3"), Text("4"));

        await _fixture.TriggerAsync(AgentTriggerKind.PhaseChanged, AgentFixture.Alice);

        Model.Calls.Count.ShouldBe(4);
        var limits = _fixture.Options.For(reach);
        Model.Calls.ShouldAllBe(call => call.Options.MaxOutputTokens == AgentFixture.Explorer.MaxOutputTokens * limits.OutputFactor);
        Model.Calls[0].Input.ShouldContain($"at most {limits.ProposalsPerTurn} suggestions in this turn");
        Model.Calls[0].Input.ShouldContain(reach == AgentReach.Deep ? "up to three levels deep" : "two levels deep");
        Model.Calls[0].Input.ShouldContain("Nodes that people added come first.");
    }

    private async Task SetReachAsync(AgentReach reach) =>
        await _fixture.Store.UpdateAsync(
            AgentFixture.Tenant, AgentFixture.MapId, new MapUpdate(Reach: reach), _fixture.Time.GetUtcNow(), Cancel);

    [Fact]
    public async Task One_branch_that_fails_does_not_spoil_the_others()
    {
        await AddBranchesAsync("Food", "Place");
        await SetPhaseAsync(Phase.Diverge);
        Model.Script("explorer", Fail(), Text("Fine."));
        await _fixture.TriggerAsync(AgentTriggerKind.PhaseChanged, AgentFixture.Alice);
        _fixture.Notifier.Messages[^1].Content.ShouldEndWith("Fine.");

        Model.Script("explorer", Fail(), Fail());
        await _fixture.TriggerAsync(AgentTriggerKind.PhaseChanged, AgentFixture.Alice);
        _fixture.Notifier.Messages[^1].Kind.ShouldBe(MessageKind.System);
        _fixture.Store.Runs[^1].Status.ShouldBe(RunStatus.Failed);
    }

    [Fact]
    public async Task People_hear_about_suggestions_that_came_too_late()
    {
        await _fixture.AddNodeAsync("a", "Food");
        Model.Script(
            "critic",
            async (call, cancel) =>
            {
                await _fixture.ApplyAsync(AgentFixture.Bob, new DeleteNodePayload("a"));
                return await Use(("propose_nodes", new
                {
                    nodes = new[] { new { parentId = "n2", label = "Too salty", type = "Risk" } },
                }))(call, cancel);
            },
            Text("Salt worries me."));

        await _fixture.SayAsync(AgentFixture.Alice, "Risks?", "critic");

        var messages = _fixture.Notifier.Messages;
        messages.Select(message => message.Kind).ShouldBe([MessageKind.Message, MessageKind.System]);
        messages[1].Content.ShouldBe(
            "1 suggestion of the Critic was dropped, because the node is no longer on the map.");
    }

    [Fact]
    public async Task Builder_answers_with_the_outcome_and_without_ghosts()
    {
        await _fixture.AddNodeAsync("a", "Food");
        Model.Script("explorer", Propose("Ghost idea"), Text("Done."));
        await _fixture.SayAsync(AgentFixture.Alice, "Ideas?", "explorer");
        await _fixture.ApplyAsync(AgentFixture.Alice, new UpdateOutcomePayload("Our summary"));
        Model.Script("builder", Use(("update_outcome", new
        {
            nextSteps = new[] { new { text = "Call the cook", nodeId = "n3" } },
        })), Text());

        await _fixture.SayAsync(AgentFixture.Alice, "Write it down", "builder");

        var input = Model.CallsOf("builder")[0].Input;
        input.ShouldContain("Summary (by a person, keep it): Our summary");
        input.ShouldNotContain("Ghost idea (suggested");
        _fixture.Notifier.Messages[^1].Content.ShouldBe("I have updated the outcome.");
        (await _fixture.StateAsync()).Outcome.NextSteps.ShouldHaveSingleItem().NodeId.ShouldBe("a");
    }

    [Fact]
    public async Task Facilitator_sums_up_after_ten_messages()
    {
        await TalkAsync(AgentFixture.Bob, 8);
        Model.Script("explorer", Text("My answer"));
        Model.Script(Recap, Text("- We talked about lunch."));

        // The question and the answer are the ninth and the tenth message.
        await _fixture.SayAsync(AgentFixture.Alice, "Ideas?", "explorer");

        var recap = _fixture.Notifier.Messages[^1];
        (recap.Kind, recap.Author.Id, recap.Content)
            .ShouldBe((MessageKind.Summary, "facilitator", "- We talked about lunch."));
        var call = Model.CallsOf(Recap).ShouldHaveSingleItem();
        call.Deployment.ShouldBe("fast-model");
        call.Input.ShouldContain("My answer");

        // The next one has to wait for ten new messages.
        Model.Script("explorer", Text("Another answer"));
        await _fixture.SayAsync(AgentFixture.Alice, "More?", "explorer");
        Model.CallsOf(Recap).Count.ShouldBe(1);
    }

    [Fact]
    public async Task People_who_only_talk_to_each_other_get_a_recap_too()
    {
        await TalkAsync(AgentFixture.Alice, 9);
        Model.Script(Recap, Text("- Lunch."));

        await _fixture.SayAsync(AgentFixture.Alice, "@Bob right?", "bob");

        _fixture.Notifier.Messages.ShouldHaveSingleItem().Kind.ShouldBe(MessageKind.Summary);
    }

    [Fact]
    public async Task Somebody_who_comes_back_gets_a_recap_of_what_they_missed()
    {
        await TalkAsync(AgentFixture.Alice, 2);
        await TalkAsync(AgentFixture.Bob, 5);
        Model.Script(Recap, Text("- Bob wants soup."));

        await _fixture.TriggerAsync(AgentTriggerKind.PersonJoined, AgentFixture.Bob);
        Model.Calls.ShouldBeEmpty("Bob wrote the last messages himself, so this is a reload of the page");

        await _fixture.TriggerAsync(AgentTriggerKind.PersonJoined, AgentFixture.Victor);
        Model.Calls.ShouldBeEmpty("viewers do not start agents");

        await _fixture.TriggerAsync(AgentTriggerKind.PersonJoined, AgentFixture.Alice);
        _fixture.Notifier.Messages.ShouldHaveSingleItem().Kind.ShouldBe(MessageKind.Summary);
        _fixture.Store.Usage.ShouldHaveSingleItem().UserId.ShouldBe("alice");

        await _fixture.TriggerAsync(AgentTriggerKind.PersonJoined, AgentFixture.Alice);
        Model.Calls.Count.ShouldBe(1, "there is nothing new since the recap");
    }

    [Fact]
    public async Task Recap_that_fails_bothers_nobody()
    {
        await TalkAsync(AgentFixture.Bob, 6);
        Model.Script(Recap, Fail());

        await _fixture.TriggerAsync(AgentTriggerKind.PersonJoined, AgentFixture.Alice);

        _fixture.Notifier.Events.ShouldBeEmpty();
        _fixture.Store.Runs.ShouldHaveSingleItem().Status.ShouldBe(RunStatus.Failed);
    }

    [Fact]
    public async Task No_recap_without_the_Facilitator()
    {
        using var fixture = new AgentFixture("explorer");
        for (var i = 0; i < 12; i++)
        {
            await fixture.PostAsync(AgentFixture.Bob, $"Message {i}");
        }

        await fixture.TriggerAsync(AgentTriggerKind.PersonJoined, AgentFixture.Alice);

        fixture.Model.Calls.ShouldBeEmpty();
    }

    private static Step Propose(string label) => Use(("propose_nodes", new
    {
        nodes = new[] { new { parentId = "n1", label, type = "Idea" } },
    }));

    private static AgentTrigger Trigger(AgentTriggerKind kind, Actor person) =>
        new(AgentFixture.Tenant, AgentFixture.MapId, person.Id, kind);

    private Task<AppliedOperation> SetPhaseAsync(Phase phase) =>
        _fixture.ApplyAsync(AgentFixture.Alice, new SetPhasePayload(phase));

    private async Task AddBranchesAsync(params string[] labels)
    {
        foreach (var label in labels)
        {
            await _fixture.AddNodeAsync(label, label);
        }
    }

    private async Task TalkAsync(Actor person, int count)
    {
        for (var i = 0; i < count; i++)
        {
            await _fixture.PostAsync(person, $"Message {i}");
        }
    }
}
