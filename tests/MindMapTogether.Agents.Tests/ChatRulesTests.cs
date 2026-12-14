using MindMapTogether.Agents.Configuration;
using MindMapTogether.Agents.Orchestration;
using MindMapTogether.Domain.Chat;
using MindMapTogether.Domain.Maps;

namespace MindMapTogether.Agents.Tests;

/// <summary>README section 6.1.</summary>
public sealed class ChatRulesTests
{
    private static readonly AgentDefinition[] Team =
        [Agent("facilitator"), Agent("explorer"), Agent("critic"), Agent("builder")];

    [Fact]
    public void Mentioned_agent_answers()
    {
        var order = ChatRules.Decide([Message("critic")], Team);

        order.Speakers.Select(agent => agent.Id).ShouldBe(["critic"]);
        order.RaisedHands.ShouldBeEmpty();
        order.LetFacilitatorChoose.ShouldBeFalse();
    }

    [Fact]
    public void At_most_two_agents_answer_and_the_others_raise_their_hand()
    {
        var order = ChatRules.Decide([Message("builder", "critic", "explorer", "facilitator")], Team);

        order.Speakers.Select(agent => agent.Id).ShouldBe(["builder", "critic"]);
        order.RaisedHands.Select(agent => agent.Id).ShouldBe(["explorer", "facilitator"]);
    }

    [Fact]
    public void Agent_speaks_once_however_often_it_is_mentioned()
    {
        var order = ChatRules.Decide([Message("critic", "critic"), Message("critic")], Team);

        order.Speakers.Select(agent => agent.Id).ShouldBe(["critic"]);
        order.RaisedHands.ShouldBeEmpty();
    }

    [Fact]
    public void Messages_sent_together_count_as_one()
    {
        var order = ChatRules.Decide([Message("critic"), Message(), Message("explorer"), Message("builder")], Team);

        order.Speakers.Select(agent => agent.Id).ShouldBe(["critic", "explorer"]);
        order.RaisedHands.Select(agent => agent.Id).ShouldBe(["builder"]);
    }

    [Fact]
    public void Agents_stay_out_of_it_when_people_address_each_other()
    {
        var order = ChatRules.Decide([Message("bob")], Team);

        order.Speakers.ShouldBeEmpty();
        order.LetFacilitatorChoose.ShouldBeFalse();
    }

    [Fact]
    public void Facilitator_chooses_when_nobody_is_addressed()
    {
        ChatRules.Decide([Message()], Team).LetFacilitatorChoose.ShouldBeTrue();
        ChatRules.Decide([Message("bob"), Message()], Team).LetFacilitatorChoose.ShouldBeTrue();
    }

    [Fact]
    public void Nothing_happens_without_agents_or_messages()
    {
        ChatRules.Decide([Message()], []).LetFacilitatorChoose.ShouldBeFalse();
        ChatRules.Decide([], Team).LetFacilitatorChoose.ShouldBeFalse();
    }

    [Fact]
    public void Agent_that_is_switched_off_does_not_answer() =>
        ChatRules.Decide([Message("researcher")], Team).Speakers.ShouldBeEmpty();

    private static AgentDefinition Agent(string id) => new(id, id, "Role", "blue", "fast-model", 100, null, [], "");

    private static ChatMessage Message(params string[] mentions) => new(
        Guid.NewGuid().ToString(), "tenant", "map", new Actor(ActorKind.Human, "alice", "Alice"), MessageKind.Message,
        "Text", mentions, [], null, null, DateTimeOffset.UnixEpoch);
}
