using System.Collections.Concurrent;
using System.Diagnostics;
using MindMapTogether.Agents.Orchestration;
using MindMapTogether.Domain.Maps;
using MindMapTogether.Domain.Operations;
using MindMapTogether.Domain.Runs;
using static MindMapTogether.Agents.Tests.FakeChatModel;

namespace MindMapTogether.Agents.Tests;

/// <summary>The outcome that is kept up to date in the background.</summary>
public sealed class OutcomeKeeperTests : IDisposable
{
    private readonly AgentFixture _fixture = new();

    private FakeChatModel Model => _fixture.Model;

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    public void Dispose() => _fixture.Dispose();

    [Fact]
    public async Task Change_on_the_map_updates_the_outcome_without_a_word_in_the_chat()
    {
        Model.Script("builder", Write("So far: soup."));
        var keeper = await _fixture.StartOutcomeKeeperAsync();

        keeper.OperationApplied(await _fixture.AddNodeAsync("a", "Soup day", body: "Every Monday."));

        await UntilAsync(() => _fixture.Store.Runs.Any(run => run.Status == RunStatus.Completed));
        (await _fixture.StateAsync()).Outcome.Summary.ShouldBe("So far: soup.");
        _fixture.Notifier.Operations.ShouldHaveSingleItem();
        _fixture.Notifier.Messages.ShouldBeEmpty();
        _fixture.Notifier.Deltas.ShouldBeEmpty();

        var run = _fixture.Store.Runs.ShouldHaveSingleItem();
        (run.Mode, run.StartedBy).ShouldBe((RunMode.Background, "alice"));
        var call = Model.Calls.ShouldHaveSingleItem("the model is not asked to comment on its own work");
        call.Deployment.ShouldBe("fast-model");
        call.Input.ShouldContain("Soup day (added by Alice): Every Monday.");
        call.Options.Tools.ShouldNotBeNull().ShouldHaveSingleItem().Name.ShouldBe("update_outcome");
        _fixture.Store.Usage.ShouldHaveSingleItem().Agent.ShouldBe("builder");
    }

    [Fact]
    public async Task In_Shape_the_Builder_uses_its_own_model()
    {
        await _fixture.AddNodeAsync("a", "Soup");
        await _fixture.ApplyAsync(AgentFixture.Alice, new SetPhasePayload(Phase.Shape));
        Model.Script("builder", Text("Nothing"));

        (await _fixture.CreateOutcomeWriter().WriteAsync(AgentFixture.Tenant, AgentFixture.MapId, "alice", Cancel))
            .ShouldBeTrue();

        Model.Calls.ShouldHaveSingleItem().Deployment.ShouldBe("reasoning-model");
        _fixture.Store.Runs.ShouldHaveSingleItem().Status.ShouldBe(RunStatus.Completed);
    }

    [Fact]
    public async Task Traces_name_the_agent_in_the_way_that_Foundry_looks_for()
    {
        var spans = new ConcurrentQueue<Activity>();
        using var listener = new ActivityListener
        {
            ShouldListenTo = source => source.Name == AgentTelemetry.SourceName,
            Sample = (ref _) => ActivitySamplingResult.AllDataAndRecorded,
            ActivityStopped = spans.Enqueue,
        };
        ActivitySource.AddActivityListener(listener);
        await _fixture.AddNodeAsync("a", "Soup");
        Model.Script("builder", Text("Nothing"));

        await _fixture.CreateOutcomeWriter().WriteAsync(AgentFixture.Tenant, AgentFixture.MapId, "alice", Cancel);

        // Other tests run at the same time, so look at this run only.
        var runId = _fixture.Store.Runs.ShouldHaveSingleItem().Id;
        var span = spans.Single(item => (string?)item.GetTagItem("runId") == runId
            && (string?)item.GetTagItem("gen_ai.operation.name") == "invoke_agent");
        span.OperationName.ShouldBe("invoke_agent Builder(builder)");
        span.GetTagItem("gen_ai.agent.id").ShouldBe("builder");
    }

    [Fact]
    public async Task Changes_shortly_after_each_other_give_one_update()
    {
        _fixture.Options.Outcome.Pause = TimeSpan.FromMilliseconds(500);
        Model.Script("builder", Write("Both"));
        var keeper = await _fixture.StartOutcomeKeeperAsync();

        keeper.OperationApplied(await _fixture.AddNodeAsync("a", "First"));
        keeper.OperationApplied(await _fixture.AddNodeAsync("b", "Second"));

        await UntilAsync(() => _fixture.Notifier.Operations.Count == 1);
        await Task.Delay(800, Cancel);
        Model.Calls.ShouldHaveSingleItem().Input.ShouldContain("Second");
    }

    [Fact]
    public async Task People_who_never_stop_do_not_hold_up_the_update()
    {
        _fixture.Options.Outcome.Pause = TimeSpan.FromMinutes(5);
        _fixture.Options.Outcome.MaxWait = TimeSpan.FromMilliseconds(300);
        Model.Script("builder", Write("In between"));
        var keeper = await _fixture.StartOutcomeKeeperAsync();

        keeper.OperationApplied(await _fixture.AddNodeAsync("a", "First"));

        await UntilAsync(() => _fixture.Notifier.Operations.Count == 1);
    }

    [Fact]
    public async Task Change_during_an_update_gets_its_own_update_but_not_too_soon()
    {
        _fixture.Options.Outcome.MinInterval = TimeSpan.FromMilliseconds(700);
        var isWriting = new TaskCompletionSource();
        var mayFinish = new TaskCompletionSource();
        Model.Script(
            "builder",
            async (call, cancel) =>
            {
                isWriting.SetResult();
                await mayFinish.Task.WaitAsync(cancel);
                return await Write("One")(call, cancel);
            },
            Write("Two"));
        var keeper = await _fixture.StartOutcomeKeeperAsync();

        keeper.OperationApplied(await _fixture.AddNodeAsync("a", "First"));
        await isWriting.Task.WaitAsync(TimeSpan.FromSeconds(20), Cancel);
        keeper.OperationApplied(await _fixture.AddNodeAsync("b", "Second"));
        mayFinish.SetResult();

        await UntilAsync(() => _fixture.Notifier.Operations.Count == 1);
        await Task.Delay(300, Cancel);
        Model.Calls.Count.ShouldBe(1, "the last update was less than the minimum interval ago");
        await UntilAsync(() => _fixture.Notifier.Operations.Count == 2);
        Model.Calls[1].Input.ShouldContain("Second");
    }

    [Fact]
    public async Task What_a_person_writes_during_an_update_wins()
    {
        await _fixture.AddNodeAsync("a", "Soup");
        Model.Script("builder", async (call, cancel) =>
        {
            await _fixture.ApplyAsync(AgentFixture.Bob, new UpdateOutcomePayload("By Bob"));
            await _fixture.ApplyAsync(
                AgentFixture.Bob, new SetOutcomeItemPayload(OutcomeSection.Decisions, "1", "Start in May"));
            return await Use(("update_outcome", new
            {
                summary = "By the Builder",
                decisions = new[] { new { text = "Start in June" } },
            }))(call, cancel);
        });

        await _fixture.CreateOutcomeWriter().WriteAsync(AgentFixture.Tenant, AgentFixture.MapId, "alice", Cancel);

        var outcome = (await _fixture.StateAsync()).Outcome;
        outcome.Summary.ShouldBe("By Bob");
        outcome.Decisions.Select(item => item.Text).ShouldBe(["Start in June", "Start in May"]);
    }

    [Fact]
    public async Task Failure_stays_in_the_background_and_the_next_change_tries_again()
    {
        Model.Script("builder", Fail(), Write("Better"));
        var keeper = await _fixture.StartOutcomeKeeperAsync();

        keeper.OperationApplied(await _fixture.AddNodeAsync("a", "First"));
        await UntilAsync(() => _fixture.Store.Runs.Any(run => run.Status == RunStatus.Failed));
        _fixture.Notifier.Events.ShouldBeEmpty();

        keeper.OperationApplied(await _fixture.AddNodeAsync("b", "Second"));
        await UntilAsync(() => _fixture.Notifier.Operations.Count == 1);
    }

    [Fact]
    public async Task Map_with_little_on_it_or_without_the_Builder_costs_nothing()
    {
        _fixture.Options.Outcome.MinNodes = 2;
        await _fixture.AddNodeAsync("a", "First");
        (await _fixture.CreateOutcomeWriter().WriteAsync(AgentFixture.Tenant, AgentFixture.MapId, "alice", Cancel))
            .ShouldBeFalse();

        using var without = new AgentFixture("facilitator");
        await without.AddNodeAsync("a", "First");
        (await without.CreateOutcomeWriter().WriteAsync(AgentFixture.Tenant, AgentFixture.MapId, "alice", Cancel))
            .ShouldBeFalse();

        _fixture.Store.Runs.ShouldBeEmpty();
        without.Store.Runs.ShouldBeEmpty();
    }

    [Fact]
    public async Task Only_changes_to_what_people_agreed_on_matter()
    {
        var added = await _fixture.AddNodeAsync("a", "First");
        await _fixture.AddNodeAsync("b", "Second");
        var renamed = await _fixture.ApplyAsync(AgentFixture.Alice, new UpdateNodePayload("a", "Better"));
        var ranked = await _fixture.ApplyAsync(AgentFixture.Alice, new SetPriorityPayload("a", Priority.High));
        var placed = await _fixture.ApplyAsync(AgentFixture.Alice, new SetNodePositionPayload("a", new Position(1, 2)));
        var moved = await _fixture.ApplyAsync(AgentFixture.Alice, new MoveNodePayload("a", "b"));
        var phase = await _fixture.ApplyAsync(AgentFixture.Alice, new SetPhasePayload(Phase.Shape));
        var written = await _fixture.ApplyAsync(AgentFixture.Alice, new UpdateOutcomePayload("Mine"));
        var deleted = await _fixture.ApplyAsync(AgentFixture.Alice, new DeleteNodePayload("b"));

        foreach (var change in new[] { added, renamed, ranked, deleted })
        {
            OutcomeKeeper.IsSignificant(change.Changes).ShouldBeTrue(change.Operation.Type.ToString());
        }

        foreach (var change in new[] { placed, moved, phase, written })
        {
            OutcomeKeeper.IsSignificant(change.Changes).ShouldBeFalse(change.Operation.Type.ToString());
        }
    }

    private static Step Write(string summary) => Use(("update_outcome", new { summary }));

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
