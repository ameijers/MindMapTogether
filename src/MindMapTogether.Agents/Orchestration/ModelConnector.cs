using Microsoft.Extensions.AI;
using Microsoft.Extensions.Logging;
using MindMapTogether.Application.Agents;
using MindMapTogether.Application.Usage;
using MindMapTogether.Domain.Maps;

namespace MindMapTogether.Agents.Orchestration;

/// <summary>Gives clients that trace and record every single call, also when tools are used in between.</summary>
internal sealed class ModelConnector(
    IChatModelFactory models, IUsageRepository usage, TimeProvider timeProvider, ILogger<ModelConnector> logger)
{
    public IChatClient Connect(Round round, Phase phase, string deployment, string agentName) =>
        new ChatClientBuilder(new UsageRecordingChatClient(
                models.Create(deployment), usage, timeProvider, logger, round, agentName, deployment, phase))
            .UseOpenTelemetry(sourceName: AgentTelemetry.SourceName, configure: telemetry =>
                telemetry.EnableSensitiveData = false)
            .Build();
}
