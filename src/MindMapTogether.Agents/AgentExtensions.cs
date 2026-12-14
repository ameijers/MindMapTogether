using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using MindMapTogether.Agents.Configuration;
using MindMapTogether.Agents.Orchestration;
using MindMapTogether.Application.Agents;
using MindMapTogether.Application.Live;

namespace MindMapTogether.Agents;

public static class AgentExtensions
{
    /// <summary>
    /// Adds the agents of the "Agents" section. They need an <see cref="IChatModelFactory"/>, an
    /// <see cref="IMapNotifier"/> and an <see cref="IMapActivity"/> from elsewhere.
    /// </summary>
    public static TBuilder AddAgents<TBuilder>(this TBuilder builder)
        where TBuilder : IHostApplicationBuilder
    {
        var options = builder.Configuration.GetSection(AgentRuntimeOptions.Section).Get<AgentRuntimeOptions>()
            ?? new AgentRuntimeOptions();
        if (string.IsNullOrWhiteSpace(options.SpeakerChoiceDeployment))
        {
            throw new InvalidOperationException(
                $"{AgentRuntimeOptions.Section}:{nameof(options.SpeakerChoiceDeployment)} is required.");
        }

        builder.Services.AddSingleton(options);
        builder.Services.AddSingleton(AgentRegistry.Load(builder.Configuration));
        builder.Services.AddSingleton<SpeakerChooser>();
        builder.Services.AddSingleton<RoundRunner>();
        builder.Services.AddSingleton(services => new AgentDispatcher(
            services.GetRequiredService<RoundRunner>(),
            services.GetRequiredService<IChatModelFactory>(),
            services.GetRequiredService<IMapActivity>(),
            options,
            services.GetRequiredService<TimeProvider>(),
            services.GetRequiredService<ILogger<AgentDispatcher>>()));
        builder.Services.AddHostedService(services => services.GetRequiredService<AgentDispatcher>());
        return builder;
    }
}
