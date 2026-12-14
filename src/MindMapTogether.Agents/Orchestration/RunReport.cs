using System.Text;
using MindMapTogether.Agents.Configuration;
using MindMapTogether.Agents.Context;
using MindMapTogether.Domain.Runs;

namespace MindMapTogether.Agents.Orchestration;

/// <summary>What the team was asked and what it has done until now, as text for a model.</summary>
internal static class RunReport
{
    public static string Write(Round round, AgentRun run, AgentRegistry registry)
    {
        var text = new StringBuilder(run.Goal is { Length: > 0 } goal
            ? $"What the people asked the team to do:\n{round.Untrusted.Wrap(goal)}\n"
            : "The people gave the team no particular question.\n");
        var rounds = run.Rounds ?? [];
        if (rounds.Count == 0)
        {
            return text.Append("This is the first round, so the team has done nothing yet.").ToString();
        }

        var counts = run.Counts ?? RunCounts.None;
        text.Append("What the team did in this run until now:\n").Append(round.Untrusted.Wrap(string.Join(
            '\n', rounds.SelectMany(item => item.Turns.Select(turn =>
                $"Round {item.Number}, {NameOf(turn.Agent)} ({turn.Suggestions} suggestions): {UntrustedText.OneLine(turn.Text)}")))));
        return text.Append(
            $"\nTogether that is {counts.Nodes} new nodes, {counts.Risks} of them risks, and {counts.Changes} suggested changes.")
            .ToString();

        string NameOf(string id) => registry.All.FirstOrDefault(agent => agent.Id == id)?.Name ?? id;
    }
}
