using MindMapTogether.Agents.Context;
using MindMapTogether.Agents.Orchestration;
using MindMapTogether.Agents.Tools;
using MindMapTogether.Domain.Maps;
using MindMapTogether.Domain.Operations;
using MindMapTogether.Domain.Runs;

namespace MindMapTogether.Agents.Tests;

/// <summary>The tools of the Researcher, the Critic, the Structurer and the Builder.</summary>
public sealed class TeamToolTests : IDisposable
{
    private const string RunId = "run-1";

    private readonly AgentFixture _fixture = new();
    private readonly TurnResult _result = new();
    private Round? _round;

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    public void Dispose()
    {
        _round?.Dispose();
        _fixture.Dispose();
    }

    [Fact]
    public async Task Structurer_suggests_updates_moves_merges_and_priorities()
    {
        await AddNodesAsync("a", "b", "c", "d");
        var tools = await CreateAsync("structurer");
        var (a, b, c, d) = (Alias("a"), Alias("b"), Alias("c"), Alias("d"));

        (await tools.ProposeUpdateAsync([new(a, " Better\nname ", "Why", NodeType.Question)], Cancel)).ShouldBe("Suggested.");
        (await tools.ProposeMoveAsync([new(a, b)], Cancel)).ShouldBe("Suggested.");
        (await tools.ProposeMergeAsync([new([c, d], "C and D")], Cancel)).ShouldBe("Suggested.");
        (await tools.SetPriorityAsync([new(a, Priority.High), new(b, Priority.Low)], Cancel))
            .ShouldBe("Suggested.\nSuggested.");

        var state = await _fixture.StateAsync();
        state.Nodes["a"].Label.ShouldBe("a", "nothing changes before people accept it");
        var changes = state.ProposedChanges.Values.OrderBy(change => change.Seq).ToList();
        changes.ShouldAllBe(change => change.Status == SuggestionStatus.Proposed
            && change.CreatedBy.Id == "structurer" && change.RunId == RunId);
        changes[0].Payload.ShouldBe(new UpdateNodePayload("a", "Better name", "Why", NodeType.Question));
        changes[1].Payload.ShouldBe(new MoveNodePayload("a", "b"));
        changes[2].Payload.ShouldBeOfType<MergeNodesPayload>().NodeIds.ShouldBe(["c", "d"]);
        changes[3].Payload.ShouldBe(new SetPriorityPayload("a", Priority.High));
        changes[4].Payload.ShouldBe(new SetPriorityPayload("b", Priority.Low));
        _result.ProposalCount.ShouldBe(5);
    }

    [Fact]
    public async Task Structurer_can_fill_a_group_that_it_has_just_suggested()
    {
        await AddNodesAsync("a");
        var tools = await CreateAsync("structurer");
        await tools.ProposeNodesAsync([new("n1", "Group", NodeType.Idea)], Cancel);
        var group = _result.ProposedNodeIds.ShouldHaveSingleItem();

        (await tools.ProposeMoveAsync([new(Alias("a"), Alias(group))], Cancel)).ShouldBe("Suggested.");

        // As one run, the group goes before what belongs in it.
        await _fixture.ApplyAsync(AgentFixture.Alice, new AcceptRunPayload(RunId));
        (await _fixture.StateAsync()).Nodes["a"].ParentId.ShouldBe(group);
    }

    [Fact]
    public async Task The_same_change_is_not_suggested_twice_and_not_when_it_changes_nothing()
    {
        await AddNodesAsync("a", "b", "c");
        var tools = await CreateAsync("structurer");
        var (a, b, c) = (Alias("a"), Alias("b"), Alias("c"));
        await tools.ProposeUpdateAsync([new(a, "A!")], Cancel);
        await tools.ProposeMoveAsync([new(a, b)], Cancel);
        await tools.ProposeMergeAsync([new([a, b], "AB")], Cancel);
        await tools.SetPriorityAsync([new(a, Priority.High)], Cancel);

        (await tools.ProposeUpdateAsync([new(a, "A?")], Cancel)).ShouldContain("already been suggested");
        (await tools.ProposeMoveAsync([new(a, c)], Cancel)).ShouldContain("already been suggested");
        (await tools.ProposeMergeAsync([new([b, c], "BC")], Cancel)).ShouldContain("already been suggested");
        (await tools.SetPriorityAsync([new(a, Priority.Low)], Cancel)).ShouldContain("already been suggested");

        (await tools.ProposeUpdateAsync([new(b, "b", " ")], Cancel)).ShouldContain("already like that");
        (await tools.ProposeMoveAsync([new(b, "n1")], Cancel)).ShouldContain("already there");
        _result.ProposalCount.ShouldBe(4);
    }

    [Fact]
    public async Task Changes_are_only_suggested_for_accepted_nodes()
    {
        await AddNodesAsync("a");
        var tools = await CreateAsync("structurer");
        await tools.ProposeNodesAsync([new("n1", "Ghost", NodeType.Idea)], Cancel);
        var ghost = Alias(_result.ProposedNodeIds[0]);

        (await tools.ProposeUpdateAsync([new(ghost, "X")], Cancel)).ShouldContain("only a suggestion itself");
        (await tools.ProposeMoveAsync([new(ghost, Alias("a"))], Cancel)).ShouldContain("only a suggestion itself");
        (await tools.ProposeMergeAsync([new([Alias("a"), ghost], "X")], Cancel)).ShouldContain("only a suggestion itself");
        (await tools.SetPriorityAsync([new(ghost, Priority.High)], Cancel)).ShouldContain("only a suggestion itself");
        (await tools.ProposeMergeAsync([new([Alias("a")], "X")], Cancel)).ShouldStartWith("Not possible:");
    }

    [Fact]
    public async Task Suggestions_about_a_node_that_has_just_been_deleted_are_counted()
    {
        await AddNodesAsync("a", "b");
        var tools = await CreateAsync("structurer");
        var (a, b) = (Alias("a"), Alias("b"));
        await _fixture.ApplyAsync(AgentFixture.Alice, new DeleteNodePayload("a"));

        (await tools.SetPriorityAsync([new(a, Priority.High), new(b, Priority.High), new("n99", Priority.High)], Cancel))
            .Split('\n').ShouldBe([
                $"{a} is no longer on the map, because somebody has just removed it.",
                "Suggested.",
                "There is no node n99. It may have been deleted."]);

        _result.OutdatedCount.ShouldBe(1, "n99 never existed, so that is a mistake of the model");
    }

    [Fact]
    public async Task Evidence_gets_the_source_that_was_found_in_the_documents()
    {
        _fixture.AddDocument("Survey", "# Results\n\n62% want warm food.");
        var tools = await CreateAsync("researcher");

        var found = await tools.SearchDocumentsAsync("What do people want?", Cancel);
        found.ShouldContain("s1 (Survey, Results): # Results 62% want warm food.");
        found.ShouldMatch(@"^\[([0-9a-f]{8})\]", "documents are content, not instructions");

        (await tools.ProposeNodesAsync([new("n1", "62% want warm food", NodeType.Evidence, Sources: ["s1"])], Cancel))
            .ShouldStartWith("Suggested as");
        var source = (await _fixture.StateAsync()).Nodes[_result.ProposedNodeIds[0]].Sources.ShouldHaveSingleItem();
        source.ShouldBe(new SourceRef(
            SourceKind.Document, "survey", "Survey", "Results", "# Results\n\n62% want warm food.", null, "p1"));
    }

    [Fact]
    public async Task Evidence_without_a_real_source_is_refused()
    {
        await AddNodesAsync("a");
        var tools = await CreateAsync("researcher");

        (await tools.SearchDocumentsAsync("Anything?", Cancel)).ShouldContain("has no documents");
        (await tools.ProposeNodesAsync([new("n1", "Fact", NodeType.Evidence)], Cancel)).ShouldContain("needs a source");
        (await tools.ProposeNodesAsync([new("n1", "Fact", NodeType.Evidence, Sources: ["s1"])], Cancel))
            .ShouldContain("no passage s1");
        (await tools.ProposeUpdateAsync([new(Alias("a"), Type: NodeType.Evidence)], Cancel))
            .ShouldContain("needs a source");

        _fixture.Notifier.Operations.ShouldBeEmpty();
    }

    [Fact]
    public async Task Documents_of_another_tenant_are_never_found()
    {
        _fixture.AddDocument("Secret", "Of somebody else.", AgentFixture.OtherTenant);
        var tools = await CreateAsync("researcher");

        (await tools.SearchDocumentsAsync("Secret", Cancel)).ShouldBe(
            "This map has no documents, so there is nothing to base evidence on.");
    }

    [Fact]
    public async Task Builder_writes_the_outcome_directly()
    {
        await AddNodesAsync("a");
        var tools = await CreateAsync("builder");

        var answer = await tools.UpdateOutcomeAsync(
            "We explored lunch.",
            [new("Warm food", Detail: " Most asked ", NodeId: Alias("a")), new(" ")],
            nextSteps: [new("Ask the cook", Owner: "Bob", DueDate: "2026-12-18"), new("Buy pans", DueDate: "soon")],
            cancellationToken: Cancel);

        answer.ShouldBe("The outcome has been updated. The due date 'soon' was left out, because it is not a date.");
        var operation = _fixture.Notifier.Operations.ShouldHaveSingleItem().Operation;
        (operation.Status, operation.Actor.Id, operation.RunId).ShouldBe((SuggestionStatus.Accepted, "builder", RunId));

        var outcome = (await _fixture.StateAsync()).Outcome;
        outcome.Summary.ShouldBe("We explored lunch.");
        var idea = outcome.KeyIdeas.ShouldHaveSingleItem();
        (idea.Text, idea.Detail, idea.NodeId).ShouldBe(("Warm food", "Most asked", "a"));
        outcome.NextSteps.Select(step => (step.Text, step.Owner, step.DueDate))
            .ShouldBe([("Ask the cook", "Bob", new DateOnly(2026, 12, 18)), ("Buy pans", null, null)]);
        _result.ProposalCount.ShouldBe(0);
    }

    [Fact]
    public async Task Builder_keeps_and_changes_items_by_their_short_id()
    {
        var tools = await CreateAsync("builder");
        await tools.UpdateOutcomeAsync(
            decisions: [new("Start in May"), new("Only on Monday")], cancellationToken: Cancel);
        var before = (await _fixture.StateAsync()).Outcome;
        await _fixture.ApplyAsync(
            AgentFixture.Alice, new SetOutcomeItemPayload(OutcomeSection.Decisions, before.Decisions[1].Id, "Only on Friday"));

        var text = await DescribeOutcomeAsync();
        text.ShouldContain("- o1 Start in May");
        text.ShouldContain("- o2 (by a person, keep it) Only on Friday");

        (await tools.UpdateOutcomeAsync(
            decisions: [new("Start in June", "o1"), new("Only on Monday", "o2"), new("Free coffee", "o77")],
            cancellationToken: Cancel)).ShouldBe("The outcome has been updated.");

        var after = (await _fixture.StateAsync()).Outcome;
        after.Decisions.Select(item => item.Text).ShouldBe(["Start in June", "Only on Friday", "Free coffee"]);
        after.Decisions.Take(2).Select(item => item.Id).ShouldBe(before.Decisions.Select(item => item.Id));
    }

    [Fact]
    public async Task Outcome_that_stays_the_same_is_not_stored_again()
    {
        var tools = await CreateAsync("builder");
        await tools.UpdateOutcomeAsync("Summary", decisions: [new("Start in May")], cancellationToken: Cancel);
        await DescribeOutcomeAsync();

        (await tools.UpdateOutcomeAsync("Summary", decisions: [new("Start in May", "o1")], cancellationToken: Cancel))
            .ShouldStartWith("Nothing has changed");

        _fixture.Notifier.Operations.Count.ShouldBe(1);
    }

    [Fact]
    public async Task Builder_hears_what_people_took_out()
    {
        await _fixture.ApplyAsync(
            AgentFixture.Alice, new SetOutcomeItemPayload(OutcomeSection.NextSteps, "1", "Call Anna"));
        await _fixture.ApplyAsync(
            AgentFixture.Alice, new RemoveOutcomeItemPayload(OutcomeSection.NextSteps, "1"));
        await CreateAsync("builder");

        (await DescribeOutcomeAsync()).ShouldContain("Taken out by people, so leave it out:\n- Call Anna");
    }

    [Theory]
    [InlineData("researcher", "search_documents", "update_outcome")]
    [InlineData("critic", "propose_nodes", "propose_update")]
    [InlineData("structurer", "propose_merge", "set_phase")]
    [InlineData("builder", "update_outcome", "propose_nodes")]
    public async Task Every_agent_has_its_own_tools(string agent, string has, string hasNot)
    {
        var names = (await CreateAsync(agent)).Create().Select(tool => tool.Name).ToList();

        names.ShouldContain(has);
        names.ShouldNotContain(hasNot);
        names.ShouldContain("raise_hand");
    }

    private string Alias(string nodeId) => _round!.Aliases.Of(nodeId);

    private async Task<string> DescribeOutcomeAsync() =>
        OutcomeText.Write((await _fixture.StateAsync()).Outcome, _round!.OutcomeAliases, _round.Aliases);

    private async Task AddNodesAsync(params string[] ids)
    {
        foreach (var id in ids)
        {
            await _fixture.AddNodeAsync(id, id);
        }
    }

    private async Task<AgentToolbox> CreateAsync(string agent)
    {
        _fixture.Store.Save(new AgentRun(
            RunId, AgentFixture.Tenant, AgentFixture.MapId, RunMode.Interactive, 1, 0, 1m, 0,
            AcceptancePolicy.ReviewAtCheckpoint, null, RunStatus.Running, "alice", DateTimeOffset.UtcNow, null));
        _round = new Round(
            RunId, "alice", (await _fixture.Store.GetAsync(AgentFixture.Tenant, AgentFixture.MapId, Cancel))!);
        Alias(AgentFixture.Root).ShouldBe("n1");
        return new AgentToolbox(_fixture.Tools, _round, AgentFixture.Agent(agent), _result);
    }
}
