using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using MindMapTogether.Agents.Configuration;
using MindMapTogether.Agents.Orchestration;
using MindMapTogether.Agents.Tools;
using MindMapTogether.Application.Agents;
using MindMapTogether.Application.Live;

namespace MindMapTogether.Agents;

public static class AgentExtensions
{
    /// <summary>
    /// Adds the agents of the "Agents" section. They need an <see cref="IChatModelFactory"/>, an
    /// <see cref="IMapNotifier"/>, an <see cref="IMapActivity"/> and an
    /// <see cref="Application.Cost.ICostService"/> from elsewhere.
    /// </summary>
    public static TBuilder AddAgents<TBuilder>(this TBuilder builder)
        where TBuilder : IHostApplicationBuilder
    {
        var options = builder.Configuration.GetSection(AgentRuntimeOptions.Section).Get<AgentRuntimeOptions>()
            ?? new AgentRuntimeOptions();
        if (string.IsNullOrWhiteSpace(options.LightDeployment))
        {
            throw new InvalidOperationException(
                $"{AgentRuntimeOptions.Section}:{nameof(options.LightDeployment)} is required.");
        }

        builder.Services.AddSingleton(options);
        builder.Services.AddSingleton(AgentRegistry.Load(builder.Configuration));
        builder.Services.AddSingleton<ToolServices>();
        builder.Services.AddSingleton<ModelConnector>();
        builder.Services.AddSingleton<WebSearcher>();
        builder.Services.AddSingleton<RunRecorder>();
        builder.Services.AddSingleton<SpeakerChooser>();
        builder.Services.AddSingleton<RelationSuggester>();
        builder.Services.AddSingleton<RecapWriter>();
        builder.Services.AddSingleton<GroupChat>();
        builder.Services.AddSingleton<RoundRunner>();
        builder.Services.AddSingleton<RoundPlanner>();
        builder.Services.AddSingleton<CheckpointWriter>();
        builder.Services.AddSingleton<AutopilotRunner>();
        builder.Services.AddSingleton<AutopilotService>();
        builder.Services.AddSingleton(services => new AgentDispatcher(
            services.GetRequiredService<RoundRunner>(),
            services.GetRequiredService<AutopilotRunner>(),
            services.GetRequiredService<IChatModelFactory>(),
            services.GetRequiredService<IMapActivity>(),
            services.GetRequiredService<IMapNotifier>(),
            options,
            services.GetRequiredService<TimeProvider>(),
            services.GetRequiredService<ILogger<AgentDispatcher>>()));
        builder.Services.AddHostedService(services => services.GetRequiredService<AgentDispatcher>());
        builder.Services.AddSingleton<OutcomeWriter>();
        builder.Services.AddSingleton(services => new OutcomeKeeper(
            services.GetRequiredService<OutcomeWriter>(),
            services.GetRequiredService<IChatModelFactory>(),
            options.Outcome,
            services.GetRequiredService<TimeProvider>(),
            services.GetRequiredService<ILogger<OutcomeKeeper>>()));
        builder.Services.AddHostedService(services => services.GetRequiredService<OutcomeKeeper>());
        return builder;
    }
}
