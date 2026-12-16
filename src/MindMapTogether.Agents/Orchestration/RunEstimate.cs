using MindMapTogether.Agents.Configuration;
using MindMapTogether.Agents.Tools;
using MindMapTogether.Application.Cost;
using MindMapTogether.Application.Usage;
using MindMapTogether.Domain.Maps;

namespace MindMapTogether.Agents.Orchestration;

/// <summary>What a run will probably cost. Nobody knows in advance who will work and for how long.</summary>
public sealed record RunEstimate(decimal Low, decimal High, string Currency)
{
    /// <summary>The instructions, the tools and the conversation that a model gets with every call.</summary>
    private const int FixedInputTokens = 2_000;

    /// <summary>One node on one line of the outline.</summary>
    private const int TokensPerNode = 20;

    /// <summary>For looking something up, suggesting and reporting.</summary>
    private const int CallsPerTurn = 3;

    private const int OutputTokensPerCall = 250;

    /// <summary>
    /// Turns of the most expensive model are nearly the whole cost. The low end has one in every two rounds, the
    /// high end two in every round, with all the searches on the internet that a round may do. Runs with the
    /// real models cost between those two. How far the agents go on the map makes the answers longer, and
    /// at the high end the lead works on every main branch at once.
    /// </summary>
    internal static RunEstimate Make(
        Map map, MapState state, int rounds, IReadOnlyList<AgentDefinition> agents, AgentRuntimeOptions options,
        bool canSearchWeb, ICostService costs)
    {
        var nodes = state.Nodes.Values.Count(node => node.IsActive());
        var reach = options.For(map.Settings.Reach);
        var branches = Math.Clamp(state.ChildrenOf(state.RootNodeId).Count, 1, reach.ParallelBranches);
        var input = FixedInputTokens + Math.Min(nodes * TokensPerNode, options.MaxMapTokens);
        var plan = CostOf(options.LightDeployment, calls: 1);
        var turn = agents.Where(agent => agent.Id != AgentRegistry.FacilitatorId)
            .Select(agent => CostOf(agent.Deployment, CallsPerTurn)).DefaultIfEmpty().Max();
        var searches = canSearchWeb && map.Settings.WebResearchEnabled
            && agents.Any(agent => agent.Tools.Contains(AgentToolbox.SearchWeb))
                ? costs.CostOf(options.LightDeployment, new UsageAmounts(Searches: options.MaxWebSearchesPerRound))
                : 0;
        var low = plan + (turn / 2);
        var high = plan + (turn * 2 * branches) + searches;
        return new RunEstimate(
            Math.Round(low * rounds, 4), Math.Round((high * rounds) + plan, 4), costs.Currency);

        // After the first call, a model has most of its input in its cache.
        decimal CostOf(string deployment, int calls) => costs.CostOf(deployment, new UsageAmounts(
            InputTokens: input * calls, CachedInputTokens: input * (calls - 1), CacheWriteTokens: input,
            OutputTokens: OutputTokensPerCall * reach.OutputFactor * calls));
    }
}
