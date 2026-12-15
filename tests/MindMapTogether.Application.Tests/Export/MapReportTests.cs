using MindMapTogether.Application.Export;
using MindMapTogether.Domain.Maps;
using static MindMapTogether.Application.Tests.Export.SampleMap;

namespace MindMapTogether.Application.Tests.Export;

public sealed class MapReportTests
{
    private static MapReport Report() => MapReport.Create(Map(), State(), Moment);

    [Fact]
    public void Only_accepted_nodes_are_in_it_in_the_order_of_the_outline()
    {
        Report().Nodes.Select(node => node.Id).ShouldBe([Root, Question, Commuters, Sunday, Money, Rent, Fees]);
    }

    [Fact]
    public void The_tree_keeps_the_order_of_the_map()
    {
        var root = Report().Root;

        root.Node.Id.ShouldBe(Root);
        root.Children.Select(child => child.Node.Id).ShouldBe([Question, Money]);
        root.Children[0].Children.Select(child => child.Node.Id).ShouldBe([Commuters, Sunday]);
    }

    [Fact]
    public void Only_accepted_links_between_accepted_nodes_are_in_it()
    {
        var link = Report().Links.ShouldHaveSingleItem();

        link.From.Id.ShouldBe(Commuters);
        link.To.Id.ShouldBe(Money);
        link.Relation.ShouldBe(RelationType.Supports);
    }

    [Fact]
    public void Open_suggestions_are_counted_not_exported()
    {
        // The node "Two rainy months", a link and a change of priority.
        Report().OpenSuggestions.ShouldBe(3);
    }

    [Fact]
    public void Risks_that_the_Outcome_does_not_mention_are_listed_besides_it()
    {
        Report().OtherRisks.Select(node => node.Id).ShouldBe([Rent]);

        var state = State();
        var mentioned = state with
        {
            Outcome = state.Outcome with { OpenQuestions = [new OutcomeItem("q2", "Rent", NodeId: Rent)] },
        };
        MapReport.Create(Map(), mentioned, Moment).OtherRisks.ShouldBeEmpty();
    }

    [Fact]
    public void Every_source_is_listed_once()
    {
        Report().Sources.ShouldBe([Count, RentPage]);
    }

    [Fact]
    public void File_name_is_the_title_and_the_date_without_characters_that_file_systems_refuse()
    {
        Report().FileName("md").ShouldBe("Coffee bar for cyclists 2026-12-15.md");

        var map = Map() with { Title = "/\\:*?\"<>|" };
        MapReport.Create(map, State(), Moment).FileName("json").ShouldBe("Map 2026-12-15.json");

        var long_ = Map() with { Title = new string('a', 100) };
        MapReport.Create(long_, State(), Moment).FileName("opml").ShouldBe($"{new string('a', 60)} 2026-12-15.opml");
    }
}
