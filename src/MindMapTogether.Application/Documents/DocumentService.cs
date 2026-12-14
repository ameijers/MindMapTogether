using Microsoft.Extensions.Options;
using MindMapTogether.Application.Live;
using MindMapTogether.Application.Security;
using MindMapTogether.Domain.Documents;

namespace MindMapTogether.Application.Documents;

public sealed record DocumentFile(string FileName, DocumentFormat Format, byte[] Content);

/// <summary>
/// The documents and links of a map. Everybody who can read the map can read them; Owners and Editors
/// add and remove them. Reading their text happens in the <see cref="DocumentWorker"/>.
/// </summary>
public sealed class DocumentService(
    IMapAuthorization authorization, IDocumentRepository documents, IDocumentStore store, DocumentLibrary library,
    DocumentBacklog backlog, IMapNotifier notifier, IOptions<DocumentOptions> options, TimeProvider timeProvider)
{
    public const int MaxTitleLength = 200;
    public const int MaxUrlLength = 2_000;

    private const string NoSuchDocument = "This document does not exist.";
    private const string NotSetUp = "Documents are not set up for this environment.";

    private readonly DocumentOptions _options = options.Value;

    public bool IsAvailable => library.IsAvailable;

    public async Task<ServiceResult<IReadOnlyList<DocumentInfo>>> ListAsync(
        ICurrentUser user, string mapId, CancellationToken cancellationToken)
    {
        if (await RefuseAsync<IReadOnlyList<DocumentInfo>>(user, mapId, MapAccess.Read, cancellationToken) is { } refusal)
        {
            return refusal;
        }

        var found = await documents.ListAsync(user.TenantId, mapId, cancellationToken);
        foreach (var document in found.Where(document => document.Status == DocumentStatus.Processing && IsAvailable))
        {
            // Normally it is already in the backlog, but not after a restart of the application.
            backlog.Read(user.TenantId, mapId, document.Id);
        }

        return ServiceResult.Ok(found);
    }

    /// <param name="content">Only read when this person may add a document.</param>
    public async Task<ServiceResult<DocumentInfo>> AddFileAsync(
        ICurrentUser user, string mapId, string? fileName, Stream content, CancellationToken cancellationToken)
    {
        var (refusal, _) = await CheckAddAsync(user, mapId, cancellationToken);
        if (refusal is not null)
        {
            return refusal;
        }

        if (await ReadWithLimitAsync(content, cancellationToken) is not { } bytes)
        {
            return ServiceResult.Invalid<DocumentInfo>(
                $"This file is too large. A file can be at most {_options.MaxFileMegabytes} MB.");
        }

        DocumentFormat format;
        try
        {
            format = FileTypes.Detect(bytes, fileName);
        }
        catch (DocumentProblemException problem)
        {
            return ServiceResult.Invalid<DocumentInfo>(problem.Message);
        }

        var document = Create(user, mapId, DocumentKind.File, format, CleanFileName(fileName), url: null, bytes.Length);
        await store.SaveOriginalAsync(user.TenantId, mapId, document.Id, bytes, cancellationToken);
        return await AddAsync(document, cancellationToken);
    }

    public async Task<ServiceResult<DocumentInfo>> AddLinkAsync(
        ICurrentUser user, string mapId, string? url, CancellationToken cancellationToken)
    {
        var (refusal, present) = await CheckAddAsync(user, mapId, cancellationToken);
        if (refusal is not null)
        {
            return refusal;
        }

        if (url?.Trim() is not { Length: > 0 and <= MaxUrlLength } text
            || !Uri.TryCreate(text, UriKind.Absolute, out var address)
            || (address.Scheme != Uri.UriSchemeHttps && address.Scheme != Uri.UriSchemeHttp)
            || address.UserInfo.Length > 0)
        {
            return ServiceResult.Invalid<DocumentInfo>("Enter a complete address that starts with https:// or http://.");
        }

        var link = address.GetLeftPart(UriPartial.Query);
        if (present.Any(document => document.Url == link))
        {
            return ServiceResult.Invalid<DocumentInfo>("This link is already on the map. You can read it again there.");
        }

        var title = Shorten($"{address.Host}{address.AbsolutePath.TrimEnd('/')}");
        return await AddAsync(
            Create(user, mapId, DocumentKind.Link, DocumentFormat.WebPage, title, link, sizeBytes: 0), cancellationToken);
    }

    public async Task<ServiceResult<LibraryDocument>> GetTextAsync(
        ICurrentUser user, string mapId, string documentId, CancellationToken cancellationToken)
    {
        if (await RefuseAsync<LibraryDocument>(user, mapId, MapAccess.Read, cancellationToken) is { } refusal)
        {
            return refusal;
        }

        return await documents.GetAsync(user.TenantId, mapId, documentId, cancellationToken) is { } document
            && document.HasText()
            && await store.GetTextAsync(user.TenantId, mapId, documentId, cancellationToken) is { } passages
            ? ServiceResult.Ok(new LibraryDocument(document, passages))
            : ServiceResult.NotFound<LibraryDocument>(NoSuchDocument);
    }

    /// <summary>The file as it was uploaded. A link has none.</summary>
    public async Task<ServiceResult<DocumentFile>> GetFileAsync(
        ICurrentUser user, string mapId, string documentId, CancellationToken cancellationToken)
    {
        if (await RefuseAsync<DocumentFile>(user, mapId, MapAccess.Read, cancellationToken) is { } refusal)
        {
            return refusal;
        }

        return await documents.GetAsync(user.TenantId, mapId, documentId, cancellationToken)
                is { Kind: DocumentKind.File } document
            && await store.GetOriginalAsync(user.TenantId, mapId, documentId, cancellationToken) is { } content
            ? ServiceResult.Ok(new DocumentFile(document.Title, document.Format, content))
            : ServiceResult.NotFound<DocumentFile>(NoSuchDocument);
    }

    /// <summary>Tries again after a failure, or gets the current text of a web page.</summary>
    public async Task<ServiceResult<DocumentInfo>> ReadAgainAsync(
        ICurrentUser user, string mapId, string documentId, CancellationToken cancellationToken)
    {
        if (await RefuseAsync<DocumentInfo>(user, mapId, MapAccess.Edit, cancellationToken) is { } refusal)
        {
            return refusal;
        }

        if (!IsAvailable)
        {
            return ServiceResult.Invalid<DocumentInfo>(NotSetUp);
        }

        if (await documents.GetAsync(user.TenantId, mapId, documentId, cancellationToken) is not { } document)
        {
            return ServiceResult.NotFound<DocumentInfo>(NoSuchDocument);
        }

        if (document.Status != DocumentStatus.Processing)
        {
            document = document with { Status = DocumentStatus.Processing, Error = null, Attempts = 0 };
            if (!await documents.UpdateAsync(user.TenantId, document, cancellationToken))
            {
                return ServiceResult.NotFound<DocumentInfo>(NoSuchDocument);
            }

            await NotifyAsync(document);
        }

        backlog.Read(user.TenantId, mapId, documentId);
        return ServiceResult.Ok(document);
    }

    /// <summary>Returns the document that was deleted.</summary>
    public async Task<ServiceResult<DocumentInfo>> DeleteAsync(
        ICurrentUser user, string mapId, string documentId, CancellationToken cancellationToken)
    {
        if (await RefuseAsync<DocumentInfo>(user, mapId, MapAccess.Edit, cancellationToken) is { } refusal)
        {
            return refusal;
        }

        if (await documents.GetAsync(user.TenantId, mapId, documentId, cancellationToken) is not { } document
            || !await documents.DeleteAsync(user.TenantId, mapId, documentId, cancellationToken))
        {
            return ServiceResult.NotFound<DocumentInfo>(NoSuchDocument);
        }

        // From here on it is gone for everybody, also when removing the content takes another try.
        backlog.CleanUpDocument(user.TenantId, mapId, documentId);
        await notifier.DocumentChangedAsync(
            new DocumentChange(user.TenantId, mapId, documentId, Status: null, Error: null));
        return ServiceResult.Ok(document);
    }

    /// <summary>Whether this person may let the agents make a first draft from this document.</summary>
    public async Task<ServiceResult<DocumentInfo>> GetForDraftAsync(
        ICurrentUser user, string mapId, string documentId, CancellationToken cancellationToken)
    {
        if (await RefuseAsync<DocumentInfo>(user, mapId, MapAccess.Edit, cancellationToken) is { } refusal)
        {
            return refusal;
        }

        if (await documents.GetAsync(user.TenantId, mapId, documentId, cancellationToken) is not { } document)
        {
            return ServiceResult.NotFound<DocumentInfo>(NoSuchDocument);
        }

        return document.HasText()
            ? ServiceResult.Ok(document)
            : ServiceResult.Invalid<DocumentInfo>("This document has not been read yet.");
    }

    private async Task<(ServiceResult<DocumentInfo>? Refusal, IReadOnlyList<DocumentInfo> Present)> CheckAddAsync(
        ICurrentUser user, string mapId, CancellationToken cancellationToken)
    {
        if (await RefuseAsync<DocumentInfo>(user, mapId, MapAccess.Edit, cancellationToken) is { } refusal)
        {
            return (refusal, []);
        }

        if (!IsAvailable)
        {
            return (ServiceResult.Invalid<DocumentInfo>(NotSetUp), []);
        }

        var present = await documents.ListAsync(user.TenantId, mapId, cancellationToken);
        return present.Count < _options.MaxDocumentsPerMap
            ? (null, present)
            : (ServiceResult.Invalid<DocumentInfo>(
                $"A map can have at most {_options.MaxDocumentsPerMap} documents and links. Delete one first."), present);
    }

    private DocumentInfo Create(
        ICurrentUser user, string mapId, DocumentKind kind, DocumentFormat format, string title, string? url,
        long sizeBytes)
    {
        var now = timeProvider.GetUtcNow();
        return new DocumentInfo(
            Guid.CreateVersion7(now).ToString(), user.TenantId, mapId, kind, format, title, url, sizeBytes,
            DocumentStatus.Processing, Error: null, PageCount: null, IsTruncated: false, Attempts: 0, user.Actor, now,
            ReadAt: null);
    }

    private async Task<ServiceResult<DocumentInfo>> AddAsync(DocumentInfo document, CancellationToken cancellationToken)
    {
        await documents.AddAsync(document.TenantId, document, cancellationToken);
        backlog.Read(document.TenantId, document.MapId, document.Id);
        await NotifyAsync(document);
        return ServiceResult.Ok(document);
    }

    private Task NotifyAsync(DocumentInfo document) =>
        notifier.DocumentChangedAsync(new DocumentChange(
            document.TenantId, document.MapId, document.Id, document.Status, document.Error));

    private async Task<ServiceResult<T>?> RefuseAsync<T>(
        ICurrentUser user, string mapId, MapAccess access, CancellationToken cancellationToken)
        where T : class =>
        ServiceResult.Refuse<T>(
            await authorization.CheckAsync(user.TenantId, mapId, user.Actor, access, cancellationToken));

    /// <summary>Null when there is more than the limit. Does not trust a length that the sender gives.</summary>
    private async Task<byte[]?> ReadWithLimitAsync(Stream content, CancellationToken cancellationToken)
    {
        using var buffer = new MemoryStream();
        var chunk = new byte[81_920];
        int count;
        while ((count = await content.ReadAsync(chunk, cancellationToken)) > 0)
        {
            if (buffer.Length + count > _options.MaxFileBytes)
            {
                return null;
            }

            buffer.Write(chunk, 0, count);
        }

        return buffer.ToArray();
    }

    /// <summary>Only for people to read; it is never used as a path.</summary>
    private static string CleanFileName(string? fileName)
    {
        var name = (fileName ?? string.Empty).Split('/', '\\')[^1];
        name = new string([.. name.Where(character => !char.IsControl(character))]).Trim();
        return name.Length == 0 ? "Document" : Shorten(name);
    }

    private static string Shorten(string text) => text.Length <= MaxTitleLength ? text : text[..MaxTitleLength];
}
