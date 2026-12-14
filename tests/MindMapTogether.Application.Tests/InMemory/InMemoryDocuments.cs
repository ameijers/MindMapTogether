using System.Text;
using System.Text.Json;
using MindMapTogether.Application.Documents;
using MindMapTogether.Application.Knowledge;
using MindMapTogether.Domain.Documents;
using MindMapTogether.Domain.Maps;

namespace MindMapTogether.Application.Tests.InMemory;

/// <summary>
/// Everything that documents need, in memory: their list, their content, a reader that takes every
/// file for text, a website with fixed pages, and a search that finds everything on the map.
/// </summary>
internal sealed class InMemoryDocuments : IDocumentRepository, IDocumentStore, IDocumentReader, ILinkReader, IKnowledgeService
{
    private static readonly JsonSerializerOptions JsonOptions = MapJson.CreateOptions();

    private readonly Lock _lock = new();
    private readonly Dictionary<(string TenantId, string MapId, string DocumentId), string> _documents = [];
    private readonly Dictionary<(string TenantId, string MapId, string DocumentId), byte[]> _originals = [];
    private readonly Dictionary<(string TenantId, string MapId, string DocumentId), string> _texts = [];
    private readonly Dictionary<(string TenantId, string MapId, string DocumentId), IReadOnlyList<KnowledgePassage>> _index = [];

    public bool IsAvailable { get; set; } = true;

    /// <summary>Runs when a document is being read, to let a test get in between or to fail.</summary>
    public Func<CancellationToken, Task>? WhileReading { get; set; }

    /// <summary>Runs before something is removed from the index.</summary>
    public Func<Task>? BeforeRemove { get; set; }

    public bool IsTruncated { get; set; }

    public int PaidPages { get; set; }

    public Dictionary<string, LinkContent> Website { get; } = [];

    public int OriginalCount => Count(_originals);

    public int TextCount => Count(_texts);

    public int IndexedCount => Count(_index);

    /// <summary>A document that has already been read.</summary>
    public DocumentInfo AddReady(
        string tenantId, string mapId, string title, string text, string? id = null,
        DocumentFormat format = DocumentFormat.Markdown)
    {
        var now = DateTimeOffset.UtcNow;
        var document = new DocumentInfo(
            id ?? Guid.CreateVersion7().ToString(), tenantId, mapId, DocumentKind.File, format, title, Url: null,
            text.Length, DocumentStatus.Ready, Error: null, PageCount: null, IsTruncated: false, Attempts: 1,
            new Actor(ActorKind.Human, "alice", "Alice"), now, now);
        var passages = PassageSplitter.Split([new DocumentPage(null, text)]);
        lock (_lock)
        {
            var key = (tenantId, mapId, document.Id);
            _documents[key] = JsonSerializer.Serialize(document, JsonOptions);
            _texts[key] = JsonSerializer.Serialize(passages, JsonOptions);
            _index[key] = [.. passages.Select(passage => KnowledgePassage.From(document, passage))];
        }

        return document;
    }

    public Task<IReadOnlyList<DocumentInfo>> ListAsync(
        string tenantId, string mapId, CancellationToken cancellationToken)
    {
        lock (_lock)
        {
            return Task.FromResult<IReadOnlyList<DocumentInfo>>(
                [.. _documents.Where(item => item.Key.TenantId == tenantId && item.Key.MapId == mapId)
                    .OrderBy(item => item.Key.DocumentId, StringComparer.Ordinal).Select(item => Read(item.Value))]);
        }
    }

    public Task<DocumentInfo?> GetAsync(
        string tenantId, string mapId, string documentId, CancellationToken cancellationToken)
    {
        lock (_lock)
        {
            return Task.FromResult(
                _documents.TryGetValue((tenantId, mapId, documentId), out var json) ? Read(json) : null);
        }
    }

    public Task AddAsync(string tenantId, DocumentInfo document, CancellationToken cancellationToken)
    {
        lock (_lock)
        {
            _documents.Add((tenantId, document.MapId, document.Id), JsonSerializer.Serialize(document, JsonOptions));
        }

        return Task.CompletedTask;
    }

    public Task<bool> UpdateAsync(string tenantId, DocumentInfo document, CancellationToken cancellationToken)
    {
        lock (_lock)
        {
            var key = (tenantId, document.MapId, document.Id);
            if (!_documents.ContainsKey(key))
            {
                return Task.FromResult(false);
            }

            _documents[key] = JsonSerializer.Serialize(document, JsonOptions);
            return Task.FromResult(true);
        }
    }

    Task<bool> IDocumentRepository.DeleteAsync(
        string tenantId, string mapId, string documentId, CancellationToken cancellationToken)
    {
        lock (_lock)
        {
            return Task.FromResult(_documents.Remove((tenantId, mapId, documentId)));
        }
    }

    public Task SaveOriginalAsync(
        string tenantId, string mapId, string documentId, byte[] content, CancellationToken cancellationToken)
    {
        lock (_lock)
        {
            _originals[(tenantId, mapId, documentId)] = content;
        }

        return Task.CompletedTask;
    }

    public Task<byte[]?> GetOriginalAsync(
        string tenantId, string mapId, string documentId, CancellationToken cancellationToken)
    {
        lock (_lock)
        {
            return Task.FromResult(_originals.GetValueOrDefault((tenantId, mapId, documentId)));
        }
    }

    public Task SaveTextAsync(
        string tenantId, string mapId, string documentId, IReadOnlyList<DocumentPassage> passages,
        CancellationToken cancellationToken)
    {
        lock (_lock)
        {
            _texts[(tenantId, mapId, documentId)] = JsonSerializer.Serialize(passages, JsonOptions);
        }

        return Task.CompletedTask;
    }

    public Task<IReadOnlyList<DocumentPassage>?> GetTextAsync(
        string tenantId, string mapId, string documentId, CancellationToken cancellationToken)
    {
        lock (_lock)
        {
            return Task.FromResult<IReadOnlyList<DocumentPassage>?>(
                _texts.TryGetValue((tenantId, mapId, documentId), out var json)
                    ? JsonSerializer.Deserialize<List<DocumentPassage>>(json, JsonOptions)
                    : null);
        }
    }

    Task IDocumentStore.DeleteAsync(
        string tenantId, string mapId, string documentId, CancellationToken cancellationToken)
    {
        lock (_lock)
        {
            _originals.Remove((tenantId, mapId, documentId));
            _texts.Remove((tenantId, mapId, documentId));
        }

        return Task.CompletedTask;
    }

    public Task DeleteMapAsync(string tenantId, string mapId, CancellationToken cancellationToken)
    {
        lock (_lock)
        {
            foreach (var key in _originals.Keys.Concat(_texts.Keys)
                .Where(key => key.TenantId == tenantId && key.MapId == mapId).ToList())
            {
                _originals.Remove(key);
                _texts.Remove(key);
            }
        }

        return Task.CompletedTask;
    }

    async Task<DocumentText> IDocumentReader.ReadAsync(
        DocumentFormat format, byte[] content, string? contentType, CancellationToken cancellationToken)
    {
        if (WhileReading is { } action)
        {
            await action(cancellationToken);
        }

        return new DocumentText(
            [new DocumentPage(format == DocumentFormat.Pdf ? 1 : null, Encoding.UTF8.GetString(content))],
            format == DocumentFormat.WebPage ? "Title of the page" : null, IsTruncated, PaidPages);
    }

    Task<LinkContent> ILinkReader.ReadAsync(Uri url, CancellationToken cancellationToken) =>
        Website.TryGetValue(url.ToString(), out var content)
            ? Task.FromResult(content)
            : throw new DocumentProblemException("This page does not exist.");

    public Task<long> IndexAsync(
        string tenantId, DocumentInfo document, IReadOnlyList<DocumentPassage> passages,
        CancellationToken cancellationToken)
    {
        lock (_lock)
        {
            _index[(tenantId, document.MapId, document.Id)] =
                [.. passages.Select(passage => KnowledgePassage.From(document, passage))];
        }

        return Task.FromResult(100L * passages.Count);
    }

    public async Task RemoveDocumentAsync(
        string tenantId, string mapId, string documentId, CancellationToken cancellationToken)
    {
        await (BeforeRemove?.Invoke() ?? Task.CompletedTask);
        lock (_lock)
        {
            _index.Remove((tenantId, mapId, documentId));
        }
    }

    public async Task RemoveMapAsync(string tenantId, string mapId, CancellationToken cancellationToken)
    {
        await (BeforeRemove?.Invoke() ?? Task.CompletedTask);
        lock (_lock)
        {
            foreach (var key in _index.Keys.Where(key => key.TenantId == tenantId && key.MapId == mapId).ToList())
            {
                _index.Remove(key);
            }
        }
    }

    public Task<IReadOnlyList<KnowledgePassage>> SearchAsync(
        string tenantId, string mapId, string query, int maxCount, CancellationToken cancellationToken)
    {
        lock (_lock)
        {
            return Task.FromResult<IReadOnlyList<KnowledgePassage>>(
                [.. _index.Where(item => item.Key.TenantId == tenantId && item.Key.MapId == mapId)
                    .SelectMany(item => item.Value).Take(maxCount)]);
        }
    }

    private static DocumentInfo Read(string json) => JsonSerializer.Deserialize<DocumentInfo>(json, JsonOptions)!;

    private int Count<T>(Dictionary<(string TenantId, string MapId, string DocumentId), T> items)
    {
        lock (_lock)
        {
            return items.Count;
        }
    }
}
