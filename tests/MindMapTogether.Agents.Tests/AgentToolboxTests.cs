using System.Text.Json;
using Microsoft.Extensions.AI;
using MindMapTogether.Agents.Configuration;
using MindMapTogether.Agents.Orchestration;
using MindMapTogether.Agents.Tools;
using MindMapTogether.Application.Maps;
using MindMapTogether.Domain.Chat;
using MindMapTogether.Domain.Maps;
using MindMapTogether.Domain.Operations;
using MindMapTogether.Domain.Runs;

namespace MindMapTogether.Agents.Tests;

/// <summary>Every tool, and the operation it leads to.</summary>
public sealed class AgentToolboxTests : IDisposable
{
    private const string RunId = "run-1";

    private readonly AgentFixture _fixture = new();
    private readonly TurnResult _result = new();

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    public void Dispose() => _fixture.Dispose();

    [Fact]
    public async Task Proposed_node_becomes_a_suggestion_of_the_agent()
    {
        var (tools, round) = await CreateAsync();

        var answer = await tools.ProposeNodesAsync([new("n1", "  Soup\n day ", NodeType.Idea, "Every Monday.")], Cancel);

        var operation = _fixture.Notifier.Operations.ShouldHaveSingleItem().Operation;
        operation.Status.ShouldBe(SuggestionStatus.Proposed);
        operation.Actor.ShouldBe(AgentFixture.Explorer.Actor);
        operation.RunId.ShouldBe(RunId);
        var payload = operation.Payload.ShouldBeOfType<AddNodePayload>();
        payload.Label.ShouldBe("Soup day");
        payload.Body.ShouldBe("Every Monday.");

        var node = (await _fixture.StateAsync()).Nodes[payload.NodeId];
        node.Status.ShouldBe(SuggestionStatus.Proposed);
        node.ParentId.ShouldBe(AgentFixture.Root);
        _result.ProposedNodeIds.ShouldBe([payload.NodeId]);
        answer.ShouldBe($"Suggested as {round.Aliases.Of(payload.NodeId)}.");
    }

    [Fact]
    public async Task Agent_can_build_on_its_own_suggestion()
    {
        var (tools, round) = await CreateAsync();
        await tools.ProposeNodesAsync([new("n1", "Soup day", NodeType.Idea)], Cancel);

        var parent = round.Aliases.Of(_result.ProposedNodeIds[0]);
        await tools.ProposeNodesAsync([new(parent, "Vegan soup", NodeType.Idea)], Cancel);

        (await _fixture.StateAsync()).Nodes[_result.ProposedNodeIds[1]].ParentId.ShouldBe(_result.ProposedNodeIds[0]);
    }

    [Fact]
    public async Task Node_that_is_not_possible_is_refused_with_a_reason()
    {
        await _fixture.AddNodeAsync("soup", "Soup day");
        var (tools, round) = await CreateAsync();

        (await tools.ProposeNodesAsync([new("n1", "soup  DAY", NodeType.Idea)], Cancel))
            .ShouldContain($"already on the map as {round.Aliases.Of("soup")}");
        (await tools.ProposeNodesAsync([new("n99", "Salad", NodeType.Idea)], Cancel))
            .ShouldContain("no node n99");
        (await tools.ProposeNodesAsync([new("n1", "90% like soup", NodeType.Evidence)], Cancel))
            .ShouldContain("needs a source");
        (await tools.ProposeNodesAsync([new("n1", new string('x', 300), NodeType.Idea)], Cancel))
            .ShouldStartWith("Not possible:");

        _fixture.Notifier.Operations.ShouldBeEmpty();
        _result.ProposedNodeIds.ShouldBeEmpty();
    }

    [Fact]
    public async Task One_impossible_node_does_not_stop_the_others()
    {
        var (tools, round) = await CreateAsync();

        var answer = await tools.ProposeNodesAsync(
            [new("n1", "One", NodeType.Idea), new("n99", "Two", NodeType.Idea), new("n1", "Three", NodeType.Idea)],
            Cancel);

        answer.Split('\n').ShouldBe([
            $"Suggested as {round.Aliases.Of(_result.ProposedNodeIds[0])}.",
            "There is no node n99. It may have been deleted.",
            $"Suggested as {round.Aliases.Of(_result.ProposedNodeIds[1])}."]);
        (await tools.ProposeNodesAsync([], Cancel)).ShouldBe("The list was empty.");
    }

    [Theory]
    [InlineData(AgentReach.Focused, 1)]
    [InlineData(AgentReach.Thorough, 2)]
    [InlineData(AgentReach.Deep, 3)]
    public async Task Nodes_below_new_nodes_go_as_deep_as_the_map_allows(AgentReach reach, int levels)
    {
        await _fixture.Store.UpdateAsync(
            AgentFixture.Tenant, AgentFixture.MapId, new MapUpdate(Reach: reach), DateTimeOffset.UtcNow, Cancel);
        var (tools, round) = await CreateAsync();

        var answer = await tools.ProposeNodesAsync(
            [new("n1", "Soup day", NodeType.Idea, Below:
                [new("Vegan soup", NodeType.Idea, Below: [new("Ask the cook", NodeType.Action)]),
                 new("Bread too", NodeType.Idea)])],
            Cancel);

        var state = await _fixture.StateAsync();
        var byLabel = state.Nodes.Values.ToDictionary(node => node.Label);
        byLabel["Soup day"].ParentId.ShouldBe(AgentFixture.Root);
        byLabel["Soup day"].Status.ShouldBe(SuggestionStatus.Proposed);
        if (levels >= 2)
        {
            byLabel["Vegan soup"].ParentId.ShouldBe(byLabel["Soup day"].Id);
            byLabel["Bread too"].ParentId.ShouldBe(byLabel["Soup day"].Id);
            answer.ShouldContain($"  Suggested as {round.Aliases.Of(byLabel["Vegan soup"].Id)}.");
        }

        if (levels >= 3)
        {
            byLabel["Ask the cook"].ParentId.ShouldBe(byLabel["Vegan soup"].Id);
        }
        else
        {
            byLabel.ShouldNotContainKey("Ask the cook");
            answer.ShouldContain($"at most {levels} level");
        }

        _result.ProposedNodeIds.Count.ShouldBe(levels switch { 1 => 1, 2 => 3, _ => 4 });
    }

    [Fact]
    public async Task Nodes_below_a_node_that_is_already_there_go_below_that_one()
    {
        await _fixture.AddNodeAsync("food", "Food");
        var (tools, _) = await CreateAsync();

        var answer = await tools.ProposeNodesAsync(
            [new("n1", "food", NodeType.Idea, Below: [new("Soup", NodeType.Idea)])], Cancel);

        answer.ShouldContain("what is below it goes there");
        (await _fixture.StateAsync()).Nodes.Values.Single(node => node.Label == "Soup").ParentId.ShouldBe("food");
    }

    [Fact]
    public async Task Number_of_suggestions_in_one_turn_is_limited()
    {
        _fixture.Options.Thorough.ProposalsPerTurn = 2;
        var (tools, _) = await CreateAsync();

        await tools.ProposeNodesAsync([new("n1", "One", NodeType.Idea)], Cancel);
        await tools.ProposeNodesAsync([new("n1", "Two", NodeType.Idea)], Cancel);
        var answer = await tools.ProposeNodesAsync([new("n1", "Three", NodeType.Idea)], Cancel);

        answer.ShouldContain("enough for one turn");
        _fixture.Notifier.Operations.Count.ShouldBe(2);
    }

    [Fact]
    public async Task Agent_that_is_switched_off_halfway_can_do_nothing_any_more()
    {
        var (tools, _) = await CreateAsync();
        var map = (await _fixture.Store.GetAsync(AgentFixture.Tenant, AgentFixture.MapId, Cancel)).ShouldNotBeNull();
        await _fixture.Store.UpdateAsync(
            AgentFixture.Tenant, AgentFixture.MapId, new MapUpdate(Settings: map.Settings with { EnabledAgents = [] }),
            DateTimeOffset.UtcNow, Cancel);

        (await tools.ProposeNodesAsync([new("n1", "Soup day", NodeType.Idea)], Cancel))
            .ShouldStartWith("Not possible:");
        await tools.RaiseHandAsync("Soup!", Cancel);

        _fixture.Notifier.Events.ShouldBeEmpty();
    }

    [Fact]
    public async Task Proposed_link_becomes_a_suggestion()
    {
        await _fixture.AddNodeAsync("a", "A");
        await _fixture.AddNodeAsync("b", "B");
        var (tools, round) = await CreateAsync();
        var (a, b) = (round.Aliases.Of("a"), round.Aliases.Of("b"));

        (await tools.ProposeLinkAsync(a, b, RelationType.DependsOn, Cancel)).ShouldBe("Suggested.");

        var edge = (await _fixture.StateAsync()).Edges.Values.ShouldHaveSingleItem();
        (edge.FromId, edge.ToId, edge.Relation, edge.Status)
            .ShouldBe(("a", "b", RelationType.DependsOn, SuggestionStatus.Proposed));
        (await tools.ProposeLinkAsync(a, "n77", RelationType.Supports, Cancel)).ShouldContain("no node n77");
        (await tools.ProposeLinkAsync(a, a, RelationType.Supports, Cancel)).ShouldStartWith("Not possible:");
    }

    [Fact]
    public async Task Phase_is_only_suggested_and_only_once()
    {
        var (tools, _) = await CreateAsync(AgentFixture.Facilitator);

        (await tools.SetPhaseAsync(Phase.Seed, Cancel)).ShouldContain("already in the phase");
        (await tools.SetPhaseAsync(Phase.Diverge, Cancel)).ShouldBe("Suggested.");
        (await tools.SetPhaseAsync(Phase.Ground, Cancel)).ShouldContain("already been suggested");

        var state = await _fixture.StateAsync();
        state.Phase.ShouldBe(Phase.Seed);
        var change = state.ProposedChanges.Values.ShouldHaveSingleItem();
        change.Payload.ShouldBe(new SetPhasePayload(Phase.Diverge));
        change.Status.ShouldBe(SuggestionStatus.Proposed);
    }

    [Fact]
    public async Task Raised_hand_is_posted_once()
    {
        var (tools, _) = await CreateAsync();

        await tools.RaiseHandAsync("Soup is cheaper.", Cancel);
        await tools.RaiseHandAsync("Really!", Cancel);

        var message = _fixture.Notifier.Messages.ShouldHaveSingleItem();
        message.Kind.ShouldBe(MessageKind.HandRaise);
        message.Content.ShouldBe("Soup is cheaper.");
        message.Author.ShouldBe(AgentFixture.Explorer.Actor);
        _result.HasRaisedHand.ShouldBeTrue();
    }

    [Fact]
    public async Task Questions_are_kept_for_the_message_within_limits()
    {
        var (tools, _) = await CreateAsync(AgentFixture.Facilitator);

        tools.AskHumans(
        [
            new QuestionInput(" Who is\nit for? ", ["Staff", "staff", " ", "Visitors", "Both", "Nobody", "Others"]),
            new QuestionInput("Why?"),
            new QuestionInput(" "),
            new QuestionInput("When?"),
            new QuestionInput("Too many?"),
        ]);

        _result.Questions.Select(question => question.Text).ShouldBe(["Who is it for?", "Why?", "When?"]);
        _result.Questions[0].Options.ShouldBe(["Staff", "Visitors", "Both", "Nobody"]);
        _result.Questions[1].Options.ShouldBeEmpty();
    }

    [Fact]
    public async Task Map_branch_and_search_show_what_is_there()
    {
        await _fixture.AddNodeAsync("soup", "Soup day", body: "Every Monday.");
        await _fixture.AddNodeAsync("vegan", "Vegan", "soup");
        await _fixture.AddNodeAsync("salad", "Salad bar");
        var (tools, round) = await CreateAsync();

        var map = await tools.GetMapSummaryAsync(Cancel);
        map.ShouldContain("Salad bar");
        map.ShouldNotContain("Every Monday.");

        var branch = await tools.GetSubtreeAsync(round.Aliases.Of("soup"), 1, Cancel);
        branch.ShouldContain("Soup day (added by Alice): Every Monday.");
        branch.ShouldContain("Vegan");
        branch.ShouldNotContain("Salad");

        (await tools.SearchNodesAsync("monday", Cancel)).ShouldContain("Soup day");
        (await tools.SearchNodesAsync("pizza", Cancel)).ShouldBe("Nothing found.");
        (await tools.GetSubtreeAsync("n99", 1, Cancel)).ShouldContain("no node n99");
    }

    [Fact]
    public async Task Tools_never_touch_the_same_map_of_another_tenant()
    {
        var (tools, _) = await CreateAsync();

        await tools.ProposeNodesAsync([new("n1", "Soup day", NodeType.Idea)], Cancel);
        await tools.RaiseHandAsync("Soup!", Cancel);

        (await _fixture.StateAsync(AgentFixture.OtherTenant)).Version.ShouldBe(0);
        (await _fixture.MessagesAsync(AgentFixture.OtherTenant)).ShouldBeEmpty();
    }

    [Fact]
    public async Task Agent_only_gets_the_tools_of_its_configuration()
    {
        var (tools, _) = await CreateAsync();

        var created = tools.Create().Cast<AIFunction>().ToList();

        created.Select(tool => tool.Name).ShouldBe(
            AgentFixture.Explorer.Tools.Where(name => name != AgentToolbox.SearchWeb),
            "the internet is only there when the owner has switched it on");

        // The model has to know the names of the types, and nothing about our code.
        var schema = created.Single(tool => tool.Name == "propose_nodes").JsonSchema;
        JsonSerializer.Serialize(schema).ShouldContain("\"Question\"");
        JsonSerializer.Serialize(schema).ShouldNotContain("cancellationToken");
    }

    [Fact]
    public async Task Facilitator_adds_facts_to_the_brief_and_tells_everybody()
    {
        await _fixture.Store.UpdateAsync(
            AgentFixture.Tenant, AgentFixture.MapId, new MapUpdate(Brief: "Written by Alice."), DateTimeOffset.UtcNow, Cancel);
        var (tools, round) = await CreateAsync(AgentFixture.Facilitator);

        var answer = await tools.AddToBriefAsync([" About 40 guests. ", "written by alice.", "", "In June."], Cancel);

        answer.ShouldBe("Added 2 to the brief.");
        var map = (await _fixture.Store.GetAsync(AgentFixture.Tenant, AgentFixture.MapId, Cancel)).ShouldNotBeNull();
        map.Settings.Brief.ShouldBe("Written by Alice.\n- About 40 guests.\n- In June.");
        round.Brief.ShouldBe(map.Settings.Brief);
        _fixture.Notifier.Events.OfType<Map>().ShouldHaveSingleItem().Settings.Brief.ShouldBe(map.Settings.Brief);
        _fixture.Notifier.Messages.ShouldHaveSingleItem().Content
            .ShouldBe("Facilitator added to the brief:\n- About 40 guests.\n- In June.");
        _fixture.Notifier.Operations.ShouldBeEmpty();

        (await tools.AddToBriefAsync(["More."], Cancel)).ShouldBe("You have already added to the brief in this turn.");
    }

    [Fact]
    public async Task Brief_never_grows_past_its_limit()
    {
        var full = new string('x', MapSettings.MaxBriefLength - 5);
        await _fixture.Store.UpdateAsync(
            AgentFixture.Tenant, AgentFixture.MapId, new MapUpdate(Brief: full), DateTimeOffset.UtcNow, Cancel);
        var (tools, _) = await CreateAsync(AgentFixture.Facilitator);

        (await tools.AddToBriefAsync(["About 40 guests."], Cancel)).ShouldContain("Nothing was added");

        (await _fixture.Store.GetAsync(AgentFixture.Tenant, AgentFixture.MapId, Cancel))!.Settings.Brief.ShouldBe(full);
        _fixture.Notifier.Messages.ShouldBeEmpty();
    }

    private async Task<(AgentToolbox Tools, Round Round)> CreateAsync(AgentDefinition? agent = null)
    {
        _fixture.Store.Save(new AgentRun(
            RunId, AgentFixture.Tenant, AgentFixture.MapId, RunMode.Interactive, 1, 0, 1m, 0,
            AcceptancePolicy.ReviewAtCheckpoint, null, RunStatus.Running, "alice", DateTimeOffset.UtcNow, null));
        var map = await _fixture.Store.GetAsync(AgentFixture.Tenant, AgentFixture.MapId, Cancel);
        var round = new Round(RunId, "alice", map!);
        round.Aliases.Of(AgentFixture.Root).ShouldBe("n1");
        return (new AgentToolbox(_fixture.Tools, round, agent ?? AgentFixture.Explorer, _result), round);
    }
}
