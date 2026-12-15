using System.Collections.Concurrent;
using System.Diagnostics.Metrics;
using MindMapTogether.Application.Telemetry;
using static MindMapTogether.Agents.Tests.FakeChatModel;

namespace MindMapTogether.Agents.Tests;

/// <summary>The numbers behind the dashboards arrive, with names of kinds and never of maps or people.</summary>
public sealed class AppMetricsTests : IDisposable
{
    private readonly AgentFixture _fixture = new();
    private readonly MeterListener _listener = new();
    private readonly ConcurrentBag<(string Name, double Value, Dictionary<string, object?> Tags)> _measured = [];

    public AppMetricsTests()
    {
        _listener.InstrumentPublished = (instrument, listener) =>
        {
            if (instrument.Meter.Name == AppMetrics.MeterName)
            {
                listener.EnableMeasurementEvents(instrument);
            }
        };
        _listener.SetMeasurementEventCallback<long>((instrument, value, tags, _) => Add(instrument, value, tags));
        _listener.SetMeasurementEventCallback<double>((instrument, value, tags, _) => Add(instrument, value, tags));
        _listener.Start();
    }

    public void Dispose()
    {
        _listener.Dispose();
        _fixture.Dispose();
    }

    [Fact]
    public async Task A_round_counts_its_run_its_turn_and_its_cost()
    {
        _fixture.Model.Script("explorer", Text("Soup."));

        await _fixture.SayAsync(AgentFixture.Alice, "Ideas?", "explorer");

        // Other tests run at the same time and count as well, so this looks for its own kinds.
        Measured("mindmap.runs.started").ShouldContain(tags => Equals(tags["mode"], "Interactive"));
        Measured("mindmap.runs.ended").ShouldContain(
            tags => Equals(tags["mode"], "Interactive") && Equals(tags["status"], "Completed"));
        Measured("mindmap.agent.turn.duration").ShouldContain(
            tags => Equals(tags["agent"], "explorer") && Equals(tags["outcome"], "ok"));
        Measured("mindmap.model.cost").ShouldContain(tags => Equals(tags["agent"], "explorer"));
        _measured.SelectMany(item => item.Tags.Keys).Distinct()
            .ShouldBeSubsetOf(["mode", "status", "agent", "outcome", "deployment", "kind"]);
    }

    private IEnumerable<Dictionary<string, object?>> Measured(string name) =>
        _measured.Where(item => item.Name == name).Select(item => item.Tags);

    private void Add(Instrument instrument, double value, ReadOnlySpan<KeyValuePair<string, object?>> tags) =>
        _measured.Add((instrument.Name, value, tags.ToArray().ToDictionary(tag => tag.Key, tag => tag.Value)));
}
