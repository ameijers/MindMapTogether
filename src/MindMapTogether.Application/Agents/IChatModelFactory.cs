using Microsoft.Extensions.AI;

namespace MindMapTogether.Application.Agents;

/// <summary>Gives access to the model deployments in Foundry.</summary>
public interface IChatModelFactory
{
    /// <summary>False when no Foundry resource is configured. The app then works without agents.</summary>
    bool IsAvailable { get; }

    /// <param name="deployment">Name of a deployment, from the configuration of an agent.</param>
    IChatClient Create(string deployment);
}
