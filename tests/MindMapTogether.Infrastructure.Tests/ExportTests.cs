extern alias OpenXml;
using System.Text;
using System.Text.Json;
using System.Xml.Linq;
using MindMapTogether.Application;
using MindMapTogether.Application.Export;
using MindMapTogether.Application.Maps;
using MindMapTogether.Application.Security;
using MindMapTogether.Application.Tests.Export;
using MindMapTogether.Application.Tests.InMemory;
using MindMapTogether.Domain.Maps;
using MindMapTogether.Infrastructure.Export;
using OpenXml::DocumentFormat.OpenXml.Packaging;
using OpenXml::DocumentFormat.OpenXml.Validation;
using Word = OpenXml::DocumentFormat.OpenXml.Wordprocessing;

namespace MindMapTogether.Infrastructure.Tests;

/// <summary>The files of an export open correctly and contain what was accepted.</summary>
public sealed class ExportTests
{
    /// <summary>A real PNG of 1 by 1 pixel.</summary>
    private static readonly byte[] Png = Convert.FromBase64String(
        "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mP8z8BQDwAEhQGAhKmMIQAAAABJRU5ErkJggg==");

    private readonly ExportService _exports = new();

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    private static MapReport Report() => MapReport.Create(SampleMap.Map(), SampleMap.State(), SampleMap.Moment);

    [Fact]
    public void Word_report_is_a_valid_document_with_the_Outcome_the_image_and_the_whole_map()
    {
        var file = _exports.Create(Report(), ExportFormat.Word, Png);

        file.FileName.ShouldBe("Coffee bar for cyclists 2026-12-15.docx");
        file.ContentType.ShouldBe("application/vnd.openxmlformats-officedocument.wordprocessingml.document");

        using var document = WordprocessingDocument.Open(new MemoryStream(file.Content), isEditable: false);
        new OpenXmlValidator().Validate(document, Cancel).Select(error => $"{error.Path?.XPath}: {error.Description}")
            .ShouldBeEmpty();

        document.PackageProperties.Title.ShouldBe("Coffee bar: for cyclists?");
        var body = document.MainDocumentPart!.Document!.Body!;
        Headings(body).ShouldBe(
        [
            "Summary", "Key ideas", "Decisions", "Open questions and risks", "Next steps", "The map", "The whole map",
            "Links between ideas", "Sources",
        ]);

        var rows = body.Descendants<Word.TableRow>().Select(row => row.Descendants<Word.TableCell>()
            .Select(cell => cell.InnerText).ToList()).ToList();
        rows.ShouldBe([["Step", "Owner", "Due"], ["Ask the council about the permit", "Sam", "15 January 2027"]]);

        document.MainDocumentPart.ImageParts.ShouldHaveSingleItem();
        var text = body.InnerText;
        text.ShouldContain("Coffee bar: for cyclists?");
        text.ShouldContain("Risk: Rent goes up after year one");
        text.ShouldContain("Fees & <taxes> | 10% *net*");
        text.ShouldContain("3 suggestions were still waiting for review");
        text.ShouldNotContain("Two rainy months");
        text.ShouldNotContain("A drone delivery");
        text.ShouldNotContain("Old idea");
        document.MainDocumentPart.HyperlinkRelationships.ShouldHaveSingleItem().Uri
            .ShouldBe(new Uri("https://example.com/rents"));

        // Markdown in an explanation becomes formatting, and tags are shown.
        text.ShouldContain("Tags: guests");
        text.ShouldNotContain("**");
        body.Descendants<Word.Run>().ShouldContain(run => run.InnerText == "before 9" && run.RunProperties!.Bold != null);
    }

    [Fact]
    public void Word_report_without_an_image_has_no_image_page()
    {
        var file = _exports.Create(Report(), ExportFormat.Word, image: null);

        using var document = WordprocessingDocument.Open(new MemoryStream(file.Content), isEditable: false);
        new OpenXmlValidator().Validate(document, Cancel).ShouldBeEmpty();
        document.MainDocumentPart!.ImageParts.ShouldBeEmpty();
        Headings(document.MainDocumentPart.Document!.Body!).ShouldNotContain("The map");
    }

    [Fact]
    public void Word_report_of_a_new_map_is_valid_too()
    {
        var map = SampleMap.Map();
        var state = MapState.Create(map.TenantId, map.Id, "root", map.Title, SampleMap.Alice, SampleMap.Moment);

        var file = _exports.Create(MapReport.Create(map, state, SampleMap.Moment), ExportFormat.Word, Png);

        using var document = WordprocessingDocument.Open(new MemoryStream(file.Content), isEditable: false);
        new OpenXmlValidator().Validate(document, Cancel).ShouldBeEmpty();
        Headings(document.MainDocumentPart!.Document!.Body!).ShouldBe(["The map", "The whole map"]);
    }

    [Fact]
    public void Image_size_comes_from_the_PNG_header()
    {
        WordExporter.SizeOf(Png).ShouldBe((1, 1));
        WordExporter.SizeOf([0x89, 0x50, 0x4E, 0x47]).ShouldBeNull();
    }

    [Fact]
    public void Markdown_has_the_Outcome_and_the_outline_with_escaped_labels()
    {
        var file = _exports.Create(Report(), ExportFormat.Markdown, image: null);
        var text = Encoding.UTF8.GetString(file.Content);

        file.ContentType.ShouldBe("text/markdown; charset=utf-8");
        text.ShouldStartWith("# Coffee bar: for cyclists?\n");
        text.ShouldContain("> 3 suggestions were still waiting for review. They are not in this export.");
        text.ShouldContain("## Summary\n\nWe looked at who passes.\n\nThe kiosk at the bridge is the best place.\n");
        text.ShouldContain("- Commuters are the main guests: They pass before 9.\n");
        text.ShouldContain("- Risk: Rent goes up after year one\n");
        text.ShouldContain("| Ask the council about the permit | Sam | 15 January 2027 |\n");
        text.ShouldContain("- **Coffee bar for cyclists**\n  - *Question:* Who comes here?\n    - *Group: Riders*\n      - *high priority:* Commuters on the fast route\n");
        text.ShouldContain("Commuters on the fast route\n        *Tags: guests*\n\n        Most pass **before 9**.\n");
        text.ShouldContain("      - Sunday groups\n        *Also under: Money*\n");
        text.ShouldContain(@"Fees & \<taxes\> \| 10% \*net\*");
        text.ShouldContain("- Commuters on the fast route supports Money\n");
        text.ShouldContain("2. [Rents in the city, example.com, found on the internet](<https://example.com/rents>)\n   > Rents rise by 4% a year.\n");
        text.ShouldContain("1. Cycle traffic count.pdf, page 3\n   > 2,400 cyclists pass every working day.\n");
        text.ShouldNotContain("Two rainy months");
        text.ShouldNotContain("\u0001");
    }

    [Fact]
    public void OPML_is_well_formed_and_nested_like_the_map()
    {
        var file = _exports.Create(Report(), ExportFormat.Opml, image: null);

        var opml = XDocument.Load(new MemoryStream(file.Content)).Root.ShouldNotBeNull();
        opml.Attribute("version")!.Value.ShouldBe("2.0");
        opml.Element("head")!.Element("title")!.Value.ShouldBe("Coffee bar: for cyclists?");

        var root = opml.Element("body")!.Elements("outline").ShouldHaveSingleItem();
        root.Attribute("text")!.Value.ShouldBe("Coffee bar for cyclists");
        root.Elements("outline").Select(Text).ShouldBe(["Who comes here?", "Money"]);
        root.Elements("outline").Last().Elements("outline").Select(Text)
            .ShouldBe(["Rent goes up after year one", "Fees & <taxes> | 10% *net*"]);

        var group = root.Elements("outline").First().Elements("outline").ShouldHaveSingleItem();
        Text(group).ShouldBe("Group: Riders");
        group.Elements("outline").Select(Text).ShouldBe(["Commuters on the fast route", "Sunday groups"]);

        var commuters = root.Descendants("outline").Single(element => Text(element) == "Commuters on the fast route");
        commuters.Attribute("_note")!.Value.ShouldBe(
            "high priority\n\nTags: guests\n\nMost pass before 9.\n\nThey want to be quick.");
    }

    [Fact]
    public void Tasks_show_in_every_export()
    {
        var state = SampleMap.State();
        var sunday = state.Nodes[SampleMap.Sunday] with
        {
            Type = NodeType.Action,
            Task = new NodeTask(Done: false, "Sam", new DateOnly(2027, 1, 15)),
        };
        var report = MapReport.Create(SampleMap.Map(), state with { Nodes = state.Nodes.SetItem(sunday.Id, sunday) }, SampleMap.Moment);
        const string Task = "☐ To do · Owner: Sam · Due 15 January 2027";

        Encoding.UTF8.GetString(_exports.Create(report, ExportFormat.Markdown, image: null).Content)
            .ShouldContain($"Sunday groups\n        {Task}\n");
        var opml = XDocument.Load(new MemoryStream(_exports.Create(report, ExportFormat.Opml, image: null).Content));
        opml.Descendants("outline").Single(element => Text(element) == "Sunday groups")
            .Attribute("_note")!.Value.ShouldBe($"Action\n\n{Task}\n\nAlso under: Money");

        using var document = WordprocessingDocument.Open(
            new MemoryStream(_exports.Create(report, ExportFormat.Word, image: null).Content), isEditable: false);
        new OpenXmlValidator().Validate(document, Cancel).ShouldBeEmpty();
        document.MainDocumentPart!.Document!.Body!.InnerText.ShouldContain(Task);
        document.MainDocumentPart!.Document!.Body!.InnerText.ShouldContain("Group: Riders");
        document.MainDocumentPart!.Document!.Body!.InnerText.ShouldContain("Also under: Money");

        // A task stays with a node that is no longer an action, but is not shown.
        var idea = MapReport.Create(
            SampleMap.Map(), state with { Nodes = state.Nodes.SetItem(sunday.Id, sunday with { Type = NodeType.Idea }) }, SampleMap.Moment);
        Encoding.UTF8.GetString(_exports.Create(idea, ExportFormat.Markdown, image: null).Content)
            .ShouldNotContain("To do");
    }

    [Fact]
    public async Task JSON_can_be_imported_again()
    {
        var file = _exports.Create(Report(), ExportFormat.Json, image: null);
        file.ContentType.ShouldBe("application/json");

        var exported = JsonSerializer.Deserialize<MapFile>(file.Content, MapJson.CreateOptions()).ShouldNotBeNull();
        exported.Format.ShouldBe(MapFile.FormatName);
        exported.Version.ShouldBe(MapFile.CurrentVersion);
        exported.Nodes.Count.ShouldBe(7);

        var store = new InMemoryMapStore();
        var result = await new MapImportService(store, TimeProvider.System)
            .ImportAsync(new Importer(), new MemoryStream(file.Content), Cancel);

        result.Error.ShouldBeNull();
        var state = (await store.GetStateAsync("tenant-2", result.Value!.Id, Cancel)).ShouldNotBeNull();
        state.Nodes.Count.ShouldBe(7);
    }

    private static List<string> Headings(Word.Body body) =>
    [
        .. body.Elements<Word.Paragraph>()
            .Where(paragraph => paragraph.ParagraphProperties?.ParagraphStyleId?.Val?.Value == "Heading1")
            .Select(paragraph => paragraph.InnerText),
    ];

    private static string Text(XElement element) => element.Attribute("text")!.Value;

    private sealed class Importer : ICurrentUser
    {
        public string TenantId => "tenant-2";

        public string UserId => "dave";

        public string DisplayName => "Dave";

        public Actor Actor => new(ActorKind.Human, UserId, DisplayName);
    }
}
