using MindMapTogether.Agents.Configuration;
using MindMapTogether.Domain.Chat;

namespace MindMapTogether.Agents.Orchestration;

/// <param name="Speakers">Agents that answer, in this order.</param>
/// <param name="RaisedHands">Agents that were asked too, but have to wait for their turn.</param>
/// <param name="LetFacilitatorChoose">Nobody in particular was addressed.</param>
internal sealed record SpeakingOrder(
    IReadOnlyList<AgentDefinition> Speakers,
    IReadOnlyList<AgentDefinition> RaisedHands,
    bool LetFacilitatorChoose = false);

/// <summary>
/// The rules that keep the chat readable (README section 6.1). Agents only speak in reaction to
/// people and each agent at most once per round, so none of them ever speaks twice in a row.
/// </summary>
internal static class ChatRules
{
    public const int MaxSpeakers = 2;

    /// <param name="messages">What people have said since the last round.</param>
    /// <param name="agents">The agents that are switched on for the map.</param>
    public static SpeakingOrder Decide(
        IReadOnlyList<ChatMessage> messages, IReadOnlyList<AgentDefinition> agents)
    {
        var mentioned = messages.SelectMany(message => message.Mentions).Distinct(StringComparer.Ordinal).ToList();
        var addressed = mentioned
            .Select(id => agents.FirstOrDefault(agent => agent.Id == id))
            .OfType<AgentDefinition>()
            .ToList();
        if (addressed.Count > 0)
        {
            return new SpeakingOrder(
                [.. addressed.Take(MaxSpeakers)], [.. addressed.Skip(MaxSpeakers)]);
        }

        // Somebody who only addresses people does not need an agent.
        var isForAnybody = messages.Any(message => message.Mentions.Count == 0);
        return new SpeakingOrder([], [], LetFacilitatorChoose: isForAnybody && agents.Count > 0);
    }
}
