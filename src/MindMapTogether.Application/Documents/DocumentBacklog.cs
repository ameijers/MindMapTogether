using System.Collections.Concurrent;
using System.Threading.Channels;

namespace MindMapTogether.Application.Documents;

internal enum DocumentTaskKind { Read, CleanUpDocument, CleanUpMap }

/// <param name="IsSecondTime">For cleaning up: this was done before and is done once more.</param>
internal sealed record DocumentTask(
    DocumentTaskKind Kind, string TenantId, string MapId, string DocumentId = "", int Attempt = 1,
    bool IsSecondTime = false);

/// <summary>
/// What the <see cref="DocumentWorker"/> still has to do. It is only in memory: after a restart,
/// documents that were not finished are added again when somebody opens the map.
/// </summary>
public sealed class DocumentBacklog
{
    private readonly Channel<DocumentTask> _tasks = Channel.CreateUnbounded<DocumentTask>();
    private readonly ConcurrentDictionary<(string TenantId, string MapId, string DocumentId), bool> _reading = new();

    internal ChannelReader<DocumentTask> Tasks => _tasks.Reader;

    /// <summary>Does nothing when the document is already waiting or being read.</summary>
    public void Read(string tenantId, string mapId, string documentId)
    {
        if (_reading.TryAdd((tenantId, mapId, documentId), true))
        {
            Add(new DocumentTask(DocumentTaskKind.Read, tenantId, mapId, documentId));
        }
    }

    /// <summary>Removes the content of a document that was deleted.</summary>
    public void CleanUpDocument(string tenantId, string mapId, string documentId) =>
        Add(new DocumentTask(DocumentTaskKind.CleanUpDocument, tenantId, mapId, documentId));

    /// <summary>Removes all documents of a map that was deleted.</summary>
    public void CleanUpMap(string tenantId, string mapId) =>
        Add(new DocumentTask(DocumentTaskKind.CleanUpMap, tenantId, mapId));

    internal void Add(DocumentTask task) => _tasks.Writer.TryWrite(task);

    internal void Finished(DocumentTask task)
    {
        if (task.Kind == DocumentTaskKind.Read)
        {
            _reading.TryRemove((task.TenantId, task.MapId, task.DocumentId), out _);
        }
    }
}
