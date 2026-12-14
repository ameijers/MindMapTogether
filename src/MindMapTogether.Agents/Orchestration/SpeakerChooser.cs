using System.ComponentModel;
using System.Text.Json;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Logging;
using MindMapTogether.Agents.Configuration;

namespace MindMapTogether.Agents.Orchestration;

/// <summary>The Facilitator as manager of the group chat: asks a model who should answer.</summary>
internal sealed partial class SpeakerChooser(AgentRuntimeOptions options, ILogger<SpeakerChooser> logger)
{
    private static readonly string Instructions = PromptFiles.Read("choose-speaker.md");

    /// <param name="situation">The conversation and the map.</param>
    /// <returns>At most two agents with their task; empty when nobody needs to answer.</returns>
    public async Task<IReadOnlyList<(AgentDefinition Agent, string? Task, IReadOnlyList<string> Branches)>> ChooseAsync(
        IChatClient client, string situation, IReadOnlyList<AgentDefinition> agents, CancellationToken cancellationToken)
    {
        var team = string.Join('\n', agents.Select(agent => $"- {agent.Id}: {agent.Role}"));
        var response = await client.GetResponseAsync<SpeakerChoice>(
            [
                new ChatMessage(ChatRole.System, Instructions),
                new ChatMessage(ChatRole.User, $"The agents you can choose from:\n{team}\n\n{situation}\n\nWho answers?"),
            ],
            new ChatOptions
            {
                MaxOutputTokens = options.SpeakerChoiceMaxOutputTokens,
                Reasoning = new ReasoningOptions { Effort = ReasoningEffort.Low },
            },
            cancellationToken: cancellationToken);

        if (!TryRead(response, out var choice))
        {
            // Somebody said something, so rather one answer too many than none at all.
            LogUnreadableChoice(response.FinishReason?.Value);
            return [(agents[0], null, [])];
        }

        return [.. choice.Speakers
            .Select(speaker => (Agent: agents.FirstOrDefault(agent =>
                string.Equals(agent.Id, speaker.Agent.Trim(), StringComparison.OrdinalIgnoreCase)), speaker.Task,
                speaker.Branches))
            .Where(speaker => speaker.Agent is not null)
            .DistinctBy(speaker => speaker.Agent!.Id)
            .Take(ChatRules.MaxSpeakers)
            .Select(speaker => (speaker.Agent!, (string?)speaker.Task, speaker.Branches ?? []))];
    }

    private static bool TryRead(ChatResponse<SpeakerChoice> response, out SpeakerChoice choice)
    {
        try
        {
            return response.TryGetResult(out choice!) && choice.Speakers is not null;
        }
        catch (JsonException)
        {
            choice = new SpeakerChoice([]);
            return false;
        }
    }

    [LoggerMessage(LogLevel.Warning, "The choice of the next speaker could not be read (finish reason {FinishReason}).")]
    private partial void LogUnreadableChoice(string? finishReason);
}

internal sealed record SpeakerChoice(
    [property: Description("Zero, one or two agents, in the order in which they speak.")]
    IReadOnlyList<ChosenSpeaker> Speakers);

internal sealed record ChosenSpeaker(
    [property: Description("The id of the agent.")] string Agent,
    [property: Description("What this agent should do, in one sentence.")] string Task,
    [property: Description("Two or three nodes, such as n12, to work on at the same time. Empty in most cases.")]
    IReadOnlyList<string>? Branches = null);
