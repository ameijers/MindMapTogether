namespace MindMapTogether.Application.Documents;

/// <summary>Gets what is behind a link. Only reaches addresses on the public internet.</summary>
public interface ILinkReader
{
    /// <exception cref="DocumentProblemException">The link cannot be read.</exception>
    Task<LinkContent> ReadAsync(Uri url, CancellationToken cancellationToken);
}

public sealed record LinkContent(byte[] Content, string? ContentType);
