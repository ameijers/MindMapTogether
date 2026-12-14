using MindMapTogether.Agents.Orchestration;
using MindMapTogether.Agents.Tools;
using MindMapTogether.Domain.Chat;
using MindMapTogether.Domain.Documents;
using MindMapTogether.Domain.Maps;

namespace MindMapTogether.Agents.Context;

/// <summary>The first message for a model: what the map is for and what has been said.</summary>
internal static class Situation
{
    public static string Describe(
        Round round,
        MapState state,
        IReadOnlyList<ChatMessage> history,
        IReadOnlyList<DocumentInfo> documents,
        ToolServices services)
    {
        var map = round.Map;
        var people = string.Join(", ", map.Members.Select(member => UntrustedText.OneLine(member.DisplayName)));
        var goal = map.Goal.Length > 0 ? map.Goal : "(not given)";
        return $"""
            {round.Untrusted.Explanation}

            About the map:
            {round.Untrusted.Wrap($"Title: {UntrustedText.OneLine(map.Title)}\nGoal: {goal}\nPeople: {people}")}
            The outcome should be: {map.OutcomeType}.
            {DescribeDocuments(round, documents)}
            {DescribeInternet(map, services)}

            The last part of the conversation, oldest message first:
            {round.Untrusted.Wrap(Transcript.Write(history, state, round.Aliases, services.Options.MaxHistoryTokens))}
            """;
    }

    /// <summary>Also when it is off: people ask for it, and should hear how they can get it.</summary>
    private static string DescribeInternet(Map map, ToolServices services) =>
        services.CanSearchWeb(map) ? "The internet is switched on for this map: it is a source for the Researcher and the Explorer."
        : services.Web.IsAvailable ? "The internet is switched off for this map. The owner can switch it on with \"Use the internet\" in the Documents panel."
        : "The agents cannot search the internet.";

    private static string DescribeDocuments(Round round, IReadOnlyList<DocumentInfo> documents) =>
        documents.Count == 0
            ? "There are no documents on this map."
            : "These documents are on the map. Their text can be searched:\n" + round.Untrusted.Wrap(string.Join(
                '\n', documents.Select(document => $"- {UntrustedText.OneLine(document.Title)}")));
}
