# ADR 0015: Choosing models and thinking per map

- **Status:** accepted
- **Source:** README sections 5.1 and 10.1

## Context

Which model each agent uses, and how much it thinks, was only configuration. The Explorer, which writes most ideas, used the fast model with little thinking, and that showed in how general its ideas were. People want to choose better answers for a map that matters, and accept the cost; the cost of a run is visible and the budgets still apply (ADR 0010).

## Decision

**1. New defaults:** the Explorer moves to the reasoning model, and the Facilitator, the Explorer and the Builder think at Medium. Their room for output grows with it, because the thinking counts as output.

**2. The owner of a map can choose per agent the model and the thinking (Low, Medium, High)**, in "Models of the agents" in the cost popover. It is stored in the map's settings (`MapSettings.AgentModels`), only for the agents that differ from the configuration, and an empty list goes back to the defaults. The chat says when it changes.

**3. Only the models that the agents use in the configuration can be chosen.** `GET /api/agents` lists them with each agent's defaults, and the server refuses an unknown agent or model with 400. So a choice never needs a new deployment, an Azure change or a price that is not known.

**4. The choice is applied where the agents of a map are looked up** (`AgentRegistry.EnabledOn`), so the group chat, the runs, the outcome and the cost estimate all use it. More thinking gets more room for output: ×2 for Medium and ×4 for High, compared with Low. The small jobs on `LightDeployment` (picking a speaker, recaps, the outcome in the background, relations) stay on the fast model.

## Alternatives considered

- **An admin page for the whole app:** needs an admin role and a store for app-wide settings, and lets one person raise the cost on every map. Per map is what people asked for.
- **Any deployment by name:** a typo would only fail when the agent runs, and a model without a known price would break the cost tracking.
- **One switch for "better answers" for all agents:** simpler, but the Critic and the Structurer need different things than the Explorer.
