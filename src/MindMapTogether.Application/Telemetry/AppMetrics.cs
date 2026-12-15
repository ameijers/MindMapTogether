using System.Diagnostics;
using System.Diagnostics.Metrics;

namespace MindMapTogether.Application.Telemetry;

/// <summary>
/// The numbers behind the dashboards and alerts (README §16). The tags are names of a few kinds, such
/// as an agent or a status: never a map, a person or what was said, so nobody can be followed through
/// them and their number stays small.
/// </summary>
public static class AppMetrics
{
    public const string MeterName = "MindMapTogether";

    private static readonly Meter Meter = new(MeterName);

    private static readonly Counter<long> RunsStarted = Meter.CreateCounter<long>(
        "mindmap.runs.started", "{run}", "Runs of the agents that started: one round or a whole run of the team.");

    private static readonly Counter<long> RunsEnded = Meter.CreateCounter<long>(
        "mindmap.runs.ended", "{run}", "Runs of the agents that ended, by how they ended.");

    private static readonly Counter<long> DocumentsRead = Meter.CreateCounter<long>(
        "mindmap.documents.read", "{document}", "Documents and links that were read, or could not be read.");

    private static readonly Counter<double> ModelCost = Meter.CreateCounter<double>(
        "mindmap.model.cost", "{currency}", "What the models cost, in the currency of the price list.");

    private static readonly Histogram<double> TurnDuration = Meter.CreateHistogram<double>(
        "mindmap.agent.turn.duration", "s", "How long an agent took for one turn.");

    /// <param name="mode">Interactive (a reaction in the chat), Background or Autopilot.</param>
    public static void RunStarted(string mode) => RunsStarted.Add(1, new TagList { { "mode", mode } });

    /// <param name="status">Completed, Failed, Stopped or BudgetReached.</param>
    public static void RunEnded(string mode, string status) =>
        RunsEnded.Add(1, new TagList { { "mode", mode }, { "status", status } });

    /// <param name="kind">File or Link.</param>
    /// <param name="outcome">read, or why not: problem, timeout, budget or error.</param>
    public static void DocumentRead(string kind, string outcome) =>
        DocumentsRead.Add(1, new TagList { { "kind", kind }, { "outcome", outcome } });

    public static void CostRecorded(string agent, string deployment, decimal cost) =>
        ModelCost.Add((double)cost, new TagList { { "agent", agent }, { "deployment", deployment } });

    public static void TurnTaken(string agent, TimeSpan duration, bool succeeded) =>
        TurnDuration.Record(
            duration.TotalSeconds, new TagList { { "agent", agent }, { "outcome", succeeded ? "ok" : "failed" } });
}
