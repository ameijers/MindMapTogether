using Azure.Core;
using MindMapTogether.Infrastructure.Foundry;

namespace MindMapTogether.Infrastructure.Tests;

public sealed class CachedCredentialTests
{
    private static readonly TokenRequestContext Request = new(["scope"]);

    private readonly Clock _clock = new();
    private readonly CountingCredential _inner;
    private readonly CachedCredential _credential;

    public CachedCredentialTests()
    {
        _inner = new CountingCredential(_clock);
        _credential = new CachedCredential(_inner, _clock);
    }

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Token_is_used_again_until_just_before_it_ends()
    {
        var first = await _credential.GetTokenAsync(Request, Cancel);
        _clock.Now += TimeSpan.FromMinutes(54);
        (await _credential.GetTokenAsync(Request, Cancel)).Token.ShouldBe(first.Token);

        _clock.Now += TimeSpan.FromMinutes(2);
        (await _credential.GetTokenAsync(Request, Cancel)).Token.ShouldNotBe(first.Token);
        _inner.Count.ShouldBe(2);
    }

    private sealed class Clock : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);

        public override DateTimeOffset GetUtcNow() => Now;
    }

    private sealed class CountingCredential(Clock clock) : TokenCredential
    {
        public int Count { get; private set; }

        public override AccessToken GetToken(TokenRequestContext requestContext, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public override ValueTask<AccessToken> GetTokenAsync(
            TokenRequestContext requestContext, CancellationToken cancellationToken) =>
            ValueTask.FromResult(new AccessToken($"token-{++Count}", clock.Now.AddHours(1)));
    }
}
