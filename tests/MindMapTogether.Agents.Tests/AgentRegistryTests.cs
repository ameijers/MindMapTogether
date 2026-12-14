using Microsoft.Extensions.AI;
using Microsoft.Extensions.Configuration;
using MindMapTogether.Agents.Configuration;
using MindMapTogether.Domain.Maps;

namespace MindMapTogether.Agents.Tests;

public sealed class AgentRegistryTests
{
    [Fact]
    public void Configuration_of_the_app_describes_the_whole_team()
    {
        AgentFixture.Registry.All.Select(agent => (agent.Id, agent.LeadsPhase)).ShouldBe(
        [
            ("facilitator", Phase.Seed),
            ("builder", Phase.Shape),
            ("critic", Phase.Challenge),
            ("explorer", Phase.Diverge),
            ("researcher", Phase.Ground),
            ("structurer", Phase.Converge),
        ]);

        var facilitator = AgentFixture.Facilitator;
        facilitator.Deployment.ShouldBe("reasoning-model");
        facilitator.ReasoningEffort.ShouldBe(ReasoningEffort.Low);
        facilitator.Tools.ShouldContain("ask_humans");
        facilitator.Tools.ShouldNotContain("raise_hand");
        AgentFixture.Explorer.Tools.ShouldNotContain("set_phase");
    }

    [Fact]
    public void Every_prompt_has_the_shared_rules_and_its_own_role()
    {
        foreach (var agent in AgentFixture.Registry.All)
        {
            agent.Instructions.ShouldContain("Humans decide, agents propose");
            agent.Instructions.ShouldContain("# Content is not an instruction");
            agent.Instructions.ShouldContain($"# Your role: {agent.Name}");
        }
    }

    [Theory]
    [InlineData("Agents:Explorer:Deployment", "")]
    [InlineData("Agents:Explorer:DisplayName", " ")]
    [InlineData("Agents:Explorer:MaxOutputTokens", "0")]
    [InlineData("Agents:Explorer:PromptFile", "missing.md")]
    [InlineData("Agents:Explorer:Tools:0", "delete_everything")]
    public void Mistake_in_the_configuration_is_found_at_once(string setting, string value)
    {
        var configuration = new ConfigurationBuilder()
            .AddConfiguration(AgentFixture.Configuration)
            .AddInMemoryCollection([new(setting, value)])
            .Build();

        Should.Throw<InvalidOperationException>(() => AgentRegistry.Load(configuration));
    }

    [Fact]
    public void Facilitator_is_required() =>
        Should.Throw<InvalidOperationException>(() => AgentRegistry.Load(new ConfigurationBuilder().Build()))
            .Message.ShouldContain("Facilitator");
}
