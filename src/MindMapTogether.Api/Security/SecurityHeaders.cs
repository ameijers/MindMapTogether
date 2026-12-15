using Microsoft.Net.Http.Headers;
using MindMapTogether.Api.Hubs;

namespace MindMapTogether.Api.Security;

/// <summary>
/// Headers that tell the browser what the app may do, on every answer: pages, files and the API.
/// </summary>
internal static class SecurityHeaders
{
    /// <summary>A year, in seconds.</summary>
    private const string StrictTransport = "max-age=31536000";

    public static void UseSecurityHeaders(this WebApplication app)
    {
        var policy = ContentPolicyOf(app.Configuration);
        var isDevelopment = app.Environment.IsDevelopment();

        app.Use((context, next) =>
        {
            // Set at the last moment, so that an error page that starts over gets them as well.
            context.Response.OnStarting(() =>
            {
                Add(context.Response.Headers, policy, isDevelopment);
                return Task.CompletedTask;
            });
            return next(context);
        });
    }

    private static void Add(IHeaderDictionary headers, string policy, bool isDevelopment)
    {
        headers[HeaderNames.ContentSecurityPolicy] = policy;
        headers[HeaderNames.XContentTypeOptions] = "nosniff";

        // Links in chat and documents lead to other sites; they don't need to know where from.
        headers["Referrer-Policy"] = "no-referrer";

        // Azure only lets HTTPS in. Locally the browser would remember it for localhost.
        if (!isDevelopment)
        {
            headers[HeaderNames.StrictTransportSecurity] = StrictTransport;
        }
    }

    /// <summary>
    /// Only the scripts of our own build run. Styles may be inline, because Fluent UI writes them while
    /// the app runs. Besides our own address, the browser only talks to the sign-in service, and to
    /// Azure SignalR Service when we use it. MSAL renews tokens in a frame of its own; other sites
    /// cannot show the app in a frame and trick people into clicking in it.
    /// </summary>
    public static string ContentPolicyOf(IConfiguration configuration)
    {
        var signIn = OriginOf(configuration[$"{AuthenticationSetup.Section}:Instance"]);
        var signalR = OriginOf(configuration[SignalRSetup.EndpointSetting]);
        var connect = string.Join(' ', new[]
        {
            "'self'", signIn, signalR, signalR is null ? null : "wss://" + new Uri(signalR).Authority,
        }.OfType<string>());
        var frames = signIn is null ? "'self'" : $"'self' {signIn}";

        return string.Join("; ",
            "default-src 'self'",
            "script-src 'self'",
            "style-src 'self' 'unsafe-inline'",
            "img-src 'self' data: blob:",
            "font-src 'self' data:",
            $"connect-src {connect}",
            $"frame-src {frames}",
            "frame-ancestors 'self'",
            "object-src 'none'",
            "base-uri 'self'",
            "form-action 'self'");
    }

    private static string? OriginOf(string? address) =>
        Uri.TryCreate(address, UriKind.Absolute, out var uri) && uri.Scheme == Uri.UriSchemeHttps
            ? uri.GetLeftPart(UriPartial.Authority)
            : null;
}
