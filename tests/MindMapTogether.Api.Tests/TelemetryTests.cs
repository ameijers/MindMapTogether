using System.Diagnostics;

namespace MindMapTogether.Api.Tests;

/// <summary>
/// What ends up in telemetry. Runs on its own: telemetry listens to the whole process, so another
/// API that runs at the same time would also change the traces of this one.
/// </summary>
[Collection(nameof(TelemetryTests))]
[CollectionDefinition(nameof(TelemetryTests), DisableParallelization = true)]
public sealed class TelemetryTests
{
    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    /// <summary>Also not with Azure Monitor, which shows the query of every URL unless told not to.</summary>
    [Theory]
    [InlineData("")]
    [InlineData("InstrumentationKey=00000000-0000-0000-0000-000000000001;IngestionEndpoint=https://localhost:1/;LiveEndpoint=https://localhost:1/")]
    public async Task Token_in_the_url_does_not_end_up_in_traces(string azureMonitor)
    {
        await using var api = new ApiFactory().With("APPLICATIONINSIGHTS_CONNECTION_STRING", azureMonitor);

        // The trace of a request ends just after its response, so we have to wait for it. Its id keeps
        // it apart from what other tests do at the same time.
        var traceId = ActivityTraceId.CreateRandom();
        var finished = new TaskCompletionSource();
        var values = new List<string>();
        using var listener = new ActivityListener
        {
            ShouldListenTo = _ => true,
            Sample = (ref ActivityCreationOptions<ActivityContext> _) => ActivitySamplingResult.AllDataAndRecorded,
            ActivityStopped = activity =>
            {
                if (activity.TraceId != traceId)
                {
                    return;
                }

                lock (values)
                {
                    values.AddRange(activity.TagObjects.Select(tag => $"{tag.Key}={tag.Value}"));
                    if (activity.Kind == ActivityKind.Server)
                    {
                        finished.TrySetResult();
                    }
                }
            },
        };
        ActivitySource.AddActivityListener(listener);
        var token = TestTokens.For("alice");

        using var client = api.ClientOf(null);
        client.DefaultRequestHeaders.Add("traceparent", $"00-{traceId}-{ActivitySpanId.CreateRandom()}-01");
        using var response = await client.PostAsync(
            new Uri($"/hubs/map/negotiate?negotiateVersion=1&access_token={token}", UriKind.Relative), null, Cancel);

        await finished.Task.WaitAsync(TimeSpan.FromSeconds(10), Cancel);
        lock (values)
        {
            values.ShouldContain(value => value.Contains("/hubs/map", StringComparison.Ordinal));
            values.ShouldNotContain(value => value.Contains(token, StringComparison.Ordinal));
        }
    }
}
