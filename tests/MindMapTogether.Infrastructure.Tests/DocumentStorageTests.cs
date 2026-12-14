using MindMapTogether.Domain.Documents;
using MindMapTogether.Domain.Maps;
using MindMapTogether.Infrastructure.Blobs;
using static MindMapTogether.Infrastructure.Tests.TestMap;

namespace MindMapTogether.Infrastructure.Tests;

/// <summary>The list of documents in Cosmos DB and their content in blob storage.</summary>
public sealed class DocumentStorageTests(CosmosFixture cosmos)
{
    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Document_is_stored_changed_and_deleted()
    {
        var tenantId = NewTenant();
        var first = Document(tenantId, "0001");
        var second = Document(tenantId, "0002") with
        {
            Kind = DocumentKind.Link,
            Url = "https://example.com/?a=1",
            PageCount = 3,
            ReadAt = DateTimeOffset.UnixEpoch,
        };
        await cosmos.Documents.AddAsync(tenantId, second, Cancel);
        await cosmos.Documents.AddAsync(tenantId, first, Cancel);

        (await cosmos.Documents.ListAsync(tenantId, "map", Cancel)).ShouldBe([first, second]);
        (await cosmos.Documents.ListAsync(tenantId, "other-map", Cancel)).ShouldBeEmpty();
        (await cosmos.Documents.GetAsync(tenantId, "map", "0002", Cancel)).ShouldBe(second);

        var ready = first with { Status = DocumentStatus.Ready };
        (await cosmos.Documents.UpdateAsync(tenantId, ready, Cancel)).ShouldBeTrue();
        (await cosmos.Documents.GetAsync(tenantId, "map", "0001", Cancel)).ShouldBe(ready);

        (await cosmos.Documents.DeleteAsync(tenantId, "map", "0001", Cancel)).ShouldBeTrue();
        (await cosmos.Documents.DeleteAsync(tenantId, "map", "0001", Cancel)).ShouldBeFalse();
        (await cosmos.Documents.UpdateAsync(tenantId, ready, Cancel)).ShouldBeFalse("deleted stays deleted");
        (await cosmos.Documents.GetAsync(tenantId, "map", "0001", Cancel)).ShouldBeNull();
    }

    [Fact]
    public async Task Documents_of_another_tenant_cannot_be_read_listed_changed_or_deleted()
    {
        var tenantId = NewTenant();
        var intruder = NewTenant();
        var document = Document(tenantId, "0001");
        await cosmos.Documents.AddAsync(tenantId, document, Cancel);

        (await cosmos.Documents.GetAsync(intruder, "map", "0001", Cancel)).ShouldBeNull();
        (await cosmos.Documents.ListAsync(intruder, "map", Cancel)).ShouldBeEmpty();
        (await cosmos.Documents.DeleteAsync(intruder, "map", "0001", Cancel)).ShouldBeFalse();
        (await cosmos.Documents.UpdateAsync(intruder, document with { TenantId = intruder }, Cancel)).ShouldBeFalse();
        await Should.ThrowAsync<ArgumentException>(() => cosmos.Documents.UpdateAsync(intruder, document, Cancel));
        await Should.ThrowAsync<ArgumentException>(() => cosmos.Documents.AddAsync(intruder, document, Cancel));

        (await cosmos.Documents.GetAsync(tenantId, "map", "0001", Cancel)).ShouldBe(document);
    }

    [Theory]
    [InlineData("")]
    [InlineData("../other")]
    [InlineData("a/b")]
    [InlineData("a?b#c")]
    public async Task Id_that_cannot_exist_is_simply_not_found(string id)
    {
        (await cosmos.Documents.GetAsync(NewTenant(), "map", id, Cancel)).ShouldBeNull();
        (await cosmos.Documents.DeleteAsync(NewTenant(), "map", id, Cancel)).ShouldBeFalse();
    }

    [Fact]
    public async Task Content_is_stored_per_tenant_map_and_document()
    {
        var tenantId = NewTenant();
        var intruder = NewTenant();
        var blobs = cosmos.Blobs;
        IReadOnlyList<DocumentPassage> text = [new("p1", "Café 🚀", 2, "Risks"), new("p2", "More", null, null)];
        await blobs.SaveOriginalAsync(tenantId, "map", "one", [1, 2, 3], Cancel);
        await blobs.SaveTextAsync(tenantId, "map", "one", text, Cancel);
        await blobs.SaveTextAsync(tenantId, "map", "two", text, Cancel);
        await blobs.SaveTextAsync(tenantId, "map-2", "three", text, Cancel);
        await blobs.SaveTextAsync(intruder, "map", "one", [new("p1", "Theirs", null, null)], Cancel);

        (await blobs.GetOriginalAsync(tenantId, "map", "one", Cancel)).ShouldBe([1, 2, 3]);
        (await blobs.GetTextAsync(tenantId, "map", "one", Cancel)).ShouldBe(text);
        (await blobs.GetOriginalAsync(tenantId, "map", "two", Cancel)).ShouldBeNull();
        (await blobs.GetOriginalAsync(intruder, "map", "one", Cancel)).ShouldBeNull();
        (await blobs.GetTextAsync(intruder, "map", "two", Cancel)).ShouldBeNull();

        await blobs.DeleteAsync(tenantId, "map", "one", Cancel);
        (await blobs.GetTextAsync(tenantId, "map", "one", Cancel)).ShouldBeNull();
        (await blobs.GetTextAsync(tenantId, "map", "two", Cancel)).ShouldNotBeNull();

        await blobs.DeleteMapAsync(tenantId, "map", Cancel);
        (await blobs.GetTextAsync(tenantId, "map", "two", Cancel)).ShouldBeNull();
        (await blobs.GetTextAsync(tenantId, "map-2", "three", Cancel)).ShouldNotBeNull("map-2 starts with the same letters");
        (await blobs.GetTextAsync(intruder, "map", "one", Cancel)).ShouldNotBeNull();
    }

    [Fact]
    public void Path_starts_with_the_tenant_and_cannot_leave_its_folder()
    {
        BlobDocumentStore.PathOf("tenant", "map", "doc").ShouldBe("tenant/map/doc/");
        foreach (var odd in new[] { "", " ", "..", "a/b", @"a\b", "a%2fb", "a.b", "a?b" })
        {
            Should.Throw<ArgumentException>(() => BlobDocumentStore.PathOf(odd, "map", "doc"));
            Should.Throw<ArgumentException>(() => BlobDocumentStore.PathOf("tenant", odd, "doc"));
            Should.Throw<ArgumentException>(() => BlobDocumentStore.PathOf("tenant", "map", odd));
        }
    }

    private static DocumentInfo Document(string tenantId, string id) => new(
        id, tenantId, "map", DocumentKind.File, DocumentFormat.Pdf, "Report.pdf", null, 1_000, DocumentStatus.Processing,
        null, null, false, 0, new Actor(ActorKind.Human, "alice", "Alice"), DateTimeOffset.UnixEpoch, null);
}
