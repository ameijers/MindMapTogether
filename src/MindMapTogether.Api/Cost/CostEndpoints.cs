using MindMapTogether.Agents.Orchestration;
using MindMapTogether.Api.Contracts;
using MindMapTogether.Application.Cost;
using MindMapTogether.Application.Security;

namespace MindMapTogether.Api.Cost;

/// <summary>What the agents cost, and what they did when they worked by themselves.</summary>
internal static class CostEndpoints
{
    public static void MapCostEndpoints(this IEndpointRouteBuilder app)
    {
        // There is no way to ask for the usage of somebody else.
        app.MapGet("/api/me/usage", async (
            ICurrentUser user, CostOverviewService service, CancellationToken cancellationToken) =>
            await service.GetMineAsync(user, cancellationToken));

        var map = app.MapGroup("/api/maps/{mapId}");
        map.MapGet("/usage", async (
            string mapId, ICurrentUser user, CostOverviewService service, CancellationToken cancellationToken) =>
            ApiResults.From(await service.GetMapAsync(user, mapId, cancellationToken), Results.Ok));

        map.MapGet("/runs", async (
            string mapId, ICurrentUser user, AutopilotService service, CancellationToken cancellationToken) =>
            ApiResults.From(
                await service.ListAsync(user, mapId, cancellationToken),
                runs => Results.Ok(runs.Select(RunResponse.From))));

        map.MapGet("/runs/estimate", async (
            string mapId, int rounds, ICurrentUser user, AutopilotService service,
            CancellationToken cancellationToken) =>
            ApiResults.From(await service.EstimateAsync(user, mapId, rounds, cancellationToken), Results.Ok));
    }
}
