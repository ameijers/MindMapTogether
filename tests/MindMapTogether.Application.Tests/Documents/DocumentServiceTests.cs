using MindMapTogether.Application.Documents;
using MindMapTogether.Domain.Documents;
using static MindMapTogether.Application.Tests.Documents.DocumentFixture;

namespace MindMapTogether.Application.Tests.Documents;

public sealed class DocumentServiceTests
{
    private readonly DocumentFixture _fixture = new();

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    private DocumentService Service => _fixture.Service;

    [Fact]
    public async Task File_is_stored_and_waits_to_be_read()
    {
        var document = (await _fixture.UploadAsync(Bob, @"C:\secret\folder\no" + "\u0007" + "tes.md")).Value.ShouldNotBeNull();

        document.Title.ShouldBe("notes.md");
        document.Format.ShouldBe(DocumentFormat.Markdown);
        document.Status.ShouldBe(DocumentStatus.Processing);
        document.AddedBy.ShouldBe(Bob.Actor);
        document.TenantId.ShouldBe(Bob.TenantId);
        _fixture.TakeTasks().ShouldHaveSingleItem().DocumentId.ShouldBe(document.Id);
        _fixture.Changes.ShouldHaveSingleItem().Status.ShouldBe(DocumentStatus.Processing);
    }

    [Fact]
    public async Task Only_owners_and_editors_can_change_documents_and_everybody_on_the_map_can_read_them()
    {
        var id = _fixture.Documents.AddReady(Alice.TenantId, MapId, "Survey", "Text").Id;

        foreach (var (user, change, read) in new[]
        {
            (Victor, ServiceStatus.Forbidden, ServiceStatus.Ok),
            (Stranger, ServiceStatus.NotFound, ServiceStatus.NotFound),
        })
        {
            (await _fixture.UploadAsync(user)).Status.ShouldBe(change);
            (await Service.AddLinkAsync(user, MapId, "https://example.com", Cancel)).Status.ShouldBe(change);
            (await Service.ReadAgainAsync(user, MapId, id, Cancel)).Status.ShouldBe(change);
            (await Service.GetForDraftAsync(user, MapId, id, Cancel)).Status.ShouldBe(change);
            (await Service.DeleteAsync(user, MapId, id, Cancel)).Status.ShouldBe(change);
            (await Service.ListAsync(user, MapId, Cancel)).Status.ShouldBe(read);
            (await Service.GetTextAsync(user, MapId, id, Cancel)).Status.ShouldBe(read);
        }

        (await _fixture.OnlyDocumentAsync()).Id.ShouldBe(id);
    }

    [Fact]
    public async Task Another_tenant_with_the_same_map_id_sees_and_changes_nothing()
    {
        await _fixture.UploadAsync(Alice);
        await _fixture.WorkAsync();
        var id = (await _fixture.OnlyDocumentAsync()).Id;

        (await Service.ListAsync(Intruder, MapId, Cancel)).Value.ShouldBeEmpty();
        (await Service.GetTextAsync(Intruder, MapId, id, Cancel)).Status.ShouldBe(ServiceStatus.NotFound);
        (await Service.GetFileAsync(Intruder, MapId, id, Cancel)).Status.ShouldBe(ServiceStatus.NotFound);
        (await Service.ReadAgainAsync(Intruder, MapId, id, Cancel)).Status.ShouldBe(ServiceStatus.NotFound);
        (await Service.GetForDraftAsync(Intruder, MapId, id, Cancel)).Status.ShouldBe(ServiceStatus.NotFound);
        (await Service.DeleteAsync(Intruder, MapId, id, Cancel)).Status.ShouldBe(ServiceStatus.NotFound);
        (await _fixture.Library.ReadAsync(Intruder.TenantId, MapId, id, Cancel)).ShouldBeNull();
        (await _fixture.Library.SearchAsync(Intruder.TenantId, MapId, "food", 5, Cancel)).ShouldBeEmpty();
        (await _fixture.Library.SearchAsync(Alice.TenantId, MapId, "food", 5, Cancel)).ShouldHaveSingleItem();
    }

    [Fact]
    public async Task File_that_is_too_large_is_refused_and_not_stored()
    {
        (await _fixture.UploadAsync(Alice, content: new string('x', 1024 * 1024))).Status.ShouldBe(ServiceStatus.Ok);

        var refused = await _fixture.UploadAsync(Alice, content: new string('x', (1024 * 1024) + 1));

        refused.Status.ShouldBe(ServiceStatus.Invalid);
        refused.Error.ShouldNotBeNull().ShouldContain("1 MB");
        _fixture.Documents.OriginalCount.ShouldBe(1);
    }

    [Fact]
    public async Task File_of_another_type_is_refused()
    {
        var refused = await _fixture.UploadAsync(Alice, "report.pdf", "\0\u0001\u0002");

        refused.Error.ShouldNotBeNull().ShouldContain("not supported");
        _fixture.Documents.OriginalCount.ShouldBe(0);
    }

    [Fact]
    public async Task Map_has_a_maximum_number_of_documents()
    {
        for (var i = 0; i < _fixture.Limits.MaxDocumentsPerMap; i++)
        {
            (await _fixture.UploadAsync(Alice)).Status.ShouldBe(ServiceStatus.Ok);
        }

        (await _fixture.UploadAsync(Alice)).Error.ShouldNotBeNull().ShouldContain("at most 3");
        (await Service.AddLinkAsync(Alice, MapId, "https://example.com", Cancel)).Status.ShouldBe(ServiceStatus.Invalid);
    }

    [Fact]
    public async Task Link_is_stored_without_its_fragment_and_only_once()
    {
        var link = (await Service.AddLinkAsync(
            Alice, MapId, " https://example.com/guide/?page=2#costs ", Cancel)).Value.ShouldNotBeNull();

        link.Url.ShouldBe("https://example.com/guide/?page=2");
        link.Title.ShouldBe("example.com/guide");
        link.Kind.ShouldBe(DocumentKind.Link);
        (await Service.AddLinkAsync(Alice, MapId, "https://example.com/guide/?page=2", Cancel))
            .Error.ShouldNotBeNull().ShouldContain("already");
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("example.com")]
    [InlineData("/etc/passwd")]
    [InlineData("file:///etc/passwd")]
    [InlineData("ftp://example.com")]
    [InlineData("javascript:alert(1)")]
    [InlineData("https://user:secret@example.com")]
    public async Task Other_addresses_are_refused(string? url) =>
        (await Service.AddLinkAsync(Alice, MapId, url, Cancel)).Status.ShouldBe(ServiceStatus.Invalid);

    [Fact]
    public async Task Nothing_can_be_added_when_the_services_are_not_set_up()
    {
        _fixture.Documents.IsAvailable = false;

        Service.IsAvailable.ShouldBeFalse();
        (await _fixture.UploadAsync(Alice)).Error.ShouldNotBeNull().ShouldContain("not set up");
        (await Service.AddLinkAsync(Alice, MapId, "https://example.com", Cancel)).Status.ShouldBe(ServiceStatus.Invalid);
        _fixture.Documents.AddReady(Alice.TenantId, MapId, "Survey", "Text");
        (await _fixture.Library.ListAsync(Alice.TenantId, MapId, Cancel)).ShouldBeEmpty();
    }

    [Fact]
    public async Task Deleted_document_is_gone_at_once_and_its_content_follows()
    {
        await _fixture.UploadAsync(Alice);
        await _fixture.WorkAsync();
        var id = (await _fixture.OnlyDocumentAsync()).Id;

        (await Service.DeleteAsync(Bob, MapId, id, Cancel)).Status.ShouldBe(ServiceStatus.Ok);

        _fixture.Changes[^1].Status.ShouldBeNull();
        (await Service.GetTextAsync(Alice, MapId, id, Cancel)).Status.ShouldBe(ServiceStatus.NotFound);
        (await _fixture.Library.SearchAsync(Alice.TenantId, MapId, "food", 5, Cancel)).ShouldBeEmpty();
        await _fixture.WorkAsync();
        _fixture.Documents.OriginalCount.ShouldBe(0);
        _fixture.Documents.TextCount.ShouldBe(0);
        _fixture.Documents.IndexedCount.ShouldBe(0);
    }

    [Fact]
    public async Task File_can_be_downloaded_as_it_was()
    {
        var id = (await _fixture.UploadAsync(Alice, "plan.md", "The plan")).Value.ShouldNotBeNull().Id;

        var file = (await Service.GetFileAsync(Victor, MapId, id, Cancel)).Value.ShouldNotBeNull();

        file.FileName.ShouldBe("plan.md");
        file.Content.ShouldBe("The plan"u8.ToArray());
    }

    [Fact]
    public async Task Opening_the_list_continues_what_was_not_finished()
    {
        await _fixture.UploadAsync(Alice);
        var task = _fixture.TakeTasks().ShouldHaveSingleItem();

        await Service.ListAsync(Victor, MapId, Cancel);
        _fixture.TakeTasks().ShouldBeEmpty("it is still being read");

        // As after a restart.
        _fixture.Backlog.Finished(task);
        await Service.ListAsync(Victor, MapId, Cancel);
        _fixture.TakeTasks().ShouldBe([task]);
    }
}
