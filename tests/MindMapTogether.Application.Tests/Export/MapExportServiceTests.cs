using MindMapTogether.Application.Export;
using MindMapTogether.Application.Security;
using MindMapTogether.Application.Tests.InMemory;
using static MindMapTogether.Application.Tests.Export.SampleMap;

namespace MindMapTogether.Application.Tests.Export;

public sealed class MapExportServiceTests
{
    private static readonly byte[] Png = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 1, 2, 3];

    private readonly InMemoryMapStore _store = new();
    private readonly FakeExports _exports = new();
    private readonly MapExportService _service;

    public MapExportServiceTests()
    {
        _store.Add(Map(), State());
        _service = new MapExportService(new MapAuthorization(_store), _store, _exports, TimeProvider.System);
    }

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData("alice")]
    [InlineData("bob")]
    public async Task Everybody_on_the_map_can_export_it_Viewers_too(string userId)
    {
        var result = await _service.ExportAsync(new TestUser(userId), MapId, ExportFormat.Markdown, null, Cancel);

        result.Status.ShouldBe(ServiceStatus.Ok);
        _exports.Report.ShouldNotBeNull().Map.Id.ShouldBe(MapId);
    }

    [Fact]
    public async Task Somebody_who_is_not_on_the_map_cannot_export_it()
    {
        var result = await _service.ExportAsync(new TestUser("eve"), MapId, ExportFormat.Json, null, Cancel);

        result.Status.ShouldBe(ServiceStatus.NotFound);
        _exports.Report.ShouldBeNull();
    }

    [Fact]
    public async Task A_map_of_another_tenant_does_not_exist()
    {
        var stranger = new TestUser("tenant-2", "alice", "Alice");

        var result = await _service.ExportAsync(stranger, MapId, ExportFormat.Json, null, Cancel);

        result.Status.ShouldBe(ServiceStatus.NotFound);
        _exports.Report.ShouldBeNull();
    }

    [Fact]
    public async Task The_image_must_be_a_PNG()
    {
        using var jpeg = new MemoryStream([0xFF, 0xD8, 0xFF, 0xE0, 1, 2, 3]);

        var result = await _service.ExportAsync(new TestUser("alice"), MapId, ExportFormat.Word, jpeg, Cancel);

        result.Status.ShouldBe(ServiceStatus.Invalid);
        _exports.Report.ShouldBeNull();
    }

    [Fact]
    public async Task The_image_has_a_maximum_size()
    {
        var large = new byte[MapExportService.MaxImageBytes + 1];
        Png.CopyTo(large, 0);
        using var image = new MemoryStream(large);

        var result = await _service.ExportAsync(new TestUser("alice"), MapId, ExportFormat.Word, image, Cancel);

        result.Status.ShouldBe(ServiceStatus.Invalid);
    }

    [Fact]
    public async Task The_image_only_goes_into_a_Word_report()
    {
        using (var image = new MemoryStream(Png))
        {
            await _service.ExportAsync(new TestUser("alice"), MapId, ExportFormat.Word, image, Cancel);
        }

        _exports.Image.ShouldBe(Png);

        using (var image = new MemoryStream(Png))
        {
            await _service.ExportAsync(new TestUser("alice"), MapId, ExportFormat.Markdown, image, Cancel);
        }

        _exports.Image.ShouldBeNull();
    }

    [Fact]
    public async Task An_empty_image_means_a_report_without_one()
    {
        using var empty = new MemoryStream();

        var result = await _service.ExportAsync(new TestUser("alice"), MapId, ExportFormat.Word, empty, Cancel);

        result.Status.ShouldBe(ServiceStatus.Ok);
        _exports.Image.ShouldBeNull();
    }

    private sealed class FakeExports : IExportService
    {
        public MapReport? Report { get; private set; }

        public byte[]? Image { get; private set; }

        public ExportFile Create(MapReport report, ExportFormat format, byte[]? image)
        {
            Report = report;
            Image = image;
            return new ExportFile("map.txt", "text/plain", [1]);
        }
    }
}
