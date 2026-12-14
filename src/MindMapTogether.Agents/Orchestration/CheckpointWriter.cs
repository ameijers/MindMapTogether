using System.ComponentModel;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Logging;
using MindMapTogether.Agents.Configuration;
using MindMapTogether.Agents.Context;
using MindMapTogether.Domain.Maps;
using MindMapTogether.Domain.Runs;

namespace MindMapTogether.Agents.Orchestration;

/// <param name="IsPhaseFinished">The Facilitator can suggest to go on to the next phase.</param>
internal sealed record CheckpointText(
    [property: Description("Two or three sentences for the people who come back.")] string Text,
    [property: Description("Whether the map has what the current phase is for.")] bool IsPhaseFinished);

/// <summary>Tells people at the end of a run what deserves their attention.</summary>
internal sealed partial class CheckpointWriter(
    ModelConnector models, AgentRuntimeOptions options, ILogger<CheckpointWriter> logger)
{
    private static readonly string Instructions = PromptFiles.Read("checkpoint.md");

    /// <summary>Null when it did not work. The numbers and the report are there anyway.</summary>
    public async Task<CheckpointText?> WriteAsync(
        Round round, MapState state, AgentRun run, AgentRegistry registry, CancellationToken cancellationToken)
    {
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        limit.CancelAfter(options.MaxRoundTime);
        try
        {
            using var client = models.Connect(round, state.Phase, options.LightDeployment, AgentRegistry.FacilitatorId);
            var accepted = run.Counts is { Accepted: > 0 and var count }
                ? $"New nodes that were accepted automatically: {count}. The person who started the run chose that."
                : "Nothing was accepted automatically.";
            var response = await client.GetResponseAsync<CheckpointText>(
                [
                    new ChatMessage(ChatRole.System, Instructions),
                    new ChatMessage(
                        ChatRole.User,
                        $"""
                        {round.Untrusted.Explanation}

                        The goal of the map:
                        {round.Untrusted.Wrap(round.Map.Goal.Length > 0 ? round.Map.Goal : "(not given)")}

                        {RunReport.Write(round, run, registry)}

                        The map as it is now:
                        {round.Untrusted.Wrap(MapOutline.OfMap(state, round.Aliases, options.MaxMapTokens))}

                        {accepted}
                        The current phase is {state.Phase}. Write the text for the people.
                        """),
                ],
                new ChatOptions
                {
                    MaxOutputTokens = options.CheckpointMaxOutputTokens,
                    Reasoning = new ReasoningOptions { Effort = ReasoningEffort.Low },
                },
                cancellationToken: limit.Token);
            return response.TryGetResult(out var text) && !string.IsNullOrWhiteSpace(text.Text) ? text : null;
        }
        catch (BudgetUsedUpException)
        {
            return null;
        }
        catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
        {
            LogFailed(exception, round.MapId);
            return null;
        }
    }

    [LoggerMessage(LogLevel.Warning, "The text at the end of a run on map {MapId} could not be written.")]
    private partial void LogFailed(Exception exception, string mapId);
}
