using System.Net.Mime;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using MindMapTogether.Application.Chat;
using MindMapTogether.Application.Cost;
using MindMapTogether.Application.Knowledge;
using MindMapTogether.Application.Live;
using MindMapTogether.Application.Maps;
using MindMapTogether.Application.Telemetry;
using MindMapTogether.Domain.Documents;
using MindMapTogether.Domain.Usage;

namespace MindMapTogether.Application.Documents;

/// <summary>Reads documents in the background and cleans up after documents that were deleted.</summary>
public sealed partial class DocumentWorker(
    DocumentBacklog backlog, IDocumentRepository documents, IDocumentStore store, IDocumentReader reader,
    ILinkReader links, IKnowledgeService knowledge, ChatService chat, IMapRepository maps, ICostService costs,
    IMapNotifier notifier,
    IOptions<DocumentOptions> options, TimeProvider timeProvider, ILogger<DocumentWorker> logger) : BackgroundService
{
    /// <summary>What a usage record has instead of the name of an agent.</summary>
    public const string UsageAgent = "documents";

    private const string EmbeddingService = "embedding-model";
    private const string ReadingService = "content-understanding";
    private const string DigitalReadingService = "content-understanding-digital";

    /// <summary>The services that must have a price.</summary>
    public static IReadOnlyList<string> PaidServices { get; } =
        [EmbeddingService, ReadingService, DigitalReadingService];

    /// <summary>A document that brings the application down each time is not started over and over.</summary>
    private const int MaxAttempts = 3;

    private const int MaxCleanUpAttempts = 5;

    /// <summary>
    /// The search service needs a moment before it finds what was just added, also to remove it.
    /// So everything is cleaned up once more after this time.
    /// </summary>
    private static readonly TimeSpan SecondCleanUp = TimeSpan.FromMinutes(1);

    private const string Unexpected = "Something went wrong while reading this document. Try again later.";

    private readonly DocumentOptions _options = options.Value;

    protected override Task ExecuteAsync(CancellationToken stoppingToken) =>
        Parallel.ForEachAsync(
            backlog.Tasks.ReadAllAsync(stoppingToken),
            new ParallelOptions { MaxDegreeOfParallelism = _options.Parallel, CancellationToken = stoppingToken },
            async (task, cancellationToken) => await RunAsync(task, cancellationToken));

    internal async Task RunAsync(DocumentTask task, CancellationToken cancellationToken)
    {
        try
        {
            await (task.Kind switch
            {
                DocumentTaskKind.Read => ReadAsync(task, cancellationToken),
                DocumentTaskKind.CleanUpDocument => CleanUpDocumentAsync(task, cancellationToken),
                _ => CleanUpMapAsync(task, cancellationToken),
            });
            if (task is { Kind: not DocumentTaskKind.Read, IsSecondTime: false })
            {
                _ = AddLaterAsync(task with { IsSecondTime = true, Attempt = 1 }, SecondCleanUp, cancellationToken);
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            // The application stops.
        }
#pragma warning disable CA1031 // One document must not stop the others.
        catch (Exception exception)
#pragma warning restore CA1031
        {
            LogFailed(exception, task.Kind, task.DocumentId, task.MapId, task.Attempt);
            if (task.Kind != DocumentTaskKind.Read && task.Attempt < MaxCleanUpAttempts)
            {
                _ = AddLaterAsync(
                    task with { Attempt = task.Attempt + 1 }, TimeSpan.FromSeconds(Math.Pow(4, task.Attempt)),
                    cancellationToken);
            }
        }
        finally
        {
            backlog.Finished(task);
        }
    }

    private async Task AddLaterAsync(DocumentTask task, TimeSpan delay, CancellationToken cancellationToken)
    {
        await Task.Delay(delay, timeProvider, cancellationToken)
            .ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
        backlog.Add(task);
    }

    private async Task ReadAsync(DocumentTask task, CancellationToken stoppingToken)
    {
        if (await documents.GetAsync(task.TenantId, task.MapId, task.DocumentId, stoppingToken)
            is not { Status: DocumentStatus.Processing } document)
        {
            return;
        }

        if (document.Attempts >= MaxAttempts)
        {
            await FailAsync(document, Unexpected, "error", stoppingToken);
            return;
        }

        if (await maps.GetAsync(task.TenantId, task.MapId, stoppingToken) is { } map
            && await costs.FindUsedUpAsync(map, document.AddedBy.Id, stoppingToken) is { } budget)
        {
            await FailAsync(document, BudgetText.ForDocument(budget, map, costs.Currency), "budget", stoppingToken);
            return;
        }

        document = document with { Attempts = document.Attempts + 1 };
        if (!await documents.UpdateAsync(task.TenantId, document, stoppingToken))
        {
            return;
        }

        using var limit = new CancellationTokenSource(_options.MaxReadTime, timeProvider);
        using var either = CancellationTokenSource.CreateLinkedTokenSource(stoppingToken, limit.Token);
        try
        {
            var read = await ReadContentAsync(document, either.Token);
            await FinishAsync(read, isFirstTime: !document.HasText(), stoppingToken);
        }
        catch (DocumentProblemException problem)
        {
            await FailAsync(document, problem.Message, "problem", stoppingToken);
        }
        catch (OperationCanceledException) when (!stoppingToken.IsCancellationRequested)
        {
            await FailAsync(document, "Reading this document took too long. Try again later.", "timeout", stoppingToken);
        }
#pragma warning disable CA1031 // Whatever happens, people must see that this document was not read.
        catch (Exception exception) when (exception is not OperationCanceledException)
#pragma warning restore CA1031
        {
            LogFailed(exception, task.Kind, task.DocumentId, task.MapId, document.Attempts);
            await FailAsync(document, Unexpected, "error", stoppingToken);
        }
    }

    /// <summary>Gets the text, stores it and makes it searchable.</summary>
    private async Task<DocumentInfo> ReadContentAsync(DocumentInfo document, CancellationToken cancellationToken)
    {
        byte[] content;
        string? contentType = null;
        if (document is { Kind: DocumentKind.Link, Url: { } url })
        {
            (content, contentType) = await links.ReadAsync(new Uri(url), cancellationToken);
            document = document with { Format = FormatOf(content, contentType), SizeBytes = content.Length };
        }
        else
        {
            content = await store.GetOriginalAsync(document.TenantId, document.MapId, document.Id, cancellationToken)
                ?? throw new DocumentProblemException("The file is no longer there. Delete this document and add it again.");
        }

        var text = await reader.ReadAsync(document.Format, content, contentType, cancellationToken);
        if (text.PaidPages > 0)
        {
            await RecordAsync(document, ServiceOf(document.Format), tokens: 0, text.PaidPages);
        }

        var passages = PassageSplitter.Split(text.Pages);
        if (passages.Count == 0)
        {
            throw new DocumentProblemException(document.Kind == DocumentKind.Link
                ? "There is no text on this page. Pages that need a sign-in or a script cannot be read."
                : "There is no text in this document.");
        }

        document = document with
        {
            Title = TitleOf(text) ?? document.Title,
            PageCount = text.Pages.Max(page => page.Number),
            IsTruncated = text.IsTruncated,
        };
        await store.SaveTextAsync(document.TenantId, document.MapId, document.Id, passages, cancellationToken);
        var tokens = await knowledge.IndexAsync(document.TenantId, document, passages, cancellationToken);
        await RecordAsync(document, EmbeddingService, tokens, pages: null);
        return document;
    }

    private async Task FinishAsync(DocumentInfo document, bool isFirstTime, CancellationToken cancellationToken)
    {
        document = document with { Status = DocumentStatus.Ready, Error = null, ReadAt = timeProvider.GetUtcNow() };
        AppMetrics.DocumentRead(document.Kind.ToString(), "read");
        if (!await SaveAsync(document, cancellationToken) || !isFirstTime)
        {
            return;
        }

        var message = await chat.PostNoticeAsync(
            document.TenantId, document.MapId,
            document.IsTruncated
                ? $"“{document.Title}” was added. It is long, so only the first part was read."
                : $"“{document.Title}” was added. The agents can now use it.",
            runId: null, cancellationToken, document.Id);
        await notifier.MessagePostedAsync(message);
    }

    /// <summary>Text that was read earlier stays usable.</summary>
    /// <param name="reason">For the metrics: problem, timeout, budget or error.</param>
    private Task<bool> FailAsync(
        DocumentInfo document, string error, string reason, CancellationToken cancellationToken)
    {
        AppMetrics.DocumentRead(document.Kind.ToString(), reason);
        return SaveAsync(
            document with { Status = document.HasText() ? DocumentStatus.Ready : DocumentStatus.Failed, Error = error },
            cancellationToken);
    }

    /// <summary>Returns false when the document was deleted while it was read; then nothing may stay behind.</summary>
    private async Task<bool> SaveAsync(DocumentInfo document, CancellationToken cancellationToken)
    {
        if (!await documents.UpdateAsync(document.TenantId, document, cancellationToken))
        {
            backlog.CleanUpDocument(document.TenantId, document.MapId, document.Id);
            return false;
        }

        await notifier.DocumentChangedAsync(new DocumentChange(
            document.TenantId, document.MapId, document.Id, document.Status, document.Error));
        return true;
    }

    private async Task CleanUpDocumentAsync(DocumentTask task, CancellationToken cancellationToken)
    {
        await knowledge.RemoveDocumentAsync(task.TenantId, task.MapId, task.DocumentId, cancellationToken);
        await store.DeleteAsync(task.TenantId, task.MapId, task.DocumentId, cancellationToken);
    }

    /// <summary>First the list, so that a document that is being read notices that it was deleted.</summary>
    private async Task CleanUpMapAsync(DocumentTask task, CancellationToken cancellationToken)
    {
        foreach (var document in await documents.ListAsync(task.TenantId, task.MapId, cancellationToken))
        {
            await documents.DeleteAsync(task.TenantId, task.MapId, document.Id, cancellationToken);
        }

        await knowledge.RemoveMapAsync(task.TenantId, task.MapId, cancellationToken);
        await store.DeleteMapAsync(task.TenantId, task.MapId, cancellationToken);
    }

    /// <summary>What was used is recorded, also when the application is just stopping.</summary>
    private async Task RecordAsync(DocumentInfo document, string service, long tokens, int? pages)
    {
        var now = timeProvider.GetUtcNow();
        await costs.RecordAsync(
            document.TenantId,
            new UsageRecord(
                Guid.CreateVersion7(now).ToString(), document.TenantId, document.MapId, RunId: null,
                document.AddedBy.Id, UsageAgent, service, tokens, CachedInputTokens: 0, OutputTokens: 0,
                ReasoningTokens: 0, EstimatedCost: null, Currency: null, now, pages));
        await notifier.UsageChangedAsync(new UsageChange(
            document.TenantId, document.MapId,
            await costs.GetMapCostAsync(document.TenantId, document.MapId, CancellationToken.None), costs.Currency));
    }

    /// <summary>A PDF costs much more to read than a file in which the text is stored as text.</summary>
    private static string ServiceOf(DocumentFormat format) =>
        format == DocumentFormat.Pdf ? ReadingService : DigitalReadingService;

    /// <summary>A link can lead to a file, which is then recognised in the same way as an upload.</summary>
    private static DocumentFormat FormatOf(byte[] content, string? contentType) =>
        contentType?.Split(';')[0].Trim().ToUpperInvariant() switch
        {
            "TEXT/HTML" or "APPLICATION/XHTML+XML" => DocumentFormat.WebPage,
            _ when contentType?.StartsWith(MediaTypeNames.Text.Markdown, StringComparison.OrdinalIgnoreCase) == true =>
                FileTypes.Detect(content, ".md"),
            _ => FileTypes.Detect(content, fileName: null),
        };

    private static string? TitleOf(DocumentText text) => text.Title?.Trim() switch
    {
        null or "" => null,
        { Length: > DocumentService.MaxTitleLength } title => title[..DocumentService.MaxTitleLength],
        var title => title,
    };

    [LoggerMessage(LogLevel.Error, "{Kind} of document {DocumentId} of map {MapId} failed (attempt {Attempt})")]
    private partial void LogFailed(
        Exception exception, DocumentTaskKind kind, string documentId, string mapId, int attempt);
}
