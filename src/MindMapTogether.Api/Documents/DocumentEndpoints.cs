using System.Net.Mime;
using Microsoft.Extensions.Options;
using MindMapTogether.Agents.Configuration;
using MindMapTogether.Agents.Orchestration;
using MindMapTogether.Api.Contracts;
using MindMapTogether.Api.RateLimiting;
using MindMapTogether.Application.Agents;
using MindMapTogether.Application.Documents;
using MindMapTogether.Application.Security;

namespace MindMapTogether.Api.Documents;

internal static class DocumentEndpoints
{
    /// <summary>On top of the limit for files, so that we can still explain that a file is too large.</summary>
    private const int ExtraBytes = 1024 * 1024;

    public static WebApplicationBuilder AddDocuments(this WebApplicationBuilder builder)
    {
        builder.Services.AddOptions<DocumentOptions>()
            .BindConfiguration(DocumentOptions.Section)
            .Validate(
                options => options is
                {
                    MaxFileMegabytes: > 0 and <= 100, MaxPages: > 0, MaxDocumentsPerMap: > 0, Parallel: > 0,
                },
                "All limits for documents must be higher than 0, and a file can be at most 100 MB.")
            .ValidateOnStart();
        builder.Services.AddSingleton<DocumentBacklog>();
        builder.Services.AddSingleton<DocumentLibrary>();
        builder.Services.AddSingleton<DocumentService>();
        builder.Services.AddHostedService<DocumentWorker>();
        return builder;
    }

    public static void MapDocumentEndpoints(this WebApplication app)
    {
        var options = app.Services.GetRequiredService<IOptions<DocumentOptions>>().Value;
        var documents = app.MapGroup("/api/maps/{mapId}/documents");

        documents.MapGet("/", async (
            string mapId, ICurrentUser user, DocumentService service, IChatModelFactory models,
            AgentRuntimeOptions agents, CancellationToken cancellationToken) =>
            ApiResults.From(
                await service.ListAsync(user, mapId, cancellationToken),
                found => Results.Ok(new DocumentListResponse(
                    service.IsAvailable, models.IsAvailable && agents.AllowWebSearch, options.MaxFileMegabytes, options.MaxDocumentsPerMap, options.MaxPages,
                    [.. found.Select(DocumentResponse.From)]))));

        // The file itself is the body, so nothing has to be kept on disk.
        documents.MapPost("/", (
            string mapId, string? fileName, HttpRequest request, ICurrentUser user, DocumentService service,
            CancellationToken cancellationToken) =>
            AddFileAsync(mapId, fileName, request, user, service, cancellationToken))
            .WithMetadata(new Microsoft.AspNetCore.Mvc.RequestSizeLimitAttribute(options.MaxFileBytes + ExtraBytes))
            .RequireRateLimiting(RateLimitSetup.DocumentPolicy);

        documents.MapPost("/links", async (
            string mapId, NewLinkRequest request, ICurrentUser user, DocumentService service,
            CancellationToken cancellationToken) =>
            ApiResults.From(
                await service.AddLinkAsync(user, mapId, request.Url, cancellationToken),
                document => Results.Ok(DocumentResponse.From(document))))
            .RequireRateLimiting(RateLimitSetup.DocumentPolicy);

        documents.MapGet("/{id}/text", async (
            string mapId, string id, ICurrentUser user, DocumentService service, CancellationToken cancellationToken) =>
            ApiResults.From(
                await service.GetTextAsync(user, mapId, id, cancellationToken),
                document => Results.Ok(DocumentTextResponse.From(document))));

        documents.MapGet("/{id}/file", async (
            string mapId, string id, HttpResponse response, ICurrentUser user, DocumentService service,
            CancellationToken cancellationToken) =>
            ApiResults.From(
                await service.GetFileAsync(user, mapId, id, cancellationToken),
                file =>
                {
                    // Always as a download and without a type: a file must never open as a page of our site.
                    response.Headers.XContentTypeOptions = "nosniff";
                    return Results.File(file.Content, MediaTypeNames.Application.Octet, file.FileName);
                }));

        documents.MapPost("/{id}/read-again", async (
            string mapId, string id, ICurrentUser user, DocumentService service, CancellationToken cancellationToken) =>
            ApiResults.From(
                await service.ReadAgainAsync(user, mapId, id, cancellationToken),
                document => Results.Ok(DocumentResponse.From(document))))
            .RequireRateLimiting(RateLimitSetup.DocumentPolicy);

        documents.MapPost("/{id}/draft", async (
            string mapId, string id, ICurrentUser user, DocumentService service, AgentDispatcher agents,
            IChatModelFactory models, CancellationToken cancellationToken) =>
            ApiResults.From(
                await service.GetForDraftAsync(user, mapId, id, cancellationToken),
                _ =>
                {
                    if (!models.IsAvailable)
                    {
                        return ApiResults.Problem(
                            StatusCodes.Status400BadRequest, "There are no agents in this environment.");
                    }

                    agents.Enqueue(new AgentTrigger(
                        user.TenantId, mapId, user.UserId, AgentTriggerKind.DocumentDraft, DocumentId: id));
                    return Results.Accepted();
                }))
            .RequireRateLimiting(RateLimitSetup.DocumentPolicy);

        documents.MapDelete("/{id}", async (
            string mapId, string id, ICurrentUser user, DocumentService service, CancellationToken cancellationToken) =>
            ApiResults.From(
                await service.DeleteAsync(user, mapId, id, cancellationToken), _ => Results.NoContent()));
    }

    private static async Task<IResult> AddFileAsync(
        string mapId, string? fileName, HttpRequest request, ICurrentUser user, DocumentService service,
        CancellationToken cancellationToken)
    {
        try
        {
            return ApiResults.From(
                await service.AddFileAsync(user, mapId, fileName, request.Body, cancellationToken),
                document => Results.Ok(DocumentResponse.From(document)));
        }
        catch (BadHttpRequestException exception)
        {
            // Far too large, or the connection was broken off.
            return ApiResults.Problem(exception.StatusCode, "This file could not be received. It may be too large.");
        }
    }
}
