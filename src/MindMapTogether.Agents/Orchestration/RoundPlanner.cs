using System.ComponentModel;
using System.Text.Json;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Logging;
using MindMapTogether.Agents.Configuration;

namespace MindMapTogether.Agents.Orchestration;

/// <summary>
/// The Facilitator during a run: judges what the team has done until now, and plans the next round or
/// decides that it is enough. One call for both, because it needs to read the same things.
/// </summary>
internal sealed partial class RoundPlanner(AgentRuntimeOptions options, ILogger<RoundPlanner> logger)
{
    private static readonly string Instructions = PromptFiles.Read("plan-round.md");

    /// <param name="situation">The conversation, the map, the question and what was done before.</param>
    /// <param name="agents">Who can be chosen, the one with the lead in this phase first.</param>
    public async Task<RoundPlan> PlanAsync(
        IChatClient client, string situation, IReadOnlyList<AgentDefinition> agents, CancellationToken cancellationToken)
    {
        var team = string.Join('\n', agents.Select(agent => $"- {agent.Id}: {agent.Role}"));
        var response = await client.GetResponseAsync<PlanAnswer>(
            [
                new ChatMessage(ChatRole.System, Instructions),
                new ChatMessage(ChatRole.User, $"The agents you can choose from:\n{team}\n\n{situation}\n\nWhat happens in this round?"),
            ],
            new ChatOptions
            {
                MaxOutputTokens = options.RunPlanMaxOutputTokens,
                Reasoning = new ReasoningOptions { Effort = ReasoningEffort.Low },
            },
            cancellationToken: cancellationToken);

        if (!TryRead(response, out var plan))
        {
            LogUnreadablePlan(response.FinishReason?.Value);
            return new RoundPlan($"The {agents[0].Name} goes first.", [new PlannedTurn(agents[0], Task: null, [])]);
        }

        return new RoundPlan(
            plan.Reason.Trim(),
            plan.IsEnough
                ? []
                : [.. (plan.Speakers ?? [])
                    .Select(speaker => (Agent: agents.FirstOrDefault(agent =>
                        string.Equals(agent.Id, speaker.Agent.Trim(), StringComparison.OrdinalIgnoreCase)), Speaker: speaker))
                    .Where(item => item.Agent is not null)
                    .DistinctBy(item => item.Agent!.Id)
                    .Take(options.MaxAgentsPerRunRound)
                    .Select(item => new PlannedTurn(item.Agent!, item.Speaker.Task, item.Speaker.Branches ?? []))]);
    }

    private static bool TryRead(ChatResponse<PlanAnswer> response, out PlanAnswer plan)
    {
        try
        {
            return response.TryGetResult(out plan!) && plan.Reason is not null;
        }
        catch (JsonException)
        {
            plan = new PlanAnswer(false, string.Empty, []);
            return false;
        }
    }

    [LoggerMessage(LogLevel.Warning, "The plan for a round could not be read (finish reason {FinishReason}).")]
    private partial void LogUnreadablePlan(string? finishReason);
}

/// <param name="Reason">Why, in one sentence for people.</param>
/// <param name="Turns">Empty when it is enough.</param>
internal sealed record RoundPlan(string Reason, IReadOnlyList<PlannedTurn> Turns);

/// <param name="Branches">Short ids of nodes to work on at the same time.</param>
internal sealed record PlannedTurn(AgentDefinition Agent, string? Task, IReadOnlyList<string> Branches);

internal sealed record PlanAnswer(
    [property: Description("True when there is nothing useful left to do, so that the run ends.")] bool IsEnough,
    [property: Description("The reason for this plan, or for stopping, in one short sentence.")] string Reason,
    [property: Description("One, two or three agents, in the order in which they work. Empty when it is enough.")]
    IReadOnlyList<ChosenSpeaker>? Speakers);
