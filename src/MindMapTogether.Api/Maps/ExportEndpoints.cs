using MindMapTogether.Api.Contracts;
using MindMapTogether.Api.RateLimiting;
using MindMapTogether.Application.Export;
using MindMapTogether.Application.Maps;
using MindMapTogether.Application.Security;

namespace MindMapTogether.Api.Maps;

/// <summary>Exports of a map, and a new map from an exported JSON file.</summary>
internal static class ExportEndpoints
{
    /// <summary>On top of a limit, so that we can still explain that something is too large.</summary>
    private const int ExtraBytes = 1024 * 1024;

    public static WebApplicationBuilder AddExports(this WebApplicationBuilder builder)
    {
        builder.Services.AddSingleton<MapExportService>();
        builder.Services.AddSingleton<MapImportService>();
        return builder;
    }

    public static void MapExportEndpoints(this IEndpointRouteBuilder app)
    {
        var maps = app.MapGroup("/api/maps");

        maps.MapGet("/{id}/export/{format}", (
            string id, string format, HttpResponse response, ICurrentUser user, MapExportService service,
            CancellationToken cancellationToken) =>
            ExportAsync(id, format, image: null, response, user, service, cancellationToken));

        // The image of the map is the body, as a PNG made in the browser.
        maps.MapPost("/{id}/export/word", (
            string id, HttpRequest request, HttpResponse response, ICurrentUser user, MapExportService service,
            CancellationToken cancellationToken) =>
            ExportAsync(id, "word", request.Body, response, user, service, cancellationToken))
            .WithMetadata(new Microsoft.AspNetCore.Mvc.RequestSizeLimitAttribute(MapExportService.MaxImageBytes + ExtraBytes))
            .RequireRateLimiting(RateLimitSetup.DocumentPolicy);

        // The exported file is the body.
        maps.MapPost("/import", (
            HttpRequest request, ICurrentUser user, MapImportService service, CancellationToken cancellationToken) =>
            ImportAsync(request, user, service, cancellationToken))
            .WithMetadata(new Microsoft.AspNetCore.Mvc.RequestSizeLimitAttribute(MapImportService.MaxFileBytes + ExtraBytes))
            .RequireRateLimiting(RateLimitSetup.DocumentPolicy);
    }

    private static async Task<IResult> ExportAsync(
        string id, string format, Stream? image, HttpResponse response, ICurrentUser user, MapExportService service,
        CancellationToken cancellationToken)
    {
        if (FormatOf(format) is not { } known)
        {
            return ApiResults.Problem(
                StatusCodes.Status404NotFound, "Choose one of these formats: markdown, word, json or opml.");
        }

        try
        {
            return ApiResults.From(
                await service.ExportAsync(user, id, known, image, cancellationToken),
                file =>
                {
                    response.Headers.XContentTypeOptions = "nosniff";
                    return Results.File(file.Content, file.ContentType, file.FileName);
                });
        }
        catch (BadHttpRequestException exception)
        {
            return ApiResults.Problem(exception.StatusCode, "The image of the map could not be received. It may be too large.");
        }
    }

    private static async Task<IResult> ImportAsync(
        HttpRequest request, ICurrentUser user, MapImportService service, CancellationToken cancellationToken)
    {
        try
        {
            return ApiResults.From(
                await service.ImportAsync(user, request.Body, cancellationToken),
                map => Results.Created($"/api/maps/{map.Id}", MapResponse.From(map, user.UserId)));
        }
        catch (BadHttpRequestException exception)
        {
            return ApiResults.Problem(exception.StatusCode, "This file could not be received. It may be too large.");
        }
    }

    private static ExportFormat? FormatOf(string format) => format.ToLowerInvariant() switch
    {
        "markdown" => ExportFormat.Markdown,
        "word" => ExportFormat.Word,
        "json" => ExportFormat.Json,
        "opml" => ExportFormat.Opml,
        _ => null,
    };
}
