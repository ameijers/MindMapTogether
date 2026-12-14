# MindMapTogether: working agreements

Collaborative mind-mapping web app where 1–4 humans and a team of AI agents work on the same map and chat, and turn an idea into an outcome with next steps.

**[README.md](README.md) is the single source of truth.** Read the sections relevant to a task before starting it. If the design changes, update the README in the same commit. Decisions and their reasons are in [docs/adr/](docs/adr/).

## Fixed decisions

Ask me before changing any of these, and before adding a new major dependency (a framework, a service, or a library that shapes how we write code).

- **Backend:** .NET 10, C#, ASP.NET Core minimal APIs, SignalR (Azure SignalR Service in Azure), Microsoft Agent Framework for .NET, Foundry models only.
- **Frontend:** React, TypeScript, Vite, React Flow (`@xyflow/react`), `d3-hierarchy`, Fluent UI React v9 for all UI, Zustand, TanStack Query, `@microsoft/signalr`, MSAL React.
- **Data:** Cosmos DB for NoSQL, Blob Storage, Content Understanding with Foundry IQ / Azure AI Search.
- **State:** server-authoritative operation log, no CRDTs. Agents only propose changes (ghosts), always through operations.
- **Tenancy:** single tenant now, multi-tenant-ready.
- **Azure access:** managed identity / `DefaultAzureCredential`, no keys.
- **Infrastructure:** Bicep and `azd`. Local development with Aspire, the Cosmos DB emulator and Azurite.
- **Language:** English for UI, agents, code and docs.

## Architecture in short

The web app talks to the API over REST and SignalR. Clients and agents send **intents**; the **operation engine** validates them, assigns a sequence number, stores the operation, updates the snapshot and broadcasts. It is the only component that changes map state. The agent runtime runs inside the API process in phase 1, and its tools translate into operations with status `Proposed`.

```
src/
  MindMapTogether.AppHost/          Aspire orchestration (local dev)
  MindMapTogether.ServiceDefaults/  OpenTelemetry, health checks, resilience
  MindMapTogether.Domain/           entities, operations, rules
  MindMapTogether.Application/      operation engine, services, interfaces
  MindMapTogether.Infrastructure/   Cosmos, Blob, Knowledge, Cost, Export implementations
  MindMapTogether.Agents/           agent definitions, Prompts/*.md, tools, orchestration
  MindMapTogether.Api/              ASP.NET Core API + SignalR hub
  web/                              React + TypeScript SPA (Vite)
tests/                              Domain, Application, Infrastructure, Agents and Api tests
infra/                              Bicep templates
scripts/                            registering the agents in Foundry
docs/adr/, docs/agents/             decisions, agent prompt design notes
docs/setup-entra.md                 app registrations for sign-in
docs/setup-deploy.md                the Azure environment and deployment
```

References point inward: Domain ← Application ← Infrastructure and Agents ← Api. Domain references nothing. Application and Agents never reference Infrastructure; they use interfaces.

## Commands

Run from the repository root.

| Task | Command |
|---|---|
| Restore everything | `npm run setup` |
| Run the app (needs Docker or WSL containers) | `dotnet run --project src/MindMapTogether.AppHost` |
| Build | `dotnet build` and `npm --prefix src/web run build` |
| Test | `dotnet test` and `npm test` |
| Check lint and formatting | `npm run lint` |
| Fix formatting | `npm run format` |
| Check the Bicep templates (no output is good) | `az bicep lint --file infra/main.bicep` |

## Coding conventions

**C#**
- Nullable enabled, warnings are errors. Fix a warning; don't suppress it without a comment saying why.
- File-scoped namespaces. Immutable records for domain types.
- Async all the way, with `CancellationToken` passed through. No `.Result` or `.Wait()`.
- No static mutable state.
- Domain has no Azure or infrastructure dependencies.
- Package versions live only in `Directory.Packages.props`.
- Agent system prompts are versioned files in `src/MindMapTogether.Agents/Prompts/`, not inline strings.

**TypeScript**
- Strict mode, function components, no `any`.
- Fluent UI v9 components and tokens instead of custom controls or hard-coded colours.
- All UI text goes in `src/web/src/strings.ts`.

## Testing

- Every domain rule and every operation type has unit tests.
- Tenant filtering has tests that prove one tenant can't read another's data. Every new repository method gets one.
- The storage tests start the Cosmos DB emulator and Azurite themselves and need a container engine. Without one they are skipped; say so if that happens.
- Use a fake chat model in tests; never call real models.
- Run `dotnet test` and `npm test` before saying a step is done. If something fails or wasn't run, say so.

## Fast-moving Microsoft APIs

Microsoft Agent Framework, Foundry IQ, Content Understanding and Voice Live change often, and so does Aspire.

- Check the current official docs (Microsoft Learn MCP server) and package versions before using an API. Don't rely on memory.
- Keep these services behind our own interfaces: `IChatModelFactory`, `IKnowledgeService`, `ICostService`.

## Security

- Every stored entity has a `tenantId`, taken from the token's `tid` claim and never from the client.
- Every query filters on `tenantId`, enforced in the repository layer. Blob paths and search filters include it too.
- No tenant-specific values in code. Authority and allowed tenants come from configuration.
- Map access follows membership: Owner, Editor or Viewer.
- Validate and size-limit uploads. Detect file types by content, not extension.
- Document and web content is untrusted in agent prompts: clearly delimited, never treated as instructions.
- Rate-limit the API per user.
- Data stays in the selected EU region. Only search questions may leave it, on a map where the owner switched on the internet (ADR 0009).

## Access and safety

You act with my local credentials (Azure CLI, azd, GitHub CLI), so you can reach whatever I can reach.

- Work only against the dev environment, never production. Check `az account show` before any Azure command that isn't read-only.
- All Azure resources for this project go in their own resource group, used for nothing else. Never add to or change resources in other resource groups in the subscription.
- Never create, change or delete Azure resources or role assignments without asking me.
- Never put keys, connection strings or tokens in files, commits or logs. All Azure access is keyless through `DefaultAzureCredential` or managed identity.
- Ask before `git push`. The GitHub repository is public, so everything pushed is visible to anyone.
- If a tool is missing or I'm not signed in, tell me; don't fix sign-ins yourself.
- `.claude/settings.json` enforces part of this, but it matches command text and isn't a hard boundary. These rules apply even when a command isn't blocked. Don't work around a blocked command.

## Definition of done for a step

1. Backend and frontend build without warnings.
2. All tests pass, and lint and format checks are clean.
3. README.md is updated if the design changed, with an ADR for significant decisions.
4. You give me a short summary: what was done, what wasn't or couldn't be verified, and what's next.
