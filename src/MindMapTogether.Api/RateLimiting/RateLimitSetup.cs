using System.Globalization;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Options;
using MindMapTogether.Api.Security;

namespace MindMapTogether.Api.RateLimiting;

internal static class RateLimitSetup
{
    /// <summary>For endpoints that add or read documents; it counts next to the general limit.</summary>
    public const string DocumentPolicy = "documents";

    /// <summary>For quick questions to a model; it counts next to the general limit.</summary>
    public const string SuggestionPolicy = "suggestions";

    private const int SecondsPerWindow = 60;

    /// <summary>Every 10 seconds, what was used a minute ago becomes available again.</summary>
    private const int SegmentsPerWindow = 6;

    public static WebApplicationBuilder AddUserRateLimits(this WebApplicationBuilder builder)
    {
        builder.Services.AddOptions<RateLimitOptions>()
            .BindConfiguration(RateLimitOptions.Section)
            .Validate(
                options => options is
                {
                    RequestsPerMinute: > 0, ChangesPerMinute: > 0, PresenceUpdatesPerMinute: > 0,
                    DocumentsPerMinute: > 0, SuggestionsPerMinute: > 0,
                },
                "All rate limits must be higher than 0.")
            .ValidateOnStart();

        builder.Services.AddRateLimiter(_ => { });
        builder.Services.AddOptions<RateLimiterOptions>().Configure<IOptions<RateLimitOptions>>((limiter, options) =>
        {
            limiter.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
            limiter.OnRejected = WriteRejectionAsync;

            // Runs after sign-in. Without a user there is nothing to limit: only the health checks
            // in development work without one.
            limiter.GlobalLimiter = PartitionedRateLimiter.Create<HttpContext, string>(context =>
                ClaimsCurrentUser.KeyOf(context.User) is { } user
                    ? PerMinute(user, options.Value.RequestsPerMinute)
                    : RateLimitPartition.GetNoLimiter(string.Empty));
            limiter.AddPolicy(DocumentPolicy, context =>
                PerMinute(ClaimsCurrentUser.KeyOf(context.User) ?? string.Empty, options.Value.DocumentsPerMinute));
            limiter.AddPolicy(SuggestionPolicy, context =>
                PerMinute(ClaimsCurrentUser.KeyOf(context.User) ?? string.Empty, options.Value.SuggestionsPerMinute));
        });
        return builder;
    }

    public static RateLimitPartition<string> PerMinute(string user, int limit) =>
        RateLimitPartition.GetSlidingWindowLimiter(user, _ => new SlidingWindowRateLimiterOptions
        {
            PermitLimit = limit,
            Window = TimeSpan.FromSeconds(SecondsPerWindow),
            SegmentsPerWindow = SegmentsPerWindow,
            QueueLimit = 0,
        });

    private static async ValueTask WriteRejectionAsync(OnRejectedContext context, CancellationToken cancellationToken)
    {
        var response = context.HttpContext.Response;
        response.Headers.RetryAfter =
            (SecondsPerWindow / SegmentsPerWindow).ToString(CultureInfo.InvariantCulture);

        await Results.Problem("Too many requests. Please wait a moment.", statusCode: response.StatusCode)
            .ExecuteAsync(context.HttpContext);
    }
}
