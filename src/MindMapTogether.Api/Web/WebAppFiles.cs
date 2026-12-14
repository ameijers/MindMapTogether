using Microsoft.Net.Http.Headers;

namespace MindMapTogether.Api.Web;

/// <summary>
/// Serves the web app from wwwroot, which `dotnet publish` fills. During development there is no
/// such folder: there the Vite dev server does this, and sends API calls here.
/// </summary>
internal static class WebAppFiles
{
    private const string StartPage = "index.html";

    /// <summary>Every address that looks like a page, such as /maps/{id}. Not the API and the hub.</summary>
    private const string PagePattern = "{*path:nonfile:regex(^(?!(api|hubs)(/|$)))}";

    public static WebApplicationBuilder AddWebApp(this WebApplicationBuilder builder)
    {
        // Only files that are the same for everybody. Compressing answers with personal data over
        // HTTPS can reveal parts of them (the BREACH attack).
        builder.Services.AddResponseCompression(options =>
        {
            options.EnableForHttps = true;
            options.MimeTypes = ["text/javascript", "text/css", "text/html", "image/svg+xml"];
        });
        return builder;
    }

    /// <summary>The files, also for people who have not signed in yet.</summary>
    public static void UseWebApp(this WebApplication app)
    {
        if (HasWebApp(app))
        {
            app.UseResponseCompression();
            app.UseDefaultFiles();
            app.UseStaticFiles(Options);
        }
    }

    /// <summary>The start page for addresses that only the router in the browser knows.</summary>
    public static void MapWebApp(this WebApplication app)
    {
        if (HasWebApp(app))
        {
            app.MapFallbackToFile(PagePattern, StartPage, Options).AllowAnonymous();
        }
    }

    private static bool HasWebApp(WebApplication app) =>
        app.Environment.WebRootFileProvider.GetFileInfo(StartPage).Exists;

    private static StaticFileOptions Options { get; } = new()
    {
        OnPrepareResponse = context =>
        {
            var headers = context.Context.Response.Headers;

            // Vite puts a hash in the names of these files, so their content never changes. The pages
            // refer to them and must always be fresh.
            headers[HeaderNames.CacheControl] = context.Context.Request.Path.StartsWithSegments("/assets")
                ? "public, max-age=31536000, immutable"
                : "no-cache";
            headers[HeaderNames.XContentTypeOptions] = "nosniff";

            // Other sites cannot show the app in a frame and trick people into clicking in it. MSAL
            // renews tokens in a frame of our own.
            headers[HeaderNames.ContentSecurityPolicy] = "frame-ancestors 'self'";
        },
    };
}
