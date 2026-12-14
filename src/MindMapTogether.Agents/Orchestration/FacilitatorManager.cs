using Microsoft.Agents.AI;
using Microsoft.Agents.AI.Workflows;
using Microsoft.Extensions.AI;

namespace MindMapTogether.Agents.Orchestration;

/// <summary>
/// Manages the group chat of one round: gives the floor to the chosen agents, one after the other,
/// and ends the round earlier when one of them could not answer.
/// </summary>
internal sealed class FacilitatorManager(IReadOnlyList<AIAgent> speakers, Round round) : GroupChatManager
{
    protected override ValueTask<AIAgent> SelectNextAgentAsync(
        IReadOnlyList<ChatMessage> history, CancellationToken cancellationToken = default) =>
        ValueTask.FromResult(speakers[IterationCount]);

    protected override ValueTask<bool> ShouldTerminateAsync(
        IReadOnlyList<ChatMessage> history, CancellationToken cancellationToken = default) =>
        ValueTask.FromResult(round.HasFailed || IterationCount >= speakers.Count);
}
