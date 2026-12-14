using Azure.Core;

namespace MindMapTogether.Infrastructure.Foundry;

/// <summary>
/// Keeps a token for as long as it is valid. The OpenAI client asks for one with every call, and
/// not every kind of sign-in remembers it: through the Azure CLI that takes seconds each time.
/// Only for one scope. Two calls at the same time may both sign in, which does no harm.
/// </summary>
internal sealed class CachedCredential(TokenCredential inner, TimeProvider timeProvider) : TokenCredential
{
    /// <summary>A call can take minutes, so a token is replaced well before it ends.</summary>
    private static readonly TimeSpan Margin = TimeSpan.FromMinutes(5);

    private volatile Kept? _kept;

    public override AccessToken GetToken(TokenRequestContext requestContext, CancellationToken cancellationToken) =>
        (Valid ?? Keep(inner.GetToken(requestContext, cancellationToken))).Token;

    public override async ValueTask<AccessToken> GetTokenAsync(
        TokenRequestContext requestContext, CancellationToken cancellationToken) =>
        (Valid ?? Keep(await inner.GetTokenAsync(requestContext, cancellationToken))).Token;

    private Kept? Valid =>
        _kept is { } kept && kept.Token.ExpiresOn - Margin > timeProvider.GetUtcNow() ? kept : null;

    private Kept Keep(AccessToken token) => _kept = new Kept(token);

    private sealed record Kept(AccessToken Token);
}
