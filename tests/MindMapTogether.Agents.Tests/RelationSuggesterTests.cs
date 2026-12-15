using Microsoft.Extensions.Logging.Abstractions;
using MindMapTogether.Agents.Orchestration;
using MindMapTogether.Application;
using MindMapTogether.Application.Maps;
using MindMapTogether.Application.Security;
using MindMapTogether.Domain.Maps;
using MindMapTogether.Domain.Operations;
using static MindMapTogether.Agents.Tests.FakeChatModel;

namespace MindMapTogether.Agents.Tests;

/// <summary>The Facilitator suggests what a new link means; without an answer people choose alone.</summary>
public sealed class RelationSuggesterTests : IDisposable
{
    private readonly AgentFixture _fixture = new();

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    private FakeChatModel Model => _fixture.Model;

    public void Dispose() => _fixture.Dispose();

    [Fact]
    public async Task The_light_model_suggests_a_relation_with_a_reason_and_it_is_paid_for()
    {
        await AddNodesAsync();
        Model.Script(Relation, Text("""{"relation":"dependsOn","reason":"The opening needs the permit first."}"""));

        var result = await SuggestAsync(AgentFixture.Bob);

        result.Value.ShouldBe(new RelationAnswer(
            new RelationSuggestion(RelationType.DependsOn, "The opening needs the permit first.")));
        var call = Model.CallsOf(Relation).ShouldHaveSingleItem();
        call.Deployment.ShouldBe("fast-model");
        call.Input.ShouldContain("Action: Open the bar");
        call.Input.ShouldContain("Below: Lunch club");
        var usage = _fixture.Store.Usage.ShouldHaveSingleItem();
        (usage.MapId, usage.UserId, usage.Agent, usage.RunId).ShouldBe((AgentFixture.MapId, "bob", "facilitator", null));
    }

    [Fact]
    public async Task The_model_can_suggest_to_put_the_second_node_under_the_first_when_that_is_possible()
    {
        await AddNodesAsync();
        Model.Script(Relation, Text("""{"relation":"under","reason":"The permit is a step of opening."}"""));

        (await SuggestAsync(AgentFixture.Bob)).Value.ShouldBe(new RelationAnswer(
            new RelationSuggestion(null, "The permit is a step of opening.", Under: true)));
        Model.CallsOf(Relation).ShouldHaveSingleItem().Input.ShouldContain("Under is possible.");

        // With the first already under the second, it would be a loop.
        await _fixture.ApplyAsync(AgentFixture.Alice, new AddParentPayload("a", "b"));
        Model.Script(Relation, Text("""{"relation":"Under","reason":"The permit is a step of opening."}"""));

        (await SuggestAsync(AgentFixture.Bob)).Value.ShouldBe(new RelationAnswer(null));
        Model.CallsOf(Relation)[^1].Input.ShouldContain("Under is not possible here.");
    }

    [Theory]
    [InlineData("""{"relation":"2","reason":"A number."}""")]
    [InlineData("""{"relation":"Blocks","reason":"Not a relation."}""")]
    [InlineData("""{"relation":"Supports","reason":" "}""")]
    [InlineData("Supports, because it helps.")]
    public async Task An_answer_that_cannot_be_read_gives_no_suggestion(string answer)
    {
        await AddNodesAsync();
        Model.Script(Relation, Text(answer));

        (await SuggestAsync(AgentFixture.Bob)).Value.ShouldBe(new RelationAnswer(null));
    }

    [Fact]
    public async Task A_model_that_fails_gives_no_suggestion()
    {
        await AddNodesAsync();
        Model.Script(Relation, Fail());

        (await SuggestAsync(AgentFixture.Bob)).Value.ShouldBe(new RelationAnswer(null));
    }

    [Fact]
    public async Task No_model_is_asked_when_it_is_switched_off_or_the_budget_is_used_up()
    {
        await AddNodesAsync();
        await _fixture.Store.UpdateAsync(
            AgentFixture.Tenant, AgentFixture.MapId, new MapUpdate(SuggestRelations: false), _fixture.Time.GetUtcNow(), Cancel);
        (await SuggestAsync(AgentFixture.Bob)).Value.ShouldBe(new RelationAnswer(null));

        await _fixture.Store.UpdateAsync(
            AgentFixture.Tenant, AgentFixture.MapId, new MapUpdate(SuggestRelations: true), _fixture.Time.GetUtcNow(), Cancel);
        await _fixture.SpendAsync(10m, "alice");
        (await SuggestAsync(AgentFixture.Bob)).Value.ShouldBe(new RelationAnswer(null));

        Model.Calls.ShouldBeEmpty();
    }

    [Fact]
    public async Task Only_those_who_edit_get_a_suggestion_and_only_for_nodes_on_their_map()
    {
        await AddNodesAsync();

        (await SuggestAsync(AgentFixture.Victor)).Status.ShouldBe(ServiceStatus.Forbidden);
        // The same map id in another tenant does not have these nodes.
        (await SuggestAsync(AgentFixture.Bob, tenantId: AgentFixture.OtherTenant)).Status.ShouldBe(ServiceStatus.Invalid);
        (await Suggester().SuggestAsync(new Person(AgentFixture.Bob), AgentFixture.MapId, "a", "a", Cancel))
            .Status.ShouldBe(ServiceStatus.Invalid);
        (await Suggester().SuggestAsync(new Person(AgentFixture.Bob), AgentFixture.MapId, "a", "gone", Cancel))
            .Status.ShouldBe(ServiceStatus.Invalid);
        Model.Calls.ShouldBeEmpty();
    }

    private async Task AddNodesAsync()
    {
        await _fixture.ApplyAsync(AgentFixture.Alice, new AddNodePayload("a", AgentFixture.Root, "Open the bar", NodeType.Action));
        await _fixture.AddNodeAsync("b", "Get a permit");
    }

    private Task<ServiceResult<RelationAnswer>> SuggestAsync(Actor person, string tenantId = AgentFixture.Tenant) =>
        Suggester().SuggestAsync(new Person(person) { TenantId = tenantId }, AgentFixture.MapId, "a", "b", Cancel);

    private RelationSuggester Suggester() => new(
        new MapAuthorization(_fixture.Store), _fixture.Store, Model, _fixture.Costs, _fixture.Options, _fixture.Time,
        NullLogger<RelationSuggester>.Instance);

    private sealed record Person(Actor Actor) : ICurrentUser
    {
        public string TenantId { get; init; } = AgentFixture.Tenant;

        public string UserId => Actor.Id;

        public string DisplayName => Actor.DisplayName;
    }
}
