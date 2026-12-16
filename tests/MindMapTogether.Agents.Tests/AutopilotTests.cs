using Microsoft.Extensions.AI;
using MindMapTogether.Agents.Orchestration;
using MindMapTogether.Application;
using MindMapTogether.Application.Live;
using MindMapTogether.Application.Security;
using MindMapTogether.Domain.Chat;
using MindMapTogether.Domain.Maps;
using MindMapTogether.Domain.Operations;
using MindMapTogether.Domain.Runs;
using static MindMapTogether.Agents.Tests.FakeChatModel;
using ChatMessage = MindMapTogether.Domain.Chat.ChatMessage;
using CheckpointData = MindMapTogether.Domain.Chat.Checkpoint;

namespace MindMapTogether.Agents.Tests;

/// <summary>"Let the team work": what the team does, and above all when it stops.</summary>
public sealed class AutopilotTests : IDisposable
{
    /// <summary>What every call of the fake model costs, with the light model.</summary>
    private const decimal PerCall = 0.00001794m;

    private static readonly Person Alice = new(AgentFixture.Alice);
    private static readonly Person Bob = new(AgentFixture.Bob);
    private static readonly Person Victor = new(AgentFixture.Victor);

    private readonly AgentFixture _fixture = new();
    private AgentDispatcher _dispatcher = null!;
    private AutopilotService _service = null!;

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    private FakeChatModel Model => _fixture.Model;

    private AgentRun Stored => _fixture.Store.Runs.Single(run => run.Mode == RunMode.Autopilot);

    private IReadOnlyList<ChatMessage> Endings =>
        [.. _fixture.Notifier.Messages.Where(message => message.Kind == MessageKind.Checkpoint)];

    public void Dispose() => _fixture.Dispose();

    [Fact]
    public async Task Team_works_for_the_rounds_that_were_asked_and_reports_once()
    {
        Model.Script(Planner, Plan(("explorer", "Ideas for winter")), Plan(("critic", "What can go wrong?")));
        Model.Script("explorer", Propose("Soup day", "Curry day"), Text("Two warm ideas."));
        Model.Script("critic", Propose(NodeType.Risk, "No kitchen"), Text("The kitchen is the risk."));
        Model.Script(FakeChatModel.Checkpoint, Ending("Warm food is the direction."));

        await RunAsync(new NewRun(2, 1m, Goal: " Think of winter "));

        var run = Stored;
        (run.Status, run.EndReason, run.RoundsCompleted, run.Goal, run.StartedBy)
            .ShouldBe((RunStatus.Completed, RunEndReason.RoundsDone, 2, "Think of winter", "alice"));
        run.Counts.ShouldBe(new RunCounts(3, 0, 1, 0));
        run.Rounds.ShouldNotBeNull()
            .SelectMany(round => round.Turns.Select(turn => (round.Number, turn.Agent, turn.Text, turn.Suggestions)))
            .ShouldBe([(1, "explorer", "Two warm ideas.", 2), (2, "critic", "The kitchen is the risk.", 1)]);
        run.CostSoFar.ShouldBe(_fixture.Store.Usage.Sum(usage => usage.EstimatedCost ?? 0));
        _fixture.Store.Usage.ShouldAllBe(usage => usage.RunId == run.Id && usage.UserId == "alice");

        // One message at the start, one at the end and nothing in between.
        _fixture.Notifier.Messages.Count.ShouldBe(2);
        _fixture.Notifier.Messages[0].Content.ShouldBe(
            "Alice let the team work: at most 2 rounds, for at most €1.00. Focus: Think of winter");
        _fixture.Notifier.Deltas.ShouldBeEmpty();
        var ending = Endings.ShouldHaveSingleItem();
        (ending.Author.Id, ending.Content, ending.RunId)
            .ShouldBe(("facilitator", "Warm food is the direction.", run.Id));
        ending.Checkpoint.ShouldBe(new CheckpointData(
            RunStatus.Completed, RunEndReason.RoundsDone, 2, run.Counts!, run.CostSoFar, "EUR"));

        (await _fixture.StateAsync()).Nodes.Values.Where(node => node.Id != AgentFixture.Root)
            .ShouldAllBe(node => node.Status == SuggestionStatus.Proposed && node.RunId == run.Id);
        _fixture.Notifier.Team[^1].Activity.ShouldBe(TeamActivity.Idle);
        _fixture.Notifier.Runs[0].Status.ShouldBe(RunStatus.Running);
        _fixture.Notifier.Runs[^1].Status.ShouldBe(RunStatus.Completed);
    }

    [Fact]
    public async Task Agents_know_that_nobody_is_there_and_what_was_done_before()
    {
        Model.Script(Planner, Plan(("explorer", "Ideas")), Plan(("critic", "Doubts"), ("explorer", "Better ideas")));
        Model.Script("explorer", Propose("Soup day"), Text("Soup is warm."), Propose("Cold soup"), Text("Also cold."));
        Model.Script("critic", Propose(NodeType.Risk, "Spills"), Text("It spills."));
        Model.Script(FakeChatModel.Checkpoint, Ending("Ready."));

        await RunAsync(new NewRun(2, 1m, Goal: "Think of winter"));

        var first = Model.CallsOf("explorer")[0];
        first.Input.ShouldContain("Nobody is reading along");
        first.Input.ShouldContain("Think of winter");
        first.Options.Tools.ShouldNotBeNull().Select(tool => tool.Name).ShouldNotContain("raise_hand");
        Model.CallsOf(Planner)[1].Input.ShouldContain("Round 1, Explorer (1 suggestions): Soup is warm.");

        // Who comes later in a round sees what the first one said.
        Model.CallsOf("explorer")[2].Input.ShouldContain("It spills.");
        Model.CallsOf(Planner)[0].Input.ShouldNotContain("- facilitator:");
    }

    [Fact]
    public async Task Facilitator_can_find_that_it_is_enough()
    {
        Model.Script(Planner, Plan(("explorer", "Ideas")), Enough("More ideas would repeat these."));
        Model.Script("explorer", Propose("Soup day"), Text("Soup."));
        Model.Script(FakeChatModel.Checkpoint, Ending("Soup it is."));

        await RunAsync(new NewRun(5, 1m));

        (Stored.Status, Stored.EndReason, Stored.RoundsCompleted)
            .ShouldBe((RunStatus.Completed, RunEndReason.Enough, 1));
    }

    [Fact]
    public async Task Team_stops_when_a_round_brings_nothing_new()
    {
        Model.Script(Planner, Plan(("explorer", "Ideas")));
        Model.Script("explorer", Text("Nothing to add."));

        await RunAsync(new NewRun(3, 1m));

        Stored.EndReason.ShouldBe(RunEndReason.NothingNew);

        // There is nothing to write about, so no model is used for it.
        Model.CallsOf(FakeChatModel.Checkpoint).ShouldBeEmpty();
        Endings.ShouldHaveSingleItem().Content.ShouldBe("The team found nothing new to suggest.");
    }

    [Fact]
    public async Task Team_stops_when_there_is_enough_to_review()
    {
        _fixture.Options.Thorough.SuggestionsPerRun = 2;
        Model.Script(Planner, Plan(("explorer", "Ideas")));
        Model.Script("explorer", Propose("A", "B", "C"), Text("Three."));
        Model.Script(FakeChatModel.Checkpoint, Ending("Look."));

        await RunAsync(new NewRun(3, 1m));

        (Stored.EndReason, Stored.Counts).ShouldBe((RunEndReason.ManySuggestions, new RunCounts(2, 0, 0, 0)));
        Model.CallsOf("explorer")[1].ToolResults.ShouldHaveSingleItem().ShouldContain("suggested enough in this run");
    }

    [Fact]
    public async Task Budget_of_the_run_stops_the_team_between_two_calls()
    {
        // There is money for two calls.
        await _fixture.ChooseModelsAsync(new AgentModelChoice("explorer", "fast-model", ThinkingLevel.Low));
        Model.Script(Planner, Plan(("explorer", "Ideas"), ("critic", "Doubts")));
        Model.Script("explorer", Propose("Soup day"));

        await RunAsync(new NewRun(3, 1.5m * PerCall));

        (Stored.Status, Stored.EndReason, Stored.RoundsCompleted)
            .ShouldBe((RunStatus.BudgetReached, RunEndReason.BudgetReached, 0));
        Stored.Counts.ShouldNotBeNull().Nodes.ShouldBe(1);
        Stored.CostSoFar.ShouldBe(2 * PerCall);
        Model.Calls.Count.ShouldBe(2);
        Endings.ShouldHaveSingleItem().Content.ShouldBe(
            "The agents have stopped, because the budget of this run is used up. What was done until then is on the map.");
    }

    [Fact]
    public async Task Budget_of_the_map_stops_the_team_too()
    {
        Model.Script(Planner, Plan(("explorer", "Ideas")));
        Model.Script("explorer", Propose("Soup day"), async (call, cancel) =>
        {
            await _fixture.SpendAsync(10m, "bob");
            return await Text("Soup.")(call, cancel);
        });

        await RunAsync(new NewRun(3, 1m));

        Stored.EndReason.ShouldBe(RunEndReason.BudgetReached);
        Endings.ShouldHaveSingleItem().Content.ShouldContain("this map has used its budget of €10.00");
    }

    [Fact]
    public async Task Anybody_who_can_edit_can_stop_it_at_once()
    {
        Model.Script(Planner, Plan(("explorer", "Ideas")));
        Model.Script("explorer", Propose("Soup day"), WaitForever);
        await StartAsync();
        (await _service.StartAsync(Alice, AgentFixture.MapId, new NewRun(3, 1m), Cancel))
            .Status.ShouldBe(ServiceStatus.Ok);
        await UntilAsync(() => Model.CallsOf("explorer").Count == 2);

        (await _service.StopAsync(Victor, AgentFixture.MapId, Cancel)).Status.ShouldBe(ServiceStatus.Forbidden);
        (await _service.StopAsync(Bob, AgentFixture.MapId, Cancel)).Status.ShouldBe(ServiceStatus.Ok);
        await UntilAsync(() => Endings.Count == 1);

        (Stored.Status, Stored.EndReason, Stored.Counts!.Nodes)
            .ShouldBe((RunStatus.Stopped, RunEndReason.StoppedByPerson, 1));
        Endings[0].Content.ShouldBe("Bob stopped the team. What was done until then is on the map.");
        await UntilAsync(() => _dispatcher.FindTeam(AgentFixture.Tenant, AgentFixture.MapId) is null);
        (await _service.StopAsync(Bob, AgentFixture.MapId, Cancel)).Status.ShouldBe(ServiceStatus.Invalid);
    }

    [Fact]
    public async Task Person_gets_an_answer_between_two_rounds()
    {
        var hasAsked = new TaskCompletionSource();
        Model.Script(Planner, Plan(("explorer", "Ideas")), Plan(("critic", "Doubts")));
        Model.Script("explorer", Propose("Soup day"), async (call, cancel) =>
        {
            await hasAsked.Task.WaitAsync(cancel);
            return await Text("Soup.")(call, cancel);
        });
        Model.Script("structurer", Text("Yes, I can."));
        Model.Script("critic", Propose(NodeType.Risk, "Spills"), Text("It spills."));
        Model.Script(FakeChatModel.Checkpoint, Ending("Ready."));
        await StartAsync();
        await _service.StartAsync(Alice, AgentFixture.MapId, new NewRun(2, 1m), Cancel);
        await UntilAsync(() => Model.CallsOf("explorer").Count == 2);

        var message = await _fixture.PostAsync(AgentFixture.Bob, "Can you group them?", ["structurer"]);
        Enqueue(AgentTriggerKind.Message, message.Id);

        // What the team takes care of itself does not get a round of its own.
        Enqueue(AgentTriggerKind.SuggestionReviewed);
        hasAsked.SetResult();
        await UntilAsync(() => Endings.Count == 1);

        Model.Calls.Select(call => call.Speaker).Distinct()
            .ShouldBe([Planner, "explorer", "structurer", "critic", FakeChatModel.Checkpoint]);
        Stored.RoundsCompleted.ShouldBe(2);

        // The answer is not part of the run, and counts for the person who asked.
        _fixture.Store.Usage.Where(usage => usage.Agent == "structurer")
            .ShouldAllBe(usage => usage.UserId == "bob" && usage.RunId != Stored.Id);

        void Enqueue(AgentTriggerKind kind, string? messageId = null) => _dispatcher.Enqueue(
            new AgentTrigger(AgentFixture.Tenant, AgentFixture.MapId, "bob", kind, messageId));
    }

    [Fact]
    public async Task New_ideas_are_accepted_when_the_person_chose_that()
    {
        Model.Script(Planner, Plan(("explorer", "Ideas")));
        Model.Script("explorer", Propose(NodeType.Action, "Buy pans"), Propose("Soup day"), Text("Soup."));
        Model.Script(FakeChatModel.Checkpoint, Ending("Ready."));

        await RunAsync(new NewRun(1, 1m, AcceptancePolicy.AutoAcceptLowRisk));

        var nodes = (await _fixture.StateAsync()).Nodes.Values;
        nodes.Single(node => node.Label == "Soup day").Status.ShouldBe(SuggestionStatus.Accepted);
        nodes.Single(node => node.Label == "Buy pans").Status.ShouldBe(SuggestionStatus.Proposed);
        Stored.Counts.ShouldBe(new RunCounts(2, 0, 0, 1));
        Model.CallsOf(FakeChatModel.Checkpoint)[0].Input.ShouldContain("accepted automatically: 1");
    }

    [Fact]
    public async Task Team_stays_within_the_branch()
    {
        await _fixture.AddNodeAsync("in", "Winter");
        await _fixture.AddNodeAsync("below", "Warm food", "in");
        await _fixture.AddNodeAsync("out", "Summer");
        Model.Script(Planner, Plan(("structurer", "Tidy up")));
        Model.Script(
            "structurer",
            (call, cancel) => Use(
                ("set_priority", new
                {
                    priorities = new[]
                    {
                        new { nodeId = Alias(call, "Warm food"), priority = "High" },
                        new { nodeId = Alias(call, "Summer"), priority = "High" },
                    },
                }),
                ("propose_move", new
                {
                    moves = new[]
                    {
                        new { nodeId = Alias(call, "Warm food"), newParentId = Alias(call, "Summer") },
                        new { nodeId = Alias(call, "Winter"), newParentId = Alias(call, "Summer") },
                    },
                }))(call, cancel),
            Text("Ready."));
        Model.Script(FakeChatModel.Checkpoint, Ending("Ready."));

        await RunAsync(new NewRun(1, 1m, FocusNodeId: "in"));

        (await _fixture.StateAsync()).ProposedChanges.Values.ShouldHaveSingleItem()
            .Payload.ShouldBe(new SetPriorityPayload("below", Priority.High));
        Stored.Counts.ShouldBe(new RunCounts(0, 1, 0, 0));
        Model.CallsOf(Planner)[0].Input.ShouldContain("may only work on this node");
        _fixture.Notifier.Messages[0].Content.ShouldContain("on “Winter”: 1 round");
    }

    [Fact]
    public async Task Next_phase_is_suggested_when_this_one_is_finished()
    {
        Model.Script(Planner, Plan(("explorer", "Ideas")));
        Model.Script("explorer", Propose("Soup day"), Text("Soup."));
        Model.Script(FakeChatModel.Checkpoint, Ending("There is enough for now.", isPhaseFinished: true));

        await RunAsync(new NewRun(1, 1m));

        var change = (await _fixture.StateAsync()).ProposedChanges.Values.ShouldHaveSingleItem();
        change.Payload.ShouldBe(new SetPhasePayload(Phase.Diverge));
        change.CreatedBy.Id.ShouldBe("facilitator");
        Stored.Counts.ShouldBe(new RunCounts(1, 0, 0, 0));
    }

    [Fact]
    public async Task One_agent_that_fails_does_not_stop_the_team()
    {
        Model.Script(Planner, Plan(("critic", "Doubts"), ("explorer", "Ideas")));
        Model.Script("critic", Fail());
        Model.Script("explorer", Propose("Soup day"), Text("Soup."));
        Model.Script(FakeChatModel.Checkpoint, Fail());

        await RunAsync(new NewRun(1, 1m));

        Stored.EndReason.ShouldBe(RunEndReason.RoundsDone);
        Stored.Rounds![0].Turns[0].Text.ShouldBe("The Critic could not finish its part.");

        // Also when the last text fails, people hear that the team is ready.
        Endings.ShouldHaveSingleItem().Content.ShouldBe(
            "The team is ready. What was done until then is on the map.");
    }

    [Fact]
    public async Task Run_fails_when_nobody_could_work()
    {
        Model.Script(Planner, Plan(("explorer", "Ideas")));
        Model.Script("explorer", Fail());

        await RunAsync(new NewRun(3, 1m));

        (Stored.Status, Stored.EndReason).ShouldBe((RunStatus.Failed, RunEndReason.Failed));
        Endings.ShouldHaveSingleItem().Content.ShouldContain("Something went wrong");
    }

    [Fact]
    public async Task App_that_stops_closes_the_run()
    {
        Model.Script(Planner, Plan(("explorer", "Ideas")));
        Model.Script("explorer", WaitForever);
        await StartAsync();
        await _service.StartAsync(Alice, AgentFixture.MapId, new NewRun(3, 1m), Cancel);
        await UntilAsync(() => Model.CallsOf("explorer").Count == 1);

        await _dispatcher.StopAsync(Cancel);

        (Stored.Status, Stored.EndReason).ShouldBe((RunStatus.Stopped, RunEndReason.Interrupted));
        Endings.ShouldHaveSingleItem().Content.ShouldContain("The app was restarted");
    }

    [Fact]
    public async Task Run_of_an_app_that_crashed_is_closed_when_somebody_looks()
    {
        _fixture.Store.Save(new AgentRun(
            "lost", AgentFixture.Tenant, AgentFixture.MapId, RunMode.Autopilot, 3, 1, 1m, 0.1m,
            AcceptancePolicy.ReviewAtCheckpoint, null, RunStatus.Running, "alice", _fixture.Time.GetUtcNow(), null,
            Counts: new RunCounts(2, 0, 0, 0)));
        await StartAsync();

        (await _service.FindCurrentAsync(AgentFixture.Tenant, AgentFixture.MapId, Cancel)).ShouldBeNull();

        (Stored.Status, Stored.EndReason).ShouldBe((RunStatus.Stopped, RunEndReason.Interrupted));
        var runs = (await _service.ListAsync(Victor, AgentFixture.MapId, Cancel)).Value.ShouldNotBeNull();
        runs.ShouldHaveSingleItem().EndReason.ShouldBe(RunEndReason.Interrupted);
        Endings.ShouldHaveSingleItem();
    }

    [Fact]
    public async Task Only_people_who_can_edit_start_one_and_only_one_at_a_time()
    {
        Model.Script(Planner, WaitForever);
        await StartAsync();

        (await TryStartAsync(Victor)).ShouldBe(ServiceStatus.Forbidden);
        (await TryStartAsync(new Person(new Actor(ActorKind.Human, "stranger", "S")))).ShouldBe(ServiceStatus.NotFound);
        (await TryStartAsync(Bob)).ShouldBe(ServiceStatus.Ok);
        (await TryStartAsync(Alice)).ShouldBe(ServiceStatus.Invalid);

        // The map with the same id in another tenant has nothing to do with it.
        var elsewhere = Alice with { TenantId = AgentFixture.OtherTenant };
        _dispatcher.FindTeam(AgentFixture.OtherTenant, AgentFixture.MapId).ShouldBeNull();
        (await _service.StopAsync(elsewhere, AgentFixture.MapId, Cancel)).Status.ShouldBe(ServiceStatus.Invalid);
        (await _service.ListAsync(elsewhere, AgentFixture.MapId, Cancel)).Value.ShouldNotBeNull().ShouldBeEmpty();

        async Task<ServiceStatus> TryStartAsync(Person person) =>
            (await _service.StartAsync(person, AgentFixture.MapId, new NewRun(1, 1m), Cancel)).Status;
    }

    [Fact]
    public async Task Request_is_checked()
    {
        await AddGhostAsync();
        await StartAsync();

        NewRun[] invalid =
        [
            new(0, 1m), new(6, 1m), new(3, 0m), new(3, 1.01m), new(3, 1m, (AcceptancePolicy)9),
            new(3, 1m, FocusNodeId: "unknown"), new(3, 1m, FocusNodeId: "ghost"), new(3, 1m, Goal: new string('x', 501)),
        ];
        foreach (var request in invalid)
        {
            (await _service.StartAsync(Alice, AgentFixture.MapId, request, Cancel))
                .Status.ShouldBe(ServiceStatus.Invalid, request.ToString());
        }

        await _fixture.SpendAsync(10m, "bob");
        (await _service.StartAsync(Alice, AgentFixture.MapId, new NewRun(3, 1m), Cancel))
            .Error.ShouldNotBeNull().ShouldContain("used its budget");
        _fixture.Store.Runs.ShouldBeEmpty();
    }

    [Fact]
    public async Task Estimate_grows_with_the_rounds_and_the_internet()
    {
        await StartAsync();
        var one = await EstimateAsync(1);
        var three = await EstimateAsync(3);
        await _fixture.SwitchInternetAsync(true);
        var online = await EstimateAsync(3);

        one.Low.ShouldBeGreaterThan(0);
        one.High.ShouldBeGreaterThan(one.Low);
        three.Low.ShouldBeGreaterThan(one.Low);
        (online.High - three.High).ShouldBe(3 * 4 * 0.01276m, tolerance: 0.0002m);
        (await _service.EstimateAsync(Alice, AgentFixture.MapId, 6, Cancel)).Status.ShouldBe(ServiceStatus.Invalid);

        async Task<RunEstimate> EstimateAsync(int rounds) =>
            (await _service.EstimateAsync(Victor, AgentFixture.MapId, rounds, Cancel)).Value.ShouldNotBeNull();
    }

    private static Step Propose(params string[] labels) => Propose(NodeType.Idea, labels);

    private static Step Propose(NodeType type, params string[] labels) => Use(("propose_nodes", new
    {
        nodes = labels.Select(label => new { parentId = "n1", label, type = type.ToString() }).ToArray(),
    }));

    private static async Task<IReadOnlyList<AIContent>> WaitForever(ModelCall call, CancellationToken cancellationToken)
    {
        await Task.Delay(Timeout.Infinite, cancellationToken);
        return [];
    }

    /// <summary>The short id of a node in the outline that the model got.</summary>
    private static string Alias(ModelCall call, string label) => call.Input.Split('\n')
        .First(line => line.Contains($"] {label}", StringComparison.Ordinal))
        .Split("- ")[^1].Split(' ')[0];

    private Task<AppliedOperation> AddGhostAsync() =>
        _fixture.ApplyAsync(AgentFixture.Explorer.Actor, new AddNodePayload("ghost", AgentFixture.Root, "Ghost"));

    private async Task StartAsync()
    {
        _dispatcher = await _fixture.StartDispatcherAsync();
        _service = _fixture.CreateService(_dispatcher);
    }

    /// <summary>Lets the team work until it has told people about the result.</summary>
    private async Task RunAsync(NewRun request)
    {
        await StartAsync();
        var started = await _service.StartAsync(Alice, AgentFixture.MapId, request, Cancel);
        started.Error.ShouldBeNull();
        await UntilAsync(() => Endings.Count > 0
            && _dispatcher.FindTeam(AgentFixture.Tenant, AgentFixture.MapId) is null);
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

    private sealed record Person(Actor Actor) : ICurrentUser
    {
        public string TenantId { get; init; } = AgentFixture.Tenant;

        public string UserId => Actor.Id;

        public string DisplayName => Actor.DisplayName;
    }
}
