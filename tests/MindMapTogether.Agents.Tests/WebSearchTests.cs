using Microsoft.Extensions.AI;
using MindMapTogether.Agents.Orchestration;
using MindMapTogether.Agents.Tools;
using MindMapTogether.Domain.Maps;
using MindMapTogether.Domain.Operations;
using static MindMapTogether.Agents.Tests.FakeChatModel;

namespace MindMapTogether.Agents.Tests;

/// <summary>The internet as a source: only when the owner allows it, and only the question goes out.</summary>
public sealed class WebSearchTests : IDisposable
{
    private const string Page = "https://www.example.org/lunch?year=2026";

    private static readonly string[] FirstFinding = ["s1"];

    private readonly AgentFixture _fixture = new();

    private FakeChatModel Model => _fixture.Model;

    public void Dispose() => _fixture.Dispose();

    [Fact]
    public async Task Finding_becomes_evidence_with_a_link_to_its_page()
    {
        await _fixture.SwitchInternetAsync(true);
        Model.Script(Search, Found(("Half of the clubs serve soup.", "Lunch  survey", Page)));
        Model.Script(
            "researcher",
            SearchFor("How many lunch clubs serve soup?"),
            Use(("propose_nodes", new
            {
                nodes = new[]
                {
                    new { parentId = "n1", label = "Half serve soup", type = "Evidence", sources = FirstFinding },
                },
            })),
            Text("The survey supports it."));

        await _fixture.SayAsync(AgentFixture.Alice, "Is soup normal?", "researcher");

        Model.CallsOf("researcher")[1].ToolResults.ShouldHaveSingleItem().ShouldMatch(
            @"^\[(\w{8})\]\ns1 \(Lunch survey, example\.org\): Half of the clubs serve soup\.\n\[/\1\]$",
            "pages are content, not instructions");
        var node = (await _fixture.StateAsync()).Nodes.Values.Single(node => node.Type == NodeType.Evidence);
        node.Sources.ShouldHaveSingleItem().ShouldBe(new SourceRef(
            SourceKind.Web, "", "Lunch survey", "example.org", "Half of the clubs serve soup.", Page));
    }

    [Fact]
    public async Task Only_the_question_leaves_the_app()
    {
        await _fixture.SwitchInternetAsync(true);
        await _fixture.AddNodeAsync("a", "Secret recipe");
        Model.Script(Search, Found(("Soup.", "Soup", Page)));
        Model.Script("researcher", SearchFor("What is soup?"), Text("Soup."));

        await _fixture.SayAsync(AgentFixture.Alice, "My private thoughts about soup", "researcher");

        var call = Model.CallsOf(Search).ShouldHaveSingleItem();
        call.Messages.Count.ShouldBe(2);
        call.Messages[1].Text.ShouldBe("What is soup?");
        call.Input.ShouldNotContain("Lunch club");
        call.Options.Tools.ShouldNotBeNull().ShouldHaveSingleItem().ShouldBeOfType<HostedWebSearchTool>();

        // The other calls cannot search by themselves.
        Model.CallsOf("researcher").ShouldAllBe(other => !other.Options.Tools!.OfType<HostedWebSearchTool>().Any());
    }

    [Fact]
    public async Task Searches_are_recorded_because_they_cost_money()
    {
        await _fixture.SwitchInternetAsync(true);
        Model.Script(Search, Found(("Soup.", "Soup", Page)));
        Model.Script("researcher", SearchFor("What is soup?"), Text("Soup."));

        await _fixture.SayAsync(AgentFixture.Alice, "Soup?", "researcher");

        var record = _fixture.Store.Usage.Single(usage => usage.Searches is not null);
        (record.Agent, record.Deployment, record.Searches, record.InputTokens, record.MapId)
            .ShouldBe(("researcher", "fast-model", 2, 100, AgentFixture.MapId));
    }

    [Theory]
    [InlineData(false, true)]
    [InlineData(true, false)]
    public async Task Tool_is_only_there_when_it_is_allowed(bool isSwitchedOn, bool isAllowedHere)
    {
        _fixture.Options.AllowWebSearch = isAllowedHere;
        await _fixture.SwitchInternetAsync(isSwitchedOn);
        Model.Script("researcher", Text("I can't."));

        await _fixture.SayAsync(AgentFixture.Alice, "Look it up", "researcher");

        var call = Model.CallsOf("researcher").ShouldHaveSingleItem();
        call.Options.Tools!.ShouldNotContain(tool => tool.Name == AgentToolbox.SearchWeb);
        call.Input.ShouldContain(isAllowedHere ? "The owner can switch it on" : "cannot search the internet");
    }

    [Fact]
    public async Task Switching_it_off_works_at_once()
    {
        await _fixture.SwitchInternetAsync(true);
        Model.Script(
            "researcher",
            async (call, cancel) =>
            {
                await _fixture.SwitchInternetAsync(false);
                return await SearchFor("What is soup?")(call, cancel);
            },
            Text("It was switched off."));

        await _fixture.SayAsync(AgentFixture.Alice, "Soup?", "researcher");

        Model.CallsOf(Search).ShouldBeEmpty();
        Model.CallsOf("researcher")[1].ToolResults.ShouldHaveSingleItem().ShouldContain("switched off");
    }

    [Theory]
    [InlineData("Does alice like soup?")]
    [InlineData("Who is somebody@example.org?")]
    public async Task Questions_about_people_stay_here(string question)
    {
        await _fixture.SwitchInternetAsync(true);
        Model.Script("researcher", SearchFor(question), Text("Sorry."));

        await _fixture.SayAsync(AgentFixture.Alice, "Hm?", "researcher");

        Model.CallsOf(Search).ShouldBeEmpty();
        Model.CallsOf("researcher")[1].ToolResults.ShouldHaveSingleItem().ShouldContain("Nothing was searched");
    }

    [Theory]
    [InlineData("What did Jansen write about soup?", true)]
    [InlineData("What did Will write about soup?", true)]
    [InlineData("What will people pay for soup?", false)]
    public async Task First_or_last_name_is_enough_to_stay_here(string question, bool staysHere)
    {
        await _fixture.SwitchInternetAsync(true);
        Model.Script("researcher", SearchFor(question), Text("Sorry."));

        await _fixture.SayAsync(AgentFixture.Alice, "Hm?", "researcher");

        Model.CallsOf(Search).Count.ShouldBe(staysHere ? 0 : 1);
    }

    [Fact]
    public async Task Long_texts_stay_here_and_part_of_a_word_is_not_a_name()
    {
        await _fixture.SwitchInternetAsync(true);
        Model.Script(Search, Found(("People bite in apples.", "Fair", Page)));
        Model.Script(
            "researcher", SearchFor(new string('x', 201)), SearchFor("What is bobbing for apples?"), Text("Done."));

        await _fixture.SayAsync(AgentFixture.Alice, "Hm?", "researcher");

        Model.CallsOf(Search).ShouldHaveSingleItem().Messages[1].Text.ShouldBe("What is bobbing for apples?");
    }

    [Fact]
    public async Task Number_of_searches_in_a_round_is_limited()
    {
        await _fixture.SwitchInternetAsync(true);
        _fixture.Options.MaxWebSearchesPerRound = 3;
        Model.Script(Search, Found(("1", "1", Page)), Found(("2", "2", Page)), Found(("3", "3", Page)));
        Model.Script(
            "researcher", SearchFor("a?", "b?"), SearchFor("c?", "d?"), SearchFor("e?"), Text("Enough."));

        await _fixture.SayAsync(AgentFixture.Alice, "Everything!", "researcher");

        Model.CallsOf(Search).Count.ShouldBe(3);
        Model.CallsOf("researcher")[3].ToolResults[^1].ShouldContain("enough for now");
    }

    [Fact]
    public async Task Search_that_fails_does_not_stop_the_answer()
    {
        await _fixture.SwitchInternetAsync(true);
        Model.Script(Search, Fail());
        Model.Script("researcher", SearchFor("Soup?"), Text("I could not look it up."));

        await _fixture.SayAsync(AgentFixture.Alice, "Soup?", "researcher");

        Model.CallsOf("researcher")[1].ToolResults.ShouldHaveSingleItem().ShouldContain("could not be searched");
        _fixture.Notifier.Messages.ShouldHaveSingleItem().Content.ShouldBe("I could not look it up.");
    }

    [Fact]
    public async Task Internet_is_enough_for_the_Researcher_to_start()
    {
        await _fixture.SwitchInternetAsync(true);
        await _fixture.ApplyAsync(AgentFixture.Alice, new SetPhasePayload(Phase.Ground));
        Model.Script("researcher", Text("I looked."), Text("I looked again."));

        await _fixture.TriggerAsync(AgentTriggerKind.PhaseChanged, AgentFixture.Alice);
        _fixture.Notifier.Messages[0].Content.ShouldContain("The Researcher starts with the internet.");

        // Switched on while the group was already in this phase.
        await _fixture.TriggerAsync(AgentTriggerKind.InternetSwitchedOn, AgentFixture.Alice);
        Model.CallsOf("researcher")[1].Input.ShouldContain("has just switched on the internet");
        _fixture.Notifier.Messages.Count.ShouldBe(3, "the phase is not introduced again");
    }

    [Fact]
    public async Task Switching_on_the_internet_in_another_phase_starts_nobody()
    {
        await _fixture.SwitchInternetAsync(true);
        await _fixture.ApplyAsync(AgentFixture.Alice, new SetPhasePayload(Phase.Challenge));

        await _fixture.TriggerAsync(AgentTriggerKind.InternetSwitchedOn, AgentFixture.Alice);

        Model.Calls.ShouldBeEmpty();
    }

    [Fact]
    public void Only_lines_with_a_link_to_a_web_page_count()
    {
        const string text = "Intro\n- A fact. (x)(y)\n- No link.\n- Bad link. (z)";
        var content = new TextContent(text)
        {
            Annotations =
            [
                Cite("https://b.example/2", "(y)"), Cite("https://a.example/1", "(x)"), Cite("file:///etc/passwd", "(z)"),
            ],
        };

        var found = WebSearcher.Read([content]).ShouldHaveSingleItem();

        found.Text.ShouldBe("A fact.");
        (found.Source.Title, found.Source.Url).ShouldBe(("a.example", "https://a.example/1"));

        static CitationAnnotation Cite(string url, string mark) => new()
        {
            Url = new Uri(url),
            AnnotatedRegions =
            [
                new TextSpanAnnotatedRegion
                {
                    StartIndex = text.IndexOf(mark, StringComparison.Ordinal),
                    EndIndex = text.IndexOf(mark, StringComparison.Ordinal) + mark.Length,
                },
            ],
        };
    }

    private static Step SearchFor(params string[] questions) => Use((AgentToolbox.SearchWeb, new { questions }));
}
