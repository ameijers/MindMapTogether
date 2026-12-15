using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using MindMapTogether.Application.Export;
using MindMapTogether.Application.Maps;
using MindMapTogether.Application.Tests.Export;
using MindMapTogether.Application.Tests.InMemory;
using MindMapTogether.Domain.Maps;

namespace MindMapTogether.Application.Tests.Maps;

public sealed class MapImportServiceTests
{
    private static readonly JsonSerializerOptions Json = MapJson.CreateOptions();
    private static readonly TestUser Carol = new("tenant-9", "carol", "Carol");

    private readonly InMemoryMapStore _store = new();
    private readonly MapImportService _service;

    public MapImportServiceTests() => _service = new MapImportService(_store, TimeProvider.System);

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    private static MapFile Exported() =>
        MapFile.From(MapReport.Create(SampleMap.Map(), SampleMap.State(), SampleMap.Moment));

    [Fact]
    public async Task Import_creates_a_new_map_of_the_importer_in_their_own_tenant()
    {
        var map = await ImportAsync(Exported());

        map.Id.ShouldNotBe(SampleMap.MapId);
        map.TenantId.ShouldBe(Carol.TenantId);
        map.OwnerId.ShouldBe(Carol.UserId);
        map.Members.ShouldHaveSingleItem().Role.ShouldBe(MapRole.Owner);
        map.Title.ShouldBe("Coffee bar: for cyclists?");
        map.Goal.ShouldBe("Find out whether a coffee bar pays off.");
        map.OutcomeType.ShouldBe(OutcomeType.BusinessCase);
        map.Phase.ShouldBe(Phase.Challenge);

        (await _store.GetAsync(SampleMap.TenantId, map.Id, Cancel)).ShouldBeNull();
    }

    [Fact]
    public async Task Imported_map_has_the_accepted_content_with_new_ids()
    {
        var map = await ImportAsync(Exported());
        var state = (await _store.GetStateAsync(Carol.TenantId, map.Id, Cancel)).ShouldNotBeNull();

        state.Version.ShouldBe(0);
        state.MapId.ShouldBe(map.Id);
        MapInvariants.FindViolations(state).ShouldBeEmpty();
        state.Nodes.Values.Select(node => node.Label).ShouldBe(
            ["Coffee bar for cyclists", "Who comes here?", "Commuters on the fast route", "Sunday groups", "Money",
                "Rent goes up after year one", "Fees & <taxes> | 10% *net*"],
            ignoreOrder: true);
        state.Nodes.Keys.ShouldNotContain(SampleMap.Commuters);
        state.Nodes.Values.ShouldAllBe(node =>
            node.Status == SuggestionStatus.Accepted && node.CreatedBy.Id == "carol" && node.MapId == map.Id);
        state.ProposedChanges.ShouldBeEmpty();

        var commuters = state.Nodes.Values.Single(node => node.Label.StartsWith("Commuters", StringComparison.Ordinal));
        commuters.Priority.ShouldBe(Priority.High);
        commuters.Tags.ShouldBe(["guests"]);
        commuters.Body.ShouldNotBeNull().ShouldStartWith("Most pass **before 9**.");
        state.Nodes[commuters.ParentId!].Label.ShouldBe("Who comes here?");
        state.ChildrenOf(commuters.ParentId!).Select(node => node.Label).ShouldBe(
            ["Commuters on the fast route", "Sunday groups"]);

        var edge = state.Edges.Values.ShouldHaveSingleItem();
        edge.FromId.ShouldBe(commuters.Id);
        state.Nodes[edge.ToId].Label.ShouldBe("Money");
        state.Nodes[edge.ToId].ManualPosition.ShouldBe(new Position(400, 120));
    }

    [Fact]
    public async Task Sources_keep_their_text_but_not_the_document()
    {
        var map = await ImportAsync(Exported());
        var state = (await _store.GetStateAsync(Carol.TenantId, map.Id, Cancel)).ShouldNotBeNull();

        var rent = state.Nodes.Values.Single(node => node.Type == NodeType.Risk);
        rent.Sources.Count.ShouldBe(2);
        rent.Sources[0].ShouldBe(SampleMap.RentPage);
        rent.Sources[1].ShouldBe(SampleMap.Count with { DocumentId = MapFileSource.ImportedDocumentId });
    }

    [Fact]
    public async Task Outcome_is_imported_as_written_by_the_importer()
    {
        var map = await ImportAsync(Exported());
        var state = (await _store.GetStateAsync(Carol.TenantId, map.Id, Cancel)).ShouldNotBeNull();
        var outcome = state.Outcome;

        outcome.MapId.ShouldBe(map.Id);
        outcome.Summary.ShouldStartWith("We looked at who passes.");
        outcome.SummaryEditedBy.ShouldBe(Carol.Actor);
        var idea = outcome.KeyIdeas.ShouldHaveSingleItem();
        idea.EditedBy.ShouldBe(Carol.Actor);
        state.Nodes[idea.NodeId!].Label.ShouldBe("Commuters on the fast route");
        outcome.Decisions.ShouldHaveSingleItem().Detail.ShouldBe("Most cyclists pass there.");
        outcome.OpenQuestions.ShouldHaveSingleItem().NodeId.ShouldBeNull();
        var step = outcome.NextSteps.ShouldHaveSingleItem();
        step.Owner.ShouldBe("Sam");
        step.DueDate.ShouldBe(new DateOnly(2027, 1, 15));
        state.Nodes[step.NodeId!].Label.ShouldBe("Money");
    }

    [Fact]
    public async Task Export_of_an_imported_map_has_the_same_content()
    {
        var first = Exported();
        var map = await ImportAsync(first);
        var state = (await _store.GetStateAsync(Carol.TenantId, map.Id, Cancel)).ShouldNotBeNull();

        var second = MapFile.From(MapReport.Create(map, state, SampleMap.Moment));

        Normalize(second).ShouldBe(Normalize(first));
    }

    [Fact]
    public async Task Layout_and_tasks_come_along()
    {
        var task = new NodeTask(Done: true, " Sam ", new DateOnly(2027, 2, 1));
        var exported = Exported();
        var file = exported with
        {
            Layout = MapLayout.Radial,
            Nodes = [.. exported.Nodes.Select(node =>
                node.Id == SampleMap.Sunday ? node with { Type = NodeType.Action, Task = task } : node)],
        };

        var map = await ImportAsync(file);
        var state = (await _store.GetStateAsync(Carol.TenantId, map.Id, Cancel)).ShouldNotBeNull();

        map.Settings.Layout.ShouldBe(MapLayout.Radial);
        state.Nodes.Values.Single(node => node.Label == "Sunday groups").Task.ShouldBe(task with { Owner = "Sam" });
        MapFile.From(MapReport.Create(map, state, SampleMap.Moment)).Layout.ShouldBe(MapLayout.Radial);
    }

    [Fact]
    public async Task The_look_of_nodes_comes_along_and_unknown_looks_are_refused()
    {
        var style = new NodeStyle(NodeColor.Teal, NodeIcon.Rocket, NodeShape.Underline);
        var exported = Exported();
        var file = exported with
        {
            Nodes = [.. exported.Nodes.Select(node => node.Id == SampleMap.Sunday ? node with { Style = style } : node)],
        };

        var map = await ImportAsync(file);
        var state = (await _store.GetStateAsync(Carol.TenantId, map.Id, Cancel)).ShouldNotBeNull();
        state.Nodes.Values.Single(node => node.Label == "Sunday groups").Style.ShouldBe(style);

        var wrong = JsonSerializer.Serialize(file, Json).Replace("\"Rocket\"", "\"Unicorn\"", StringComparison.Ordinal);
        (await _service.ImportAsync(Carol, Stream(wrong), Cancel)).Status.ShouldBe(ServiceStatus.Invalid);
    }

    [Fact]
    public async Task Groups_and_extra_parents_come_along_with_new_ids()
    {
        var map = await ImportAsync(Exported());
        var state = (await _store.GetStateAsync(Carol.TenantId, map.Id, Cancel)).ShouldNotBeNull();
        Node Labelled(string label) => state.Nodes.Values.Single(node => node.Label == label);

        Labelled("Sunday groups").ExtraParentIds.ShouldBe([Labelled("Money").Id]);
        var group = Labelled("Who comes here?").Groups.ShouldNotBeNull().ShouldHaveSingleItem();
        group.Label.ShouldBe("Riders");
        group.Color.ShouldBe(NodeColor.Teal);
        group.Id.ShouldNotBe("group-1");
        group.NodeIds.ShouldBe([Labelled("Commuters on the fast route").Id, Labelled("Sunday groups").Id]);
    }

    [Fact]
    public async Task Wrong_groups_and_extra_parents_are_refused()
    {
        var exported = Exported();
        MapFile With(string id, Func<MapFileNode, MapFileNode> change) =>
            exported with { Nodes = [.. exported.Nodes.Select(node => node.Id == id ? change(node) : node)] };
        var riders = new MapFileGroup("Riders", NodeColor.Teal, [SampleMap.Commuters]);
        MapFile[] wrong =
        [
            // Under a node that is not there, under its own parent again, under itself, and too often.
            With(SampleMap.Sunday, node => node with { ExtraParentIds = ["nowhere"] }),
            With(SampleMap.Sunday, node => node with { ExtraParentIds = [SampleMap.Question] }),
            With(SampleMap.Sunday, node => node with { ExtraParentIds = [SampleMap.Sunday] }),
            With(SampleMap.Sunday, node => node with { ExtraParentIds = [SampleMap.Money, SampleMap.Money] }),
            With(SampleMap.Fees, node => node with
            {
                ExtraParentIds = [SampleMap.Root, SampleMap.Question, SampleMap.Commuters, SampleMap.Sunday, SampleMap.Rent, "x"],
            }),

            // A loop: Money is under Sunday groups, which is under Money.
            With(SampleMap.Money, node => node with { ExtraParentIds = [SampleMap.Sunday] }),

            // A group with a member that is not a child, without members, without a name, or twice.
            With(SampleMap.Question, node => node with { Groups = [riders with { NodeIds = [SampleMap.Rent] }] }),
            With(SampleMap.Question, node => node with { Groups = [riders with { NodeIds = [] }] }),
            With(SampleMap.Question, node => node with { Groups = [riders with { Label = " " }] }),
            With(SampleMap.Question, node => node with { Groups = [riders, riders] }),
        ];

        foreach (var file in wrong)
        {
            (await _service.ImportAsync(Carol, Stream(JsonSerializer.Serialize(file, Json)), Cancel))
                .Status.ShouldBe(ServiceStatus.Invalid);
        }

        _store.MapCount.ShouldBe(0);
    }

    [Fact]
    public async Task A_file_from_before_layouts_is_balanced()
    {
        var file = JsonNode.Parse(JsonSerializer.Serialize(Exported(), Json))!.AsObject();
        file.Remove("layout");

        (await ImportAsync(file.ToJsonString())).Settings.Layout.ShouldBe(MapLayout.Balanced);
    }

    [Fact]
    public async Task Only_actions_can_be_tasks()
    {
        var exported = Exported();
        MapFile[] wrong =
        [
            exported with
            {
                Nodes = [.. exported.Nodes.Select(node =>
                    node.Id == SampleMap.Sunday ? node with { Task = new NodeTask(false, "Sam", null) } : node)],
            },
            exported with
            {
                Nodes = [.. exported.Nodes.Select(node => node.Id == SampleMap.Sunday
                    ? node with { Type = NodeType.Action, Task = new NodeTask(false, new string('x', 201), null) }
                    : node)],
            },
        ];

        foreach (var file in wrong)
        {
            (await _service.ImportAsync(Carol, Stream(JsonSerializer.Serialize(file, Json)), Cancel))
                .Status.ShouldBe(ServiceStatus.Invalid);
        }
    }

    [Fact]
    public async Task A_file_that_is_not_JSON_is_refused()
    {
        var result = await _service.ImportAsync(Carol, Stream("<opml/>"), Cancel);

        result.Status.ShouldBe(ServiceStatus.Invalid);
        result.Error.ShouldBe("This is not a map that was exported from MindMapTogether.");
        _store.MapCount.ShouldBe(0);
    }

    [Theory]
    [InlineData("format", "\"something-else\"", "not a map that was exported")]
    [InlineData("version", "2", "newer version")]
    [InlineData("version", "0", "not supported")]
    [InlineData("title", "\"\"", "title")]
    [InlineData("phase", "\"Dreaming\"", "not a map that was exported")]
    [InlineData("layout", "\"Sideways\"", "not a map that was exported")]
    [InlineData("nodes", "[]", "at most")]
    [InlineData("rootNodeId", "\"who\"", "one root node")]
    public async Task A_file_with_wrong_values_is_refused(string property, string value, string reason)
    {
        var file = JsonNode.Parse(JsonSerializer.Serialize(Exported(), Json))!.AsObject();
        file[property] = JsonNode.Parse(value);

        var result = await _service.ImportAsync(Carol, Stream(file.ToJsonString()), Cancel);

        result.Status.ShouldBe(ServiceStatus.Invalid);
        result.Error.ShouldNotBeNull().ShouldContain(reason);
        _store.MapCount.ShouldBe(0);
    }

    [Fact]
    public async Task A_missing_part_is_refused()
    {
        var file = JsonNode.Parse(JsonSerializer.Serialize(Exported(), Json))!.AsObject();
        file.Remove("outcome");

        (await _service.ImportAsync(Carol, Stream(file.ToJsonString()), Cancel)).Status.ShouldBe(ServiceStatus.Invalid);
    }

    [Fact]
    public async Task Labels_and_texts_have_the_same_limits_as_on_a_map()
    {
        var exported = Exported();
        MapFile[] wrong =
        [
            exported with { Nodes = [.. exported.Nodes.Select((node, i) => i == 2 ? node with { Label = new string('x', 201) } : node)] },
            exported with { Nodes = [.. exported.Nodes.Select((node, i) => i == 2 ? node with { Body = new string('x', 4_001) } : node)] },
            exported with { Nodes = [.. exported.Nodes.Select((node, i) => i == 2 ? node with { Label = " " } : node)] },
            exported with { Nodes = [.. exported.Nodes.Select((node, i) => i == 2 ? node with { Tags = [new string('x', 201)] } : node)] },
            exported with { Goal = new string('x', 4_001) },
            exported with { Outcome = exported.Outcome with { Summary = new string('x', 4_001) } },
            exported with { Outcome = exported.Outcome with { KeyIdeas = [new MapFileOutcomeItem(" ", null, null)] } },
        ];

        foreach (var file in wrong)
        {
            (await _service.ImportAsync(Carol, Stream(JsonSerializer.Serialize(file, Json)), Cancel))
                .Status.ShouldBe(ServiceStatus.Invalid);
        }

        _store.MapCount.ShouldBe(0);
    }

    [Fact]
    public async Task The_tree_must_be_complete()
    {
        var exported = Exported();
        var nodes = exported.Nodes;
        MapFile[] wrong =
        [
            // A parent that is not in the file.
            exported with { Nodes = [.. nodes.Select(node => node.Id == SampleMap.Sunday ? node with { ParentId = "nowhere" } : node)] },

            // Two nodes that are each other's parent, apart from the root.
            exported with
            {
                Nodes =
                [
                    .. nodes.Select(node => node.Id switch
                    {
                        SampleMap.Question => node with { ParentId = SampleMap.Commuters },
                        _ => node,
                    }),
                ],
            },

            // The same id twice.
            exported with { Nodes = [.. nodes, nodes[^1]] },

            // A link to a node that is not there, and a link from a node to itself.
            exported with { Links = [new MapFileLink(SampleMap.Sunday, "nowhere", RelationType.Supports)] },
            exported with { Links = [new MapFileLink(SampleMap.Sunday, SampleMap.Sunday, RelationType.Supports)] },
        ];

        foreach (var file in wrong)
        {
            (await _service.ImportAsync(Carol, Stream(JsonSerializer.Serialize(file, Json)), Cancel))
                .Status.ShouldBe(ServiceStatus.Invalid);
        }

        _store.MapCount.ShouldBe(0);
    }

    [Fact]
    public async Task Only_web_addresses_are_kept_as_links_of_sources()
    {
        var exported = Exported();
        var file = exported with
        {
            Nodes =
            [
                .. exported.Nodes.Select(node => node.Id == SampleMap.Sunday
                    ? node with { Sources = [new MapFileSource(SourceKind.Web, "Bad", null, null, "javascript:alert(1)")] }
                    : node),
            ],
        };

        (await _service.ImportAsync(Carol, Stream(JsonSerializer.Serialize(file, Json)), Cancel))
            .Status.ShouldBe(ServiceStatus.Invalid);
    }

    [Fact]
    public async Task A_map_has_a_maximum_number_of_nodes()
    {
        var exported = Exported();
        var file = exported with
        {
            Nodes =
            [
                .. exported.Nodes,
                .. Enumerable.Range(0, MapImportService.MaxNodes).Select(i => new MapFileNode(
                    $"extra-{i}", SampleMap.Root, $"Idea {i}", null, NodeType.Idea, null, [], [], null)),
            ],
        };

        var result = await _service.ImportAsync(Carol, Stream(JsonSerializer.Serialize(file, Json)), Cancel);

        result.Status.ShouldBe(ServiceStatus.Invalid);
        result.Error.ShouldNotBeNull().ShouldContain($"at most {MapImportService.MaxNodes} nodes");
    }

    [Fact]
    public async Task A_file_that_is_too_large_is_refused_without_reading_all_of_it()
    {
        var content = new byte[MapImportService.MaxFileBytes + 1];

        var result = await _service.ImportAsync(Carol, new MemoryStream(content), Cancel);

        result.Status.ShouldBe(ServiceStatus.Invalid);
        result.Error.ShouldNotBeNull().ShouldContain("too large");
    }

    private Task<Map> ImportAsync(MapFile file) => ImportAsync(JsonSerializer.Serialize(file, Json));

    private async Task<Map> ImportAsync(string json)
    {
        var result = await _service.ImportAsync(Carol, Stream(json), Cancel);
        result.Error.ShouldBeNull();
        return result.Value.ShouldNotBeNull();
    }

    private static MemoryStream Stream(string text) => new(Encoding.UTF8.GetBytes(text));

    /// <summary>The content of a file, with its own ids replaced by their place in the file.</summary>
    private static string Normalize(MapFile file)
    {
        var places = file.Nodes.Select((node, i) => (node.Id, i)).ToDictionary(pair => pair.Id, pair => $"n{pair.i}");
        string? Place(string? id) => id is null ? null : places.GetValueOrDefault(id, "?");

        var normal = file with
        {
            ExportedAt = default,
            RootNodeId = Place(file.RootNodeId)!,
            Nodes =
            [
                .. file.Nodes.Select(node => node with
                {
                    Id = Place(node.Id)!,
                    ParentId = Place(node.ParentId),
                    ExtraParentIds = node.ExtraParentIds?.Select(id => Place(id)!).ToList(),
                    Groups = node.Groups?.Select(group => group with { NodeIds = [.. group.NodeIds.Select(id => Place(id)!)] }).ToList(),
                }),
            ],
            Links = [.. file.Links.Select(link => link with { FromId = Place(link.FromId)!, ToId = Place(link.ToId)! })],
            Outcome = file.Outcome with
            {
                KeyIdeas = [.. file.Outcome.KeyIdeas.Select(item => item with { NodeId = Place(item.NodeId) })],
                Decisions = [.. file.Outcome.Decisions.Select(item => item with { NodeId = Place(item.NodeId) })],
                OpenQuestions = [.. file.Outcome.OpenQuestions.Select(item => item with { NodeId = Place(item.NodeId) })],
                NextSteps = [.. file.Outcome.NextSteps.Select(step => step with { NodeId = Place(step.NodeId) })],
            },
        };
        return JsonSerializer.Serialize(normal, Json);
    }
}
