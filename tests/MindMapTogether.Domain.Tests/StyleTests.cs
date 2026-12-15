using MindMapTogether.Domain.Maps;
using MindMapTogether.Domain.Operations;

namespace MindMapTogether.Domain.Tests;

public sealed class StyleTests
{
    private static readonly NodeStyle Style = new(NodeColor.Green, NodeIcon.Star, NodeShape.Pill);

    private readonly Scenario _map = new();

    [Fact]
    public void SetStyle_gives_a_node_its_look_and_takes_it_away_again()
    {
        _map.WithNodes("a");

        _map.Do(new SetStylePayload("a", Style));
        _map.Node("a").Style.ShouldBe(Style);

        _map.Do(new SetStylePayload("a", new NodeStyle(null, null, null)));
        _map.Node("a").Style.ShouldBeNull();

        _map.Do(new SetStylePayload(Scenario.Root, Style with { Icon = null }));
        _map.Node(Scenario.Root).Style.ShouldBe(Style with { Icon = null });
    }

    [Fact]
    public void SetStyle_is_for_people_and_known_values_only()
    {
        _map.WithNodes("a");

        _map.Refused(new SetStylePayload("nowhere", Style)).ShouldBe(RejectionReason.NodeNotFound);
        _map.Refused(new SetStylePayload("a", Style with { Color = (NodeColor)99 }))
            .ShouldBe(RejectionReason.InvalidPayload);
        _map.Refused(new SetStylePayload("a", Style with { Shape = (NodeShape)99 }))
            .ShouldBe(RejectionReason.InvalidPayload);
        _map.RefusedAs(Scenario.Explorer, new SetStylePayload("a", Style), SuggestionStatus.Proposed)
            .ShouldBe(RejectionReason.ActorNotAllowed);
    }

    [Fact]
    public void A_merge_keeps_the_look_of_the_first_node()
    {
        _map.WithNodes("a", "b");
        _map.Do(new SetStylePayload("a", Style));
        _map.Do(new SetStylePayload("b", new NodeStyle(NodeColor.Red, null, null)));

        _map.Do(new MergeNodesPayload(["a", "b"], "A and B"));

        _map.Node("a").Style.ShouldBe(Style);
    }

    [Fact]
    public void Undo_of_a_look_works_per_field()
    {
        _map.WithNodes("a");
        var colour = _map.Do(new SetStylePayload("a", new NodeStyle(NodeColor.Green, null, null)));
        _map.DoAs(Scenario.Bob, new SetStylePayload("a", new NodeStyle(NodeColor.Green, NodeIcon.Flag, null)));

        _map.Do(Scenario.UndoOf(colour));

        // Bob chose the flag; that stays.
        _map.Node("a").Style.ShouldBe(new NodeStyle(null, NodeIcon.Flag, null));
    }
}
