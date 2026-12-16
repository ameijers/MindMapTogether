using MindMapTogether.Agents.Configuration;
using MindMapTogether.Agents.Orchestration;
using MindMapTogether.Api.Contracts;
using MindMapTogether.Api.RateLimiting;
using MindMapTogether.Application.Agents;
using MindMapTogether.Application.Chat;
using MindMapTogether.Application.Maps;
using MindMapTogether.Application.Security;

namespace MindMapTogether.Api.Maps;

internal static class MapEndpoints
{
    private const int DefaultMessageCount = 50;

    public static void MapMapEndpoints(this IEndpointRouteBuilder app)
    {
        var maps = app.MapGroup("/api/maps");

        maps.MapGet("/", async (ICurrentUser user, MapService service, CancellationToken cancellationToken) =>
            (await service.ListAsync(user, cancellationToken)).Select(map => MapResponse.From(map, user.UserId)));

        maps.MapPost("/", async (
            NewMap request, ICurrentUser user, MapService service, CancellationToken cancellationToken) =>
            ApiResults.From(
                await service.CreateAsync(user, request, cancellationToken),
                // The agents wait until people have put something on the map and let them start.
                map => Results.Created($"/api/maps/{map.Id}", MapResponse.From(map, user.UserId))));

        maps.MapPost("/{id}/agents/start", async (
            string id, ICurrentUser user, MapService service, AgentDispatcher agents, IChatModelFactory models,
            CancellationToken cancellationToken) =>
            ApiResults.From(
                await service.GetToEditAsync(user, id, cancellationToken),
                map =>
                {
                    if (!models.IsAvailable)
                    {
                        return ApiResults.Problem(
                            StatusCodes.Status400BadRequest, "There are no agents in this environment.");
                    }

                    // The Facilitator and the Explorer start, with what people have put on the map so far.
                    agents.Enqueue(new AgentTrigger(user.TenantId, map.Id, user.UserId, AgentTriggerKind.NewMap));
                    return Results.Accepted();
                }))
            .RequireRateLimiting(RateLimitSetup.SuggestionPolicy);

        maps.MapGet("/deleted", async (ICurrentUser user, MapService service, CancellationToken cancellationToken) =>
            (await service.ListDeletedAsync(user, cancellationToken)).Select(deleted =>
                new DeletedMapResponse(MapResponse.From(deleted.Map, user.UserId), deleted.DeletedAt)));

        maps.MapPost("/{id}/restore", async (
            string id, ICurrentUser user, MapService service, CancellationToken cancellationToken) =>
            ApiResults.From(
                await service.RestoreAsync(user, id, cancellationToken),
                map => Results.Ok(MapResponse.From(map, user.UserId))));

        // While somebody chooses what a new link means. No content means: choose without help.
        maps.MapPost("/{id}/relation-suggestion", async (
            string id, RelationSuggestionRequest request, ICurrentUser user, RelationSuggester suggester,
            CancellationToken cancellationToken) =>
            ApiResults.From(
                await suggester.SuggestAsync(user, id, request.FromId, request.ToId, cancellationToken),
                answer => answer.Suggestion is { } suggestion ? Results.Ok(suggestion) : Results.NoContent()))
            .RequireRateLimiting(RateLimitSetup.SuggestionPolicy);

        maps.MapGet("/{id}", async (
            string id, ICurrentUser user, MapService service, CancellationToken cancellationToken) =>
            ApiResults.From(
                await service.GetAsync(user, id, cancellationToken),
                map => Results.Ok(MapResponse.From(map, user.UserId))));

        maps.MapPatch("/{id}", async (
            string id, MapUpdate request, ICurrentUser user, MapService service, MapAnnouncer announcer,
            AgentRegistry registry, CancellationToken cancellationToken) =>
        {
            if (request.AgentModels is { } choices && registry.Check(choices) is { } problem)
            {
                return Results.Problem(problem, statusCode: StatusCodes.Status400BadRequest);
            }

            var before = await service.GetAsync(user, id, cancellationToken);
            var updated = await service.UpdateAsync(user, id, request, cancellationToken);
            if (before.Value is { } old && updated.Value is { } map)
            {
                await announcer.SettingsChangedAsync(user, old, map);
            }

            return ApiResults.From(updated, changed => Results.Ok(MapResponse.From(changed, user.UserId)));
        });

        maps.MapDelete("/{id}", async (
            string id, ICurrentUser user, MapService service, CancellationToken cancellationToken) =>
            ApiResults.From(await service.DeleteAsync(user, id, cancellationToken), _ => Results.NoContent()));

        maps.MapGet("/{id}/snapshot", async (
            string id, ICurrentUser user, MapService service, CancellationToken cancellationToken) =>
            ApiResults.From(
                await service.GetStateAsync(user, id, cancellationToken),
                state => Results.Ok(SnapshotResponse.From(state))));

        maps.MapGet("/{id}/operations", async (
            string id, long since, ICurrentUser user, MapService service, CancellationToken cancellationToken) =>
            ApiResults.From(
                await service.GetOperationsSinceAsync(user, id, since, cancellationToken),
                page => Results.Ok(OperationPageResponse.From(page))));

        maps.MapGet("/{id}/messages", async (
            string id, string? before, int? count, ICurrentUser user, ChatService service,
            CancellationToken cancellationToken) =>
            ApiResults.From(
                await service.GetLatestAsync(user, id, before, count ?? DefaultMessageCount, cancellationToken),
                messages => Results.Ok(messages.Select(ChatMessageResponse.From))));
    }
}
