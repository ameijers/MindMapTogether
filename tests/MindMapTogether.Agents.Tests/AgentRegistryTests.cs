using Microsoft.Extensions.AI;
using Microsoft.Extensions.Configuration;
using MindMapTogether.Agents.Configuration;
using MindMapTogether.Application.Maps;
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
        facilitator.ReasoningEffort.ShouldBe(ReasoningEffort.Medium);
        (AgentFixture.Explorer.Deployment, AgentFixture.Explorer.ReasoningEffort)
            .ShouldBe(("reasoning-model", ReasoningEffort.Medium));
        facilitator.Tools.ShouldContain("add_to_brief");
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
    public void Owner_of_a_map_can_choose_another_model_and_more_thinking_for_an_agent()
    {
        var registry = AgentFixture.Registry;
        registry.Models.ShouldBe(["fast-model", "reasoning-model"]);
        var critic = AgentFixture.Agent("critic");
        var map = new Map(
            "map", "tenant", "Map", "", OutcomeType.Plan, Phase.Seed, "alice", [],
            MapService.DefaultSettings with { AgentModels = [new("critic", "fast-model", ThinkingLevel.High)] },
            0, DateTimeOffset.UtcNow, DateTimeOffset.UtcNow);

        var chosen = registry.EnabledOn(map).Single(agent => agent.Id == "critic");

        (chosen.Deployment, chosen.ReasoningEffort, chosen.MaxOutputTokens)
            .ShouldBe(("fast-model", ReasoningEffort.High, critic.MaxOutputTokens * 4));
        registry.EnabledOn(map).Single(agent => agent.Id == "explorer").ShouldBe(AgentFixture.Explorer);
        AgentRegistry.WithChoice(AgentFixture.Explorer, [new("explorer", "fast-model", ThinkingLevel.Low)])
            .MaxOutputTokens.ShouldBe(AgentFixture.Explorer.MaxOutputTokens / 2);
    }

    [Fact]
    public void Only_agents_and_models_that_exist_can_be_chosen()
    {
        var registry = AgentFixture.Registry;
        registry.Check([new("critic", "reasoning-model", ThinkingLevel.Low)]).ShouldBeNull();
        registry.Check([new("hacker", "fast-model", ThinkingLevel.Low)]).ShouldNotBeNull();
        registry.Check([new("critic", "gpt-expensive", ThinkingLevel.Low)]).ShouldNotBeNull();
    }

    [Fact]
    public void Facilitator_is_required() =>
        Should.Throw<InvalidOperationException>(() => AgentRegistry.Load(new ConfigurationBuilder().Build()))
            .Message.ShouldContain("Facilitator");
}
