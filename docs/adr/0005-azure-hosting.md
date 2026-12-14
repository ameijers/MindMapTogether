# ADR 0005: How the app runs in Azure

- **Status:** accepted
- **Source:** README sections 12, 15 and 19

## Context

The app needs a real Azure environment before the agents are built: the API with SignalR, a place for the web app, models, storage and monitoring. It is for development by one person, so it should cost little when nobody uses it. The repository is public.

## Decision

**1. The API serves the web app.** `dotnet publish` builds the web app and puts it in the same container image.

**2. The container app always runs exactly one instance.**

**3. The models run in the EU data zone** (`DataZoneStandard`): `gpt-6-luna` as the fast model, `gpt-6.1-sol` as the reasoning model and `text-embedding-3-large` for searching documents. The environment is in Sweden Central.

**4. The .NET SDK makes the container image**, started by `azd`. There is no Dockerfile.

**5. GitHub Actions may deploy the app, but not change the infrastructure.**

**6. AI Search has a switch that is off** until documents are built (step 7). It uses the tier that is paid per use ([ADR 0008](0008-documents-and-search.md)).

## Reasons

- *One address for both* means no CORS for the API, one deployment, and a web app and API that always have the same version. Static Web Apps needs its paid plan to connect to a container app, forwards only `/api`, and doesn't support WebSockets.
- *Not zero instances:* with Azure SignalR Service, browsers connect to that service and not to the app. Container Apps sees no traffic and would stop the app while people are working.
- *Not more than one:* who is in a room is kept in memory (`PresenceTracker`).
- *EU data zone:* a model call can be handled in any EU region, and not outside. `GlobalStandard` can be handled anywhere in the world. Models for one region only are older.
- *No Dockerfile:* works on a computer without Docker, and gives an image without a shell that runs as a normal user.
- *Limited rights for GitHub:* `azd provision` assigns roles, and whoever can assign roles can give themselves everything. A public repository shouldn't hold that right.

## Alternatives considered

- **Static Web Apps:** faster delivery over the world, and the web app can be deployed separately. Worth another look with many users in different regions.
- **App Service:** simpler, but a tier with enough memory costs more and can't scale as finely.
- **Remote build in Container Registry with a Dockerfile:** also works without Docker, but that feature isn't available in every subscription.

## Consequences

- A deployment briefly disconnects everybody. The web app reconnects and resends pending changes ([ADR 0004](0004-web-app-state.md)).
- Running more instances needs presence in a shared store first.
- With these models, function tools must use the Responses API, which matters for the agents (step 5). Foundry IQ supports these models only in its preview API; step 7 can use another model for that.
- Publishing the API needs Node.js. Ordinary builds and tests don't.
- The services can be reached from the internet, with sign-in. Production needs a decision about private networking.
