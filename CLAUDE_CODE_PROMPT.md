# Claude Code prompts for MindMapTogether

How to use this file:

1. Put `README.md` and this file in the root of an empty repository and open it in VS Code.
2. Start Claude Code and paste the **kickoff prompt** (step 0) below.
3. Run the build steps **one at a time**, in order. Paste the next step only when the previous one builds, its tests pass and you've looked at the result. Commit after every step.
4. For each step, let Claude Code plan first (plan mode, Shift+Tab) and approve the plan before it writes code.
5. When the design changes during the build, ask Claude Code to update `README.md` in the same commit.

---

## Before you start (one-time setup, done by you)

Claude Code runs in your VS Code terminal and uses **your** sign-ins. It can only reach what you can reach. Do this once before Step 0:

1. **Install:** .NET 10 SDK, Node.js LTS, Docker Desktop, Azure CLI, Azure Developer CLI (`azd`), GitHub CLI (`gh`), Claude Code + the VS Code extension.
2. **Sign in** (in the VS Code terminal):
   ```bash
   az login                      # pick your DEV subscription
   az account set --subscription "<dev-subscription-id>"
   azd auth login
   gh auth login
   ```
3. **Give Claude Code the Microsoft docs.** Step 0 creates a project `.mcp.json` with the Microsoft Learn MCP server. If you'd rather have it for all projects, run:
   ```bash
   claude mcp add --transport http --scope user microsoft-learn https://learn.microsoft.com/api/mcp
   ```
4. **Optional, Azure tools for Claude Code** (lets it inspect resources and logs in your dev environment). Inside Claude Code:
   ```text
   /plugin marketplace add microsoft/azure-skills
   /plugin install azure@azure-skills
   ```
5. **Check your rights:** Owner (or Contributor + User Access Administrator) on the dev subscription/resource group, Foundry model access/quota in your region, and permission to create Entra ID app registrations. See README §19 "Access model".
6. **Use a dev environment only.** Never point Claude Code at production.

---

## Step 0: Kickoff (paste this first)

```text
You are the lead engineer for MindMapTogether, a collaborative mind-mapping web app where 1–4 humans and a team of AI agents (Facilitator, Explorer, Researcher, Critic, Structurer, Builder) work on the same map and in the same group chat, and turn an idea into a concrete outcome with next steps.

README.md in the repository root is the full application description and the single source of truth. Read it completely before doing anything else.

Fixed decisions (do not change without asking me):
- Backend: .NET 10, C#, ASP.NET Core minimal APIs, SignalR (Azure SignalR Service in Azure), Microsoft Agent Framework for .NET, Foundry models only.
- Frontend: React + TypeScript + Vite, React Flow (@xyflow/react) for the canvas, d3-hierarchy for auto-layout, Fluent UI React v9 for all UI, Zustand + TanStack Query, @microsoft/signalr, MSAL React.
- Data: Cosmos DB for NoSQL, Blob Storage, Content Understanding + Foundry IQ / Azure AI Search for documents.
- Server-authoritative operation log (no CRDTs). Agents only propose changes (ghosts) through operations.
- Single tenant now, multi-tenant-ready: every entity has tenantId taken from the token's tid claim; every query filters on tenantId.
- Managed identity / DefaultAzureCredential for all Azure access. No keys or secrets in code or config files.
- Infrastructure as code with Bicep + Azure Developer CLI (azd). Local dev with .NET Aspire, Cosmos DB emulator and Azurite.
- Language: English.

Your task in this step (no application features yet):
1. Create CLAUDE.md with our working agreements, derived from README.md:
   - a short architecture summary and the repository structure from README §18
   - coding conventions (C#: nullable enabled, records for domain types, file-scoped namespaces, async all the way, no static mutable state, Domain project has no Azure dependencies; TypeScript: strict mode, function components, no `any`)
   - testing rules (every domain rule and operation type has unit tests; tenant filtering has tests; run `dotnet test` and `npm test` before saying a step is done)
   - the rule that Microsoft Agent Framework, Foundry IQ, Content Understanding and Voice Live are fast-moving: check current official docs / package versions before using an API, and isolate them behind interfaces (IChatModelFactory, IKnowledgeService, ICostService)
   - security rules from README §15
   - "definition of done" for a step: builds, tests green, README updated if the design changed, short summary of what was done and what's next
   - the instruction to ask me before adding new major dependencies or changing a fixed decision
2. Create the solution skeleton exactly as in README §18: all .NET projects (empty but compiling, with correct project references), the Aspire AppHost and ServiceDefaults, the test projects, and a Vite React + TypeScript app in src/web with Fluent UI v9 installed and a placeholder page.
3. Add Directory.Build.props (nullable, warnings as errors for our projects, implicit usings), central package management (Directory.Packages.props), .editorconfig, .gitignore, and a root package.json script or Makefile-style instructions for common tasks.
4. Wire the AppHost so `dotnet run --project src/MindMapTogether.AppHost` starts the API, the web app, the Cosmos DB emulator and Azurite.
5. Add a GitHub Actions workflow that builds and tests backend and frontend.
6. Create docs/adr/0001-server-authoritative-operation-log.md and docs/adr/0002-react-flow-and-fluent-ui.md summarising the decisions and reasons from the README.
7. Set up your own access and guardrails as described in README §19 "Access model":
   - .mcp.json in the repo root with the Microsoft Learn MCP server: {"mcpServers": {"microsoft-learn": {"type": "http", "url": "https://learn.microsoft.com/api/mcp"}}}. Use it to check current docs for Microsoft APIs before you use them.
   - .claude/settings.json with permission rules: allow build/test/lint/format commands (dotnet build/test/run/format, npm install/test/run, git status/diff/add/commit) and read-only Azure commands (az ... show/list, azd env get-values); "ask" for git push, azd deploy, azd provision, azd up and any az command that creates, updates or assigns roles; "deny" for azd down, az group delete, az ... delete, and reading .env files or ~/.azure. Check the current Claude Code permission rule syntax before writing it.
   - Add a section "Access and safety" to CLAUDE.md: you act with my local credentials; only work against the dev environment; never create, change or delete Azure resources or role assignments without asking me; never put keys, connection strings or tokens in files; all Azure access is keyless via DefaultAzureCredential / managed identity.
   - Verify that az, azd, gh, docker, dotnet and node are available and that I'm signed in (az account show, azd auth login --check-status, gh auth status). Report what's missing instead of trying to fix sign-ins yourself.

Start in plan mode: show me the plan, wait for my approval, then implement. At the end, run the build and tests and give me a short summary plus the exact commands to run the app locally.
```

---

## Step 1: Domain model and operation engine

```text
Implement README §13 (data model) and §14 (operations protocol) in MindMapTogether.Domain and MindMapTogether.Application. No UI and no Azure yet.

- Domain: all entities and enums from §13 as immutable records; the operation types from §14 with strongly typed payloads; a MapState aggregate (nodes, edges, outcome, version) with pure Apply(operation) logic.
- Validation rules: parent must exist, no cycles on MoveNode, merged nodes must exist and not be the root, the root node cannot be deleted, Accept/Reject only on Proposed items, agents can only create Proposed items unless the operation belongs to an autopilot run with an auto-accept policy (and then only AddNode of type Idea/Question/Risk/Evidence), Undo creates the inverse operation.
- Application: an OperationEngine that takes an intent (actor, mapId, clientOpId, baseVersion, type, payload), checks permissions via an IMapAuthorization interface, validates, assigns seq, persists through IMapRepository/IOperationRepository and returns the applied operation or a typed rejection.
- In-memory implementations of the repositories for tests.
- Thorough xUnit tests for every operation type, every validation rule, undo, and concurrent submissions (two intents on the same baseVersion).

Plan first, then implement. Run all tests at the end.
```

---

## Step 2: Persistence, API, SignalR and authentication

```text
Make the operation engine available over the network, with real persistence and sign-in.

- Infrastructure: Cosmos DB repositories for the containers and partition keys in README §13. Use a transactional batch within the mapId partition to append an operation and update the snapshot together. Every repository method requires tenantId and filters on it; add tests that prove cross-tenant reads are impossible (use the emulator via the AppHost or Testcontainers).
- API: Microsoft.Identity.Web with Entra ID (single tenant, tenant ID from config). Resolve tenantId and userId from the token claims in one place (ICurrentUser).
- REST endpoints from README §14 for maps (CRUD, snapshot, operations since version). Creating a map creates the root node from the title.
- SignalR hub /hubs/map with JoinMap, LeaveMap, SubmitOperation, SendChatMessage, Typing, UpdatePresence and the server-to-client events from §14 (run- and usage-related events can be stubs for now). Use groups per mapId. Use Azure SignalR Service when configured, in-process otherwise.
- Chat messages are stored and broadcast (humans only for now).
- Map roles Owner/Editor/Viewer enforced through IMapAuthorization.
- Rate limiting per user.
- Integration tests for the main endpoints and the hub (WebApplicationFactory with a test auth handler).
- Document the Entra ID app registration steps (SPA + API scope) in docs/setup-entra.md.

Plan first, then implement.
```

---

## Step 3: Web app: shell, canvas and chat

```text
Build the frontend described in README §3 against the API from step 2.

- MSAL React sign-in; API calls with the access token; SignalR connection with the token.
- App shell with Fluent UI v9 (light/dark theme following the system): map list page (create, open, delete) and the room page with the layout from README §3.1: top bar, collapsible left panel (Documents placeholder, Outline tree, Filters), canvas in the middle, right panel with tabs (Chat, Outcome placeholder, Suggestions, Activity placeholder).
- Canvas with React Flow: custom node components per node type and status (accepted = solid; proposed = ghost with dashed border, transparency, agent colour and Accept/Reject/Edit buttons), cross-link edges, minimap, zoom controls, auto-layout with d3-hierarchy (balanced left/right tree from the central topic), manual drag that stores a position, focus mode for one branch, and the keyboard shortcuts in README §3.2.
- Node detail panel: full text, sources, history, and an "Ask an agent about this" button (stub).
- State: a Zustand store holding the map state; local optimistic operations keyed by clientOpId, confirmed or rolled back by OperationApplied/OperationRejected; resync on sequence gaps.
- Chat panel: messages with author avatar and colour, markdown rendering, @mention autocomplete (humans + agents), typing indicator, message kinds (message, hand raise collapsed, summary, checkpoint, system) rendered differently; hovering a message highlights linked nodes.
- Suggestions tab: list of all Proposed items with accept/reject, filterable by agent and run.
- Keep all UI strings in one strings file (i18n-ready).
- Vitest tests for the store (optimistic apply, confirm, rollback, resync) and the layout function.

Make it look polished and calm: this is a thinking tool. Plan first (include a short description of the visual design), then implement.
```

---

## Step 4: Azure dev environment (Bicep + azd)

```text
Create the infrastructure so we have a real Azure dev environment before adding agents.

- Bicep in infra/ deployed with azd (azure.yaml): Container Apps environment + API container app, static hosting for the web app (Static Web Apps or served by the API: pick the simpler option and explain why), Cosmos DB (serverless for dev), Storage account, Azure SignalR Service, Key Vault, Log Analytics + Application Insights, Microsoft Foundry resource + project with two model deployments named by parameters (fastModelDeployment, reasoningModelDeployment), Azure AI Search, and Content Understanding access through the Foundry resource.
- User-assigned managed identity for the API with least-privilege role assignments on every resource. Grant the developer (principal ID parameter) the roles needed to run locally against the dev environment.
- Connect Application Insights to the Foundry project for tracing and cost tracking.
- Region as a parameter, default to an EU region where the chosen models are available.
- azd outputs feed the API configuration (endpoints only, no keys).
- Update the GitHub Actions workflow with an optional deploy job (azd with federated credentials, documented in docs/setup-deploy.md).
- Update README §19 if anything differs.

Check current Bicep resource types and API versions for Foundry, Content Understanding and AI Search in the official docs before writing them. Plan first, then implement. Do not run azd provision yourself: tell me the commands and I'll run them.
```

---

## Step 5: Agent runtime with Facilitator and Explorer

```text
Add the first two agents end to end, following README §5 and §6.

- MindMapTogether.Agents: an agent registry driven by configuration (name, display name, colour, prompt file, deployment, max output tokens, allowed tools), as in README §10.1. System prompts as markdown files in Prompts/.
- IChatModelFactory creating Microsoft Agent Framework chat clients for Foundry deployments with DefaultAzureCredential. Check the current Agent Framework .NET docs and packages first and tell me which versions you use.
- Tools from README §5.2 needed now: get_map_summary (token-budgeted compact text), get_subtree, search_nodes, propose_node, propose_link, post_message, raise_hand, ask_humans, set_phase. Tools translate into operations through the OperationEngine with the agent as actor, so everything is Proposed.
- Orchestration: the Facilitator acts as manager and selects the next speaker. Implement the chat rules in README §6.1 (mentions, max 2 full agent replies per human message, hand raises for the rest, cooldown, wait while humans type).
- Run agent work in the background (Channel-based queue) so the hub stays responsive; stream agent messages to clients with ChatMessageDelta.
- Map creation flow from README §3.4 (1): the Facilitator greets, asks up to 3 clarifying questions and proposes the first branches.
- Usage capture: every model call records a UsageRecord (tokens per type) tagged with tenantId, mapId, runId, agent, deployment. Cost calculation comes in step 8, but store the raw tokens now.
- OpenTelemetry spans with tenantId, mapId, runId, agentName, phase.
- A FakeChatModel for tests; tests for tool → operation translation, chat rules and orchestration decisions.
- Treat document and user content as untrusted in prompts (clear delimiters).

Plan first, then implement. After this step I want to try it: give me a short manual test script.
```

---

## Step 6: Researcher, Critic, Structurer, Builder and phases

```text
Complete the agent team (README §5) and the phase model (README §4).

- Add Critic, Structurer and Builder with their prompts and tools (propose_update, propose_move, propose_merge, set_priority, update_outcome). Add the Researcher now with search_documents wired to IKnowledgeService (a stub implementation that returns nothing until step 7).
- Phase stepper in the UI; the Facilitator suggests phase changes and humans confirm; the current phase changes which agents the Facilitator prefers.
- During Diverge, allow concurrent Explorer calls on different branches.
- The Builder keeps the Outcome (README §9) updated in light mode after significant changes (debounced) and fully during Shape. Implement the Outcome tab in the UI (editable by humans; human edits win).
- Facilitator summaries every ~10 messages and when a human joins.
- Proposals that refer to nodes deleted in the meantime are discarded with a system note.
- Tests for each agent's tool use with FakeChatModel, phase rules and outcome updates.

Plan first, then implement.
```

---

## Step 7: Documents and knowledge

```text
Implement README §8 end to end.

- Upload endpoint with type sniffing by content, size limit from config, stored in Blob Storage under tenantId/mapId/documentId.
- Ingestion pipeline as a background worker: Content Understanding extraction → indexing into the Foundry IQ knowledge base / Azure AI Search with tenantId, mapId, documentId and page/section metadata. Status updates pushed to clients (DocumentStatusChanged).
- Real IKnowledgeService.Search always filtered on tenantId and mapId, returning passages with citations.
- Researcher uses search_documents; evidence nodes store SourceRefs; the node detail panel shows sources and opens a document preview at the passage.
- Documents panel in the UI: upload (drag and drop), status, delete (removes blob and index entries; nodes keep a "source removed" marker).
- "Draft branches from this document" offer during Seed.
- Optional per-map web research setting (off by default); if Foundry web grounding is not straightforward, leave a clear TODO and tell me.

Check the current Content Understanding and Foundry IQ documentation first and tell me which APIs you will use. Plan first, then implement.
```

---

## Step 8: Cost meter, budgets and semi-autopilot

```text
Implement README §10 (cost management) and §7 (semi-autopilot runs).

- ICostService with a price table in configuration (per deployment: input, cached input, output price per 1M tokens, currency EUR) plus unit prices for document processing and search queries. Calculate EstimatedCost on every UsageRecord.
- Budgets per run, per map and per user per month (configurable defaults, map overrides by the Owner). Agent calls are refused with a clear chat/system message when a budget is reached.
- UI: cost meter in the top bar (map total, click for breakdown per agent/model/run), cost per agent message (subtle), Activity tab with a run list and cost, and a "my usage this month" view. UsageUpdated pushed live.
- Autopilot: "Let the team work" dialog (rounds 1–5, budget, optional focus branch, acceptance policy), cost estimate endpoint shown before starting, round loop (Facilitator plans → agents act → Facilitator evaluates), stop conditions from README §7, Stop button, humans can keep working during a run.
- Checkpoint message with counts and cost, plus Review (Suggestions tab filtered on the run), Accept all, Reject all (AcceptRun/RejectRun operations).
- Tests for cost calculation, budget enforcement, run stop conditions and acceptance policies.

Plan first, then implement.
```

---

## Step 9: Export

```text
Implement the phase 1 exports from README §9.

- IExportService in Infrastructure with Markdown (outcome + full outline), Word .docx via the Open XML SDK (title page, summary, key ideas, decisions, open questions and risks, next steps table, map image, outline appendix, sources), JSON (re-importable) and OPML.
- PNG/SVG export of the canvas on the client with html-to-image (whole map, not just the viewport).
- JSON import to create a new map from an export.
- Export menu in the top bar.
- Tests that generated files open correctly (validate the .docx with the Open XML SDK validator, round-trip JSON).

Plan first, then implement.
```

---

## Step 10: Hardening and phase 1 release

```text
Prepare phase 1 for real use.

- Review the whole codebase against CLAUDE.md and README §15 (security) and §16 (observability); fix gaps.
- Error handling and empty/loading states everywhere in the UI; reconnect handling for SignalR.
- Accessibility pass (keyboard navigation on canvas and chat, focus order, contrast, screen-reader labels).
- Performance check with a generated map of 500 nodes; optimise rendering and map summaries if needed.
- Prompt-injection test cases (malicious text in documents and node labels).
- Application Insights dashboard and alerts from README §16 as Bicep or a documented KQL set.
- Update README (status, anything that changed) and write a short CHANGELOG.md.

Give me a list of what you found and fixed, and anything you recommend before phase 2.
```

---

## Later phases (prompts to write when we get there)

- **Phase 2 (together):** sharing and roles UI, presence and live cursors, Teams tab (Teams JS + Microsoft 365 Agents Toolkit), Teams agent via Microsoft 365 Agents SDK, OneDrive/SharePoint picker, PDF and Planner export, AI Gateway with token quotas, domain specialist agents.
- **Phase 3 (voice):** Voice Live conversation with the Facilitator in the web app, "one voice, many minds".
- **Later:** Facilitator in Teams meetings via a Graph real-time media bot, multi-tenant onboarding and billing, templates, Dutch.
