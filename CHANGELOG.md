# Changelog

What changed per release. The design is in [README.md](README.md), the decisions in [docs/adr/](docs/adr/).

## After phase 1 (December 2026)

- A line under the phases, notes on nodes (off, short or full), a menu on a node, and agents that see more of the map.
- How far the agents go per map: Focused, Thorough or Deep, with nested suggestions up to three levels ([ADR 0013](docs/adr/0013-how-far-the-agents-go.md)).
- On a new map the agents wait until people let them start.
- A brief per map that every agent reads, which the Facilitator keeps up to date, and instructions to be concrete ([ADR 0014](docs/adr/0014-the-brief.md)).
- The owner chooses per agent the model and how much it thinks; new defaults for the Facilitator, the Explorer and the Builder ([ADR 0015](docs/adr/0015-models-per-map.md)).

## Phase 1 (December 2026)

The first complete version: 1–4 people and a team of agents work on one map and in one chat, and end with an Outcome and next steps.

### Step 0: Foundation
- Solution layout, Aspire for local development, OpenTelemetry, health checks, lint and format checks, CI.
- All Azure resources go in their own resource group.

### Step 1: Domain model and operation engine
- Maps, nodes, edges, chat and the Outcome as immutable records.
- The operation engine validates intents, assigns sequence numbers, stores operations and updates the snapshot. It is the only thing that changes a map.

### Step 2: API, storage and sign-in
- Minimal API and SignalR hub, Cosmos DB storage with `tenantId` on every entity and in every query, sign-in with Entra ID, roles per map (Owner, Editor, Viewer).

### Step 3: Web app
- Sign-in, the list of maps and the room: canvas with React Flow, outline, chat and presence, with Fluent UI v9.

### Step 4: Azure environment
- Bicep and `azd` for Container Apps, Cosmos DB, Storage, SignalR Service, Foundry and monitoring, all with managed identity and no keys.

### Step 5: Agents
- The agent runtime with Microsoft Agent Framework: Facilitator, Explorer, Researcher, Critic, Structurer and Builder.
- Agents only propose: their changes are ghosts that people accept or reject.
- Phases (Seed, Diverge, Ground, Challenge, Converge, Shape) and the Outcome. The agents are visible in the Foundry portal.

### Step 6: Documents and links
- Upload files and add links; Content Understanding reads them and Foundry IQ / AI Search makes them searchable per map.
- Optional internet search per map, switched on by the owner.

### Step 7: A clear conversation and autopilot
- Who answers is chosen per message, and the status line says whose turn it is.
- Autopilot: the team works by itself for a number of rounds within a budget, with checkpoints.
- Costs per agent, map and person, with budgets.

### Step 8: Export and import
- Export as JSON, Markdown, OPML, PNG, SVG and a Word report; start a new map from a JSON export.

### Step 9: Working with the map
- Search, tags, Markdown notes, branch colours, links between any two nodes with a suggested relation, an editable outline and presenting.
- Paste lists as nodes, several layouts, tasks, history playback, and restoring deleted maps.
- The look of a node and what nodes show.
- Groups of nodes, and nodes under more than one node.
- PDF export was left out: the Word report covers it.

### Step 10: Hardening
- Security review: a test that every map route hides maps from non-members and other tenants, security headers (CSP, HSTS, no framing), a rate limit on relation suggestions.
- Prompt-injection tests over every agent; messages from other agents are now marked as untrusted too.
- The connection status is shown and announced.
- Accessibility: checked with axe-core, a contrast test on all colours in light and dark, headings and landmarks fixed.
- Performance: a 500-node map stays responsive; tests with time limits on the layout, the outline and the operation engine.
- Monitoring: application metrics, a workbook with six dashboards and three alerts ([docs/monitoring.md](docs/monitoring.md)).
