using MindMapTogether.Agents.Orchestration;
using MindMapTogether.Api.Contracts;
using MindMapTogether.Application;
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
            NewMap request, ICurrentUser user, MapService service, AgentDispatcher agents,
            CancellationToken cancellationToken) =>
            ToResult(
                await service.CreateAsync(user, request, cancellationToken),
                map =>
                {
                    // The Facilitator starts the conversation while the browser opens the map.
                    agents.Enqueue(new AgentTrigger(user.TenantId, map.Id, user.UserId, AgentTriggerKind.NewMap));
                    return Results.Created($"/api/maps/{map.Id}", MapResponse.From(map, user.UserId));
                }));

        maps.MapGet("/{id}", async (
            string id, ICurrentUser user, MapService service, CancellationToken cancellationToken) =>
            ToResult(
                await service.GetAsync(user, id, cancellationToken),
                map => Results.Ok(MapResponse.From(map, user.UserId))));

        maps.MapPatch("/{id}", async (
            string id, MapUpdate request, ICurrentUser user, MapService service, CancellationToken cancellationToken) =>
            ToResult(
                await service.UpdateAsync(user, id, request, cancellationToken),
                map => Results.Ok(MapResponse.From(map, user.UserId))));

        maps.MapDelete("/{id}", async (
            string id, ICurrentUser user, MapService service, CancellationToken cancellationToken) =>
            ToResult(await service.DeleteAsync(user, id, cancellationToken), _ => Results.NoContent()));

        maps.MapGet("/{id}/snapshot", async (
            string id, ICurrentUser user, MapService service, CancellationToken cancellationToken) =>
            ToResult(
                await service.GetStateAsync(user, id, cancellationToken),
                state => Results.Ok(SnapshotResponse.From(state))));

        maps.MapGet("/{id}/operations", async (
            string id, long since, ICurrentUser user, MapService service, CancellationToken cancellationToken) =>
            ToResult(
                await service.GetOperationsSinceAsync(user, id, since, cancellationToken),
                page => Results.Ok(OperationPageResponse.From(page))));

        maps.MapGet("/{id}/messages", async (
            string id, string? before, int? count, ICurrentUser user, ChatService service,
            CancellationToken cancellationToken) =>
            ToResult(
                await service.GetLatestAsync(user, id, before, count ?? DefaultMessageCount, cancellationToken),
                messages => Results.Ok(messages.Select(ChatMessageResponse.From))));
    }

    private static IResult ToResult<T>(ServiceResult<T> result, Func<T, IResult> onSuccess)
        where T : class => result.Status switch
        {
            ServiceStatus.Ok => onSuccess(result.Value!),
            ServiceStatus.NotFound => Problem(StatusCodes.Status404NotFound, result.Error),
            ServiceStatus.Forbidden => Problem(StatusCodes.Status403Forbidden, result.Error),
            _ => Problem(StatusCodes.Status400BadRequest, result.Error),
        };

    private static IResult Problem(int statusCode, string? detail) => Results.Problem(detail, statusCode: statusCode);
}
