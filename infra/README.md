# Infrastructure

Bicep templates for the Azure environment, deployed with `azd`. Follow [docs/setup-deploy.md](../docs/setup-deploy.md) to create or update it. Design: README section 12 and [ADR 0005](../docs/adr/0005-azure-hosting.md).

| File | What it creates |
|---|---|
| `main.bicep` | The resource group `rg-mindmaptogether-<environment>`, used for nothing else, and everything below |
| `main.parameters.json` | Takes the parameters from the azd environment |
| `modules/identity.bicep` | The managed identity that the API runs as |
| `modules/monitoring.bicep` | Log Analytics with a daily limit, and Application Insights |
| `modules/cosmos.bicep`, `cosmos-database.bicep` | Cosmos DB (serverless) with the databases `mindmap` and `mindmap-tests` |
| `modules/storage.bicep` | Storage account with the container `documents` |
| `modules/keyvault.bicep` | Key Vault, empty |
| `modules/foundry.bicep` | Foundry resource and project, model deployments, connection to Application Insights. Content Understanding is part of the resource |
| `modules/search.bicep` | Azure AI Search, only with `DEPLOY_SEARCH=true` |
| `modules/signalr.bicep` | Azure SignalR Service (free tier) |
| `modules/registry.bicep` | Container Registry with the images of the app |
| `modules/container-environment.bicep`, `container-app.bicep` | The API, which also serves the web app |
| `modules/current-image.bicep` | Looks up which version of the app runs, so that `azd provision` keeps it |
| `modules/deploy-identity.bicep` | The identity of GitHub Actions, only with `GITHUB_SUBJECT` |
| `modules/roles.bicep` | Ids of the Azure roles |

## Access

Each module assigns the roles on its own resource. Nobody gets a role on the whole resource group, except GitHub Actions, which may read it.

| Resource | API | Developer | Others |
|---|---|---|---|
| Cosmos DB | Built-in Data Contributor | same | |
| SignalR | SignalR App Server | same | |
| Storage | Storage Blob Data Contributor | same | AI Search: Storage Blob Data Reader |
| Key Vault | Key Vault Secrets User | Key Vault Secrets Officer | |
| Foundry | Foundry User (includes Content Understanding) | same | Foundry project: Foundry User. AI Search: Cognitive Services OpenAI User |
| AI Search | Search Service Contributor, Search Index Data Contributor | same | |
| Application Insights | Monitoring Metrics Publisher | same, and Log Analytics Reader on the workspace | Foundry project: Monitoring Metrics Publisher |
| Container Registry | AcrPull | AcrPush | GitHub Actions: AcrPush |
| Container app | | | GitHub Actions: Container Apps Contributor |

All services accept only Entra ID sign-in; keys are switched off. They can be reached from the internet, which is fine for development. Private networking is a decision for production.

## Changing a template

`az bicep lint --file infra/main.bicep` must give no output; CI checks this. Use the newest stable API version that Bicep has type information for (no warning BCP081).

The names of role assignments are calculated from their ids. Don't change those calculations: Azure refuses a second assignment of the same role to the same identity.
