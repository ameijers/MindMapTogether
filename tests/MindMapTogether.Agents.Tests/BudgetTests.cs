using MindMapTogether.Application.Maps;
using MindMapTogether.Domain.Chat;
using MindMapTogether.Domain.Runs;
using static MindMapTogether.Agents.Tests.FakeChatModel;

namespace MindMapTogether.Agents.Tests;

/// <summary>Agents stop when the money is gone, and say so once.</summary>
public sealed class BudgetTests : IDisposable
{
    private readonly AgentFixture _fixture = new();

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    private FakeChatModel Model => _fixture.Model;

    public void Dispose() => _fixture.Dispose();

    [Fact]
    public async Task No_model_is_called_when_the_budget_of_the_map_is_used_up()
    {
        await _fixture.SpendAsync(10m, "bob");

        await _fixture.SayAsync(AgentFixture.Alice, "Ideas?");
        await _fixture.SayAsync(AgentFixture.Alice, "Anybody?");

        Model.Calls.ShouldBeEmpty();
        _fixture.Store.Runs.ShouldBeEmpty();
        var notice = _fixture.Notifier.Messages.ShouldHaveSingleItem();
        notice.Kind.ShouldBe(MessageKind.System);
        notice.Content.ShouldContain("used its budget of €10.00. Alice can raise it");
    }

    [Fact]
    public async Task Agents_go_on_when_the_owner_raises_the_budget()
    {
        await _fixture.SpendAsync(10m, "bob");
        await _fixture.SayAsync(AgentFixture.Alice, "Ideas?", "explorer");
        await _fixture.Store.UpdateAsync(
            AgentFixture.Tenant, AgentFixture.MapId, new MapUpdate(MapBudget: 20m), _fixture.Time.GetUtcNow(), Cancel);

        Model.Script("explorer", Text("Soup."));
        await _fixture.SayAsync(AgentFixture.Alice, "Ideas?", "explorer");

        _fixture.Notifier.Messages[^1].Content.ShouldBe("Soup.");
    }

    [Fact]
    public async Task Budget_of_a_person_does_not_stop_the_others()
    {
        // On another map, so that this one has its whole budget.
        await _fixture.SpendAsync(10m, "alice", "another-map");

        await _fixture.SayAsync(AgentFixture.Alice, "Ideas?", "explorer");
        _fixture.Notifier.Messages[^1].Content.ShouldContain("their budget for this month");
        _fixture.Notifier.Messages[^1].Content.ShouldNotContain("Alice");

        Model.Script("explorer", Text("Soup."));
        await _fixture.SayAsync(AgentFixture.Bob, "Ideas?", "explorer");
        _fixture.Notifier.Messages[^1].Content.ShouldBe("Soup.");
    }

    [Fact]
    public async Task Agent_stops_halfway_and_the_next_one_does_not_start()
    {
        Model.Script("explorer", async (call, cancel) =>
        {
            await _fixture.SpendAsync(10m, "bob");
            return await Use(("get_map_summary", new { }))(call, cancel);
        });

        await _fixture.SayAsync(AgentFixture.Alice, "Ideas?", "explorer", "critic");

        Model.Calls.ShouldHaveSingleItem();
        _fixture.Notifier.Messages.ShouldHaveSingleItem().Content.ShouldContain("used its budget");
        _fixture.Notifier.Deltas[^1].IsCancelled.ShouldBeTrue();
        _fixture.Store.Runs.ShouldHaveSingleItem().Status.ShouldBe(RunStatus.BudgetReached);
    }

    [Fact]
    public async Task Outcome_is_not_updated_and_nobody_is_told()
    {
        await _fixture.AddNodeAsync("a", "Soup");
        await _fixture.SpendAsync(10m);

        (await _fixture.CreateOutcomeWriter().WriteAsync(AgentFixture.Tenant, AgentFixture.MapId, "alice", Cancel))
            .ShouldBeFalse();

        Model.Calls.ShouldBeEmpty();
        _fixture.Notifier.Messages.ShouldBeEmpty();
    }

    [Fact]
    public async Task Search_in_documents_is_part_of_the_cost()
    {
        _fixture.AddDocument("Report", "Warm food is popular.");
        Model.Script(
            "researcher", Use(("search_documents", new { query = "food" })), Text("The report says so."));

        await _fixture.SayAsync(AgentFixture.Alice, "Is it popular?", "researcher");

        var usage = _fixture.Store.Usage.Single(record => record.DocumentSearches is not null);
        (usage.Agent, usage.DocumentSearches, usage.EstimatedCost).ShouldBe(("researcher", 1, 0.0001m));
        _fixture.Notifier.Messages[^1].Cost.ShouldBe(_fixture.Store.Usage.Sum(record => record.EstimatedCost));
    }
}
