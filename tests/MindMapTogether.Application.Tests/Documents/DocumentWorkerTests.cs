using System.Text;
using MindMapTogether.Domain.Chat;
using MindMapTogether.Domain.Documents;
using MindMapTogether.Domain.Maps;
using static MindMapTogether.Application.Tests.Documents.DocumentFixture;

namespace MindMapTogether.Application.Tests.Documents;

public sealed class DocumentWorkerTests
{
    private const string Url = "https://example.com/guide";

    private readonly DocumentFixture _fixture = new();

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Document_becomes_ready_and_searchable_and_the_chat_says_so()
    {
        await _fixture.UploadAsync(Alice);
        await _fixture.WorkAsync();

        var document = await _fixture.OnlyDocumentAsync();
        document.Status.ShouldBe(DocumentStatus.Ready);
        document.HasText().ShouldBeTrue();
        _fixture.Changes[^1].Status.ShouldBe(DocumentStatus.Ready);

        var found = (await _fixture.Library.SearchAsync(Alice.TenantId, MapId, "food", 5, Cancel)).ShouldHaveSingleItem();
        found.Source.ShouldBe(new SourceRef(
            SourceKind.Document, document.Id, "notes.md", "Notes", "# Notes\n\nWarm food.", null, "p1"));

        var message = _fixture.Messages.ShouldHaveSingleItem();
        message.Kind.ShouldBe(MessageKind.System);
        message.DocumentId.ShouldBe(document.Id);
        message.Content.ShouldContain("notes.md");
    }

    [Fact]
    public async Task Pages_and_tokens_are_recorded_for_who_added_the_document()
    {
        _fixture.Documents.PaidPages = 12;
        await _fixture.UploadAsync(Bob, "report.pdf", "%PDF-1.7 text");
        await _fixture.WorkAsync();

        _fixture.Store.Usage.Select(record => (record.UserId, record.Deployment, record.Pages, record.InputTokens)).ShouldBe(
            [("bob", "content-understanding", 12, 0), ("bob", "embedding-model", null, 100)]);
    }

    [Fact]
    public async Task Nothing_is_read_when_the_budget_of_the_map_is_used_up()
    {
        _fixture.Documents.PaidPages = 10;
        await _fixture.UploadAsync(Alice, "first.pdf", "%PDF-1.7 text");
        await _fixture.WorkAsync();
        _fixture.Usage[^1].MapCost.ShouldBe(10m);

        await _fixture.UploadAsync(Bob, "second.pdf", "%PDF-1.7 other");
        await _fixture.WorkAsync();

        _fixture.Changes[^1].Status.ShouldBe(DocumentStatus.Failed);
        _fixture.Changes[^1].Error.ShouldNotBeNull().ShouldContain("budget of €10.00. alice can raise it");
        _fixture.Store.Usage.Sum(record => record.Pages).ShouldBe(10);

        await _fixture.Maps.UpdateAsync(Alice, MapId, new Application.Maps.MapUpdate(MapBudget: 100m), Cancel);
        await _fixture.Service.ReadAgainAsync(Bob, MapId, _fixture.Changes[^1].DocumentId, Cancel);
        await _fixture.WorkAsync();
        _fixture.Changes[^1].Status.ShouldBe(DocumentStatus.Ready);
    }

    [Fact]
    public async Task Link_gets_the_title_and_the_text_of_the_page()
    {
        _fixture.Documents.Website[Url] = new(Encoding.UTF8.GetBytes("Welcome"), "text/html; charset=utf-8");
        await _fixture.Service.AddLinkAsync(Alice, MapId, Url, Cancel);
        await _fixture.WorkAsync();

        var document = await _fixture.OnlyDocumentAsync();
        document.Title.ShouldBe("Title of the page");
        document.Format.ShouldBe(DocumentFormat.WebPage);
        (await _fixture.Library.SearchAsync(Alice.TenantId, MapId, "x", 5, Cancel))
            .ShouldHaveSingleItem().Source.ShouldBe(
                new SourceRef(SourceKind.Web, document.Id, "Title of the page", null, "Welcome", Url, "p1"));
    }

    [Theory]
    [InlineData("%PDF-1.7 text", "application/pdf", DocumentFormat.Pdf)]
    [InlineData("%PDF-1.7 text", null, DocumentFormat.Pdf)]
    [InlineData("# Title", "text/markdown", DocumentFormat.Markdown)]
    [InlineData("Plain", "text/plain", DocumentFormat.Text)]
    public async Task Link_to_a_file_is_read_as_that_file(string content, string? type, DocumentFormat expected)
    {
        _fixture.Documents.Website[Url] = new(Encoding.UTF8.GetBytes(content), type);
        await _fixture.Service.AddLinkAsync(Alice, MapId, Url, Cancel);
        await _fixture.WorkAsync();

        (await _fixture.OnlyDocumentAsync()).Format.ShouldBe(expected);
    }

    [Fact]
    public async Task Failure_is_explained_and_can_be_tried_again()
    {
        await _fixture.Service.AddLinkAsync(Alice, MapId, Url, Cancel);
        await _fixture.WorkAsync();

        var failed = await _fixture.OnlyDocumentAsync();
        failed.Status.ShouldBe(DocumentStatus.Failed);
        failed.Error.ShouldBe("This page does not exist.");
        _fixture.Messages.ShouldBeEmpty();

        _fixture.Documents.Website[Url] = new("Now it does"u8.ToArray(), "text/html");
        (await _fixture.Service.ReadAgainAsync(Bob, MapId, failed.Id, Cancel)).Status.ShouldBe(ServiceStatus.Ok);
        await _fixture.WorkAsync();
        (await _fixture.OnlyDocumentAsync()).ShouldSatisfyAllConditions(
            document => document.Status.ShouldBe(DocumentStatus.Ready), document => document.Error.ShouldBeNull());
    }

    [Fact]
    public async Task Unexpected_error_is_not_shown_to_people()
    {
        _fixture.Documents.WhileReading = _ => throw new InvalidOperationException("Internal address 10.0.0.1");
        await _fixture.UploadAsync(Alice);
        await _fixture.WorkAsync();

        var document = await _fixture.OnlyDocumentAsync();
        document.Status.ShouldBe(DocumentStatus.Failed);
        document.Error.ShouldNotBeNull().ShouldNotContain("10.0.0.1");
    }

    [Fact]
    public async Task Earlier_text_stays_when_reading_again_fails()
    {
        _fixture.Documents.Website[Url] = new("First version"u8.ToArray(), "text/html");
        await _fixture.Service.AddLinkAsync(Alice, MapId, Url, Cancel);
        await _fixture.WorkAsync();
        var id = (await _fixture.OnlyDocumentAsync()).Id;

        _fixture.Documents.Website.Clear();
        await _fixture.Service.ReadAgainAsync(Alice, MapId, id, Cancel);
        (await _fixture.Library.ListAsync(Alice.TenantId, MapId, Cancel)).ShouldHaveSingleItem();
        await _fixture.WorkAsync();

        var document = await _fixture.OnlyDocumentAsync();
        document.Status.ShouldBe(DocumentStatus.Ready);
        document.Error.ShouldBe("This page does not exist.");
        (await _fixture.Service.GetTextAsync(Victor, MapId, id, Cancel))
            .Value.ShouldNotBeNull().Passages.ShouldHaveSingleItem().Text.ShouldBe("First version");
        _fixture.Messages.Count.ShouldBe(1, "the chat only says it the first time");
    }

    [Fact]
    public async Task Document_without_text_fails()
    {
        await _fixture.UploadAsync(Alice, content: " \n ");
        await _fixture.WorkAsync();

        (await _fixture.OnlyDocumentAsync()).Error.ShouldBe("There is no text in this document.");
    }

    [Fact]
    public async Task Long_document_says_that_only_the_first_part_was_read()
    {
        _fixture.Documents.IsTruncated = true;
        await _fixture.UploadAsync(Alice);
        await _fixture.WorkAsync();

        (await _fixture.OnlyDocumentAsync()).IsTruncated.ShouldBeTrue();
        _fixture.Messages.ShouldHaveSingleItem().Content.ShouldContain("only the first part");
    }

    [Fact]
    public async Task Reading_has_a_time_limit()
    {
        _fixture.Limits.MaxReadTime = TimeSpan.FromMilliseconds(20);
        _fixture.Documents.WhileReading = cancellationToken => Task.Delay(Timeout.Infinite, cancellationToken);
        await _fixture.UploadAsync(Alice);
        await _fixture.WorkAsync();

        (await _fixture.OnlyDocumentAsync()).Error.ShouldNotBeNull().ShouldContain("too long");
    }

    [Fact]
    public async Task Document_that_never_finishes_is_given_up()
    {
        // As when the application stops each time while it reads this document.
        var added = (await _fixture.UploadAsync(Alice)).Value.ShouldNotBeNull();
        await _fixture.Documents.UpdateAsync(Alice.TenantId, added with { Attempts = 3 }, Cancel);

        await _fixture.WorkAsync();

        (await _fixture.OnlyDocumentAsync()).Status.ShouldBe(DocumentStatus.Failed);
    }

    [Fact]
    public async Task Nothing_stays_behind_of_a_document_that_is_deleted_while_it_is_read()
    {
        var id = (await _fixture.UploadAsync(Alice)).Value.ShouldNotBeNull().Id;
        var read = _fixture.TakeTasks().ShouldHaveSingleItem();
        _fixture.Documents.WhileReading = async _ =>
        {
            await _fixture.Service.DeleteAsync(Alice, MapId, id, Cancel);
            await _fixture.WorkAsync();
        };

        await _fixture.Worker.RunAsync(read, Cancel);
        await _fixture.WorkAsync();

        _fixture.Documents.OriginalCount.ShouldBe(0);
        _fixture.Documents.TextCount.ShouldBe(0);
        _fixture.Documents.IndexedCount.ShouldBe(0);
        _fixture.Messages.ShouldBeEmpty();
        _fixture.Changes[^1].Status.ShouldBeNull();
    }

    [Fact]
    public async Task Deleting_a_map_removes_its_documents_and_not_those_of_another_tenant()
    {
        await _fixture.UploadAsync(Alice);
        await _fixture.UploadAsync(Alice);
        await _fixture.UploadAsync(Intruder);
        await _fixture.WorkAsync();

        await _fixture.Maps.DeleteAsync(Alice, MapId, Cancel);
        await _fixture.WorkAsync();

        (await _fixture.Documents.ListAsync(Alice.TenantId, MapId, Cancel)).ShouldBeEmpty();
        (await _fixture.Documents.ListAsync(Intruder.TenantId, MapId, Cancel)).ShouldHaveSingleItem();
        _fixture.Documents.OriginalCount.ShouldBe(1);
        _fixture.Documents.TextCount.ShouldBe(1);
        _fixture.Documents.IndexedCount.ShouldBe(1);
    }

    [Fact]
    public async Task Cleaning_up_is_tried_again_after_a_failure()
    {
        var document = _fixture.Documents.AddReady(Alice.TenantId, MapId, "Survey", "Text");
        _fixture.Documents.BeforeRemove = () => throw new InvalidOperationException("The service is away.");
        await _fixture.Service.DeleteAsync(Alice, MapId, document.Id, Cancel);
        await _fixture.WorkAsync();
        _fixture.Documents.IndexedCount.ShouldBe(1);

        _fixture.Documents.BeforeRemove = null;
        var again = await _fixture.Backlog.Tasks.ReadAsync(Cancel);
        again.Attempt.ShouldBe(2);
        await _fixture.Worker.RunAsync(again, Cancel);

        _fixture.Documents.IndexedCount.ShouldBe(0);
    }

    [Fact]
    public async Task Worker_reads_by_itself()
    {
        await _fixture.Worker.StartAsync(Cancel);
        await _fixture.UploadAsync(Alice);

        while ((await _fixture.OnlyDocumentAsync()).Status == DocumentStatus.Processing)
        {
            await Task.Delay(10, Cancel);
        }

        (await _fixture.OnlyDocumentAsync()).Status.ShouldBe(DocumentStatus.Ready);
        await _fixture.Worker.StopAsync(Cancel);
    }
}
