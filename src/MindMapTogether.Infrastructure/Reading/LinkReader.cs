using System.Net;
using System.Net.Sockets;
using Microsoft.Extensions.Options;
using MindMapTogether.Application.Documents;

namespace MindMapTogether.Infrastructure.Reading;

/// <summary>What the reader may connect to. Only tests use something other than the default.</summary>
internal sealed record LinkRules(
    Func<string, CancellationToken, Task<IPAddress[]>> ResolveAsync,
    Func<IPAddress, bool> IsAllowedAddress,
    Func<int, bool> IsAllowedPort)
{
    public static LinkRules Default { get; } = new(
        Dns.GetHostAddressesAsync, PublicAddresses.Contains, port => port is 80 or 443);
}

/// <summary>
/// Gets a page from the web without cookies, sign-in or scripts. The address is checked at the moment
/// of connecting, for every redirect again, so a name that suddenly points inside is also refused.
/// </summary>
internal sealed class LinkReader : ILinkReader, IDisposable
{
    private const int MaxRedirects = 5;
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(30);

    private readonly LinkRules _rules;
    private readonly long _maxBytes;
    private readonly HttpClient _client;

    public LinkReader(IOptions<DocumentOptions> options, LinkRules? rules = null)
    {
        _rules = rules ?? LinkRules.Default;
        _maxBytes = options.Value.MaxFileBytes;
        _client = new HttpClient(new SocketsHttpHandler
        {
            AllowAutoRedirect = false,
            UseCookies = false,
            // A proxy would make the connection for us, and then our check means nothing.
            UseProxy = false,
            AutomaticDecompression = DecompressionMethods.All,
            ConnectCallback = ConnectAsync,
            PooledConnectionLifetime = TimeSpan.FromMinutes(1),
        })
        {
            Timeout = System.Threading.Timeout.InfiniteTimeSpan,
        };
        _client.DefaultRequestHeaders.TryAddWithoutValidation("User-Agent", "Mozilla/5.0 (compatible; LinkReader/1.0)");
        _client.DefaultRequestHeaders.TryAddWithoutValidation(
            "Accept", "text/html, application/xhtml+xml, application/pdf, text/markdown, text/plain, */*;q=0.5");
        _client.DefaultRequestHeaders.TryAddWithoutValidation("Accept-Language", "en, *;q=0.5");
    }

    public async Task<LinkContent> ReadAsync(Uri url, CancellationToken cancellationToken)
    {
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        limit.CancelAfter(Timeout);
        try
        {
            return await FollowAsync(url, limit.Token);
        }
        catch (OperationCanceledException exception) when (!cancellationToken.IsCancellationRequested)
        {
            throw new DocumentProblemException("This website did not answer in time. Try again later.", exception);
        }
        catch (Exception exception) when (exception is HttpRequestException or IOException)
        {
            // The message for a refused address is ours; everything else comes from the network.
            throw exception.InnerException as DocumentProblemException
                ?? new DocumentProblemException("This website cannot be reached. Check the address.", exception);
        }
    }

    public void Dispose() => _client.Dispose();

    private async Task<LinkContent> FollowAsync(Uri url, CancellationToken cancellationToken)
    {
        for (var redirects = 0; redirects <= MaxRedirects; redirects++)
        {
            Check(url);
            using var response = await _client.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
            if ((int)response.StatusCode is >= 301 and <= 308 && response.Headers.Location is { } location)
            {
                url = new Uri(url, location);
                continue;
            }

            if (!response.IsSuccessStatusCode)
            {
                throw new DocumentProblemException(ExplanationOf(response.StatusCode));
            }

            return new LinkContent(
                await ReadWithLimitAsync(response.Content, cancellationToken),
                response.Content.Headers.ContentType?.ToString());
        }

        throw new DocumentProblemException("This link is forwarded too many times.");
    }

    private void Check(Uri url)
    {
        if ((url.Scheme != Uri.UriSchemeHttps && url.Scheme != Uri.UriSchemeHttp)
            || url.UserInfo.Length > 0 || !_rules.IsAllowedPort(url.Port))
        {
            throw Refused();
        }
    }

    /// <summary>Resolves the name itself and connects to exactly the addresses that were checked.</summary>
    private async ValueTask<Stream> ConnectAsync(
        SocketsHttpConnectionContext context, CancellationToken cancellationToken)
    {
        var addresses = await _rules.ResolveAsync(context.DnsEndPoint.Host, cancellationToken);
        if (addresses.Length == 0 || !addresses.All(_rules.IsAllowedAddress))
        {
            throw Refused();
        }

        var socket = new Socket(SocketType.Stream, ProtocolType.Tcp) { NoDelay = true };
        try
        {
            await socket.ConnectAsync(addresses, context.DnsEndPoint.Port, cancellationToken);
            return new NetworkStream(socket, ownsSocket: true);
        }
        catch
        {
            socket.Dispose();
            throw;
        }
    }

    /// <summary>Counts what comes out of the decompression, so a small answer cannot become a huge one.</summary>
    private async Task<byte[]> ReadWithLimitAsync(HttpContent content, CancellationToken cancellationToken)
    {
        await using var stream = await content.ReadAsStreamAsync(cancellationToken);
        using var buffer = new MemoryStream();
        var chunk = new byte[81_920];
        int count;
        while ((count = await stream.ReadAsync(chunk, cancellationToken)) > 0)
        {
            if (buffer.Length + count > _maxBytes)
            {
                throw new DocumentProblemException("What is behind this link is too large to read.");
            }

            buffer.Write(chunk, 0, count);
        }

        return buffer.ToArray();
    }

    private static DocumentProblemException Refused() =>
        new("This address cannot be used. Only public websites can be added.");

    private static string ExplanationOf(HttpStatusCode status) => status switch
    {
        HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden or HttpStatusCode.TooManyRequests =>
            "This website does not allow us to read the page. It may need a sign-in. You can save the page as a "
            + "PDF and add that.",
        HttpStatusCode.NotFound or HttpStatusCode.Gone => "This page does not exist.",
        _ => $"This website answered with an error ({(int)status}). Try again later.",
    };
}
