# Set up and deploy the Azure environment

One command creates everything in its own resource group, `rg-mindmaptogether-dev`. A second one puts the app on it. What is created: [infra/README.md](../infra/README.md).

You need the Azure CLI, `azd`, the .NET 10 SDK and Node.js. You don't need Docker. In Azure, you need **Owner**, or Contributor with User Access Administrator, on the subscription, because the templates assign roles.

Run the commands in the root of the repository. They work in PowerShell and Bash.

## What it costs

| | Per month |
|---|---|
| Container app, always one instance | about €4 to €13 |
| Container Registry (Basic) | about €5 |
| Azure AI Search (serverless), only for documents | by use: €0.23 per compute unit per hour, until 10 minutes after the last question, and €0.24 per GB |
| Reading documents | about €4.60 per 1,000 pages of PDF; other types cost almost nothing |
| Cosmos DB, Storage, Key Vault, logs, models | by use; no use is (almost) no cost |
| SignalR (free tier) | €0 |

These are list prices for Sweden Central in December 2026. Logs stop for the day at 1 GB.

## 1. Prepare the subscription (once)

```bash
az login
az account show       # is this the right subscription?
az provider register -n Microsoft.App --wait
az provider register -n Microsoft.ContainerRegistry --wait
```

A new subscription may also need `Microsoft.SignalRService`, `Microsoft.CognitiveServices`, `Microsoft.Search`, `Microsoft.OperationalInsights` and `Microsoft.Insights`.

## 2. Create the azd environment (once)

Skip the second command if `azd env list` already shows `dev`.

```bash
azd auth login
azd env new dev --location swedencentral
```

Then the three ids of [setup-entra.md](setup-entra.md). You already have them: `dotnet user-secrets list --project src/MindMapTogether.Api` shows them.

```bash
azd env set ENTRA_TENANT_ID <AzureAd:TenantId>
azd env set ENTRA_API_CLIENT_ID <AzureAd:ClientId>
azd env set ENTRA_WEB_CLIENT_ID <AzureAd:WebClientId>
```

azd keeps these in `.azure/`, which git ignores.

Maps can only have documents with a search service. It is off unless you switch it on:

```bash
azd env set DEPLOY_SEARCH true
```

## 3. Create the resources

```bash
azd provision --preview     # what would change; changes nothing
azd provision
```

The first time takes 10 to 15 minutes. Until the next step, the app's address shows a sample page of Microsoft.

## 4. Deploy the app

```bash
azd deploy
azd env get-value APP_URL
```

This builds the web app and the API and replaces the running version. Repeat it for every new version. `azd provision` is only needed again when something in `infra/` changes.

Until that next `azd provision`, Container Apps only checks whether the port of the app is open. After it, it also checks whether the app answers on `/alive`. There is no need to run it just for this.

## 5. Let people sign in at this address

In the [Entra admin center](https://entra.microsoft.com): **App registrations** → `MindMapTogether Web (dev)` → **Authentication** → under *Single-page application*, add two addresses:

- `<APP_URL>/redirect.html`
- `<APP_URL>`

Then open the address and sign in.

## 6. Show the agents in Foundry

```bash
npm run register-agents
```

The agents run in the app, so the [Foundry portal](https://ai.azure.com) doesn't know them by itself. After this you find them in the project under **Build** → **Agents**, with their traces. Do it again when an agent is added or its role changes.

## Changing something later

| What | How |
|---|---|
| Another model | Change the default of `fastModelDeployment` or `reasoningModelDeployment` in `infra/main.bicep`. The name of the deployment stays the same, so the app doesn't change |
| Never use the internet, on any map | Set `AllowWebSearch` to `false` under `AgentRuntime` in `src/MindMapTogether.Api/appsettings.json`, and deploy. The switch on a map then says that it isn't available here |
| Switch on documents later | `azd env set DEPLOY_SEARCH true`, then `azd provision`. Switching it off again doesn't remove the service; delete it in the portal |
| Larger or more documents | The limits are in `Documents` in the configuration: `MaxFileMegabytes`, `MaxPages` and `MaxDocumentsPerMap` |
| Use the Azure services from your own computer | `azd env get-values` shows the addresses. Your account has the roles |

## Optional: deploy from GitHub Actions

After this, every push to `main` that passes all tests is deployed. Only the app: you keep doing `azd provision` yourself, because that needs the right to assign roles.

GitHub signs in without a password or key. Azure trusts tokens that GitHub gives to jobs in the environment `dev` of this repository.

1. **GitHub** → repository **Settings** → **Environments** → **New environment** → `dev`. Under *Deployment branches and tags*, choose **Selected branches and tags** and add `main`. Do this first: it stops other branches from deploying.
2. Find out how GitHub names this repository in its tokens:

   ```bash
   gh api "repos/{owner}/{repo}/actions/oidc/customization/sub" --jq .sub_claim_prefix
   ```

   The result looks like `repo:<owner>@<number>/<repository>@<number>`. Repositories from before July 2026 can have the older form without numbers; then use `repo:<owner>/<repository>`.
3. Put `:environment:dev` behind it and create the identity:

   ```bash
   azd env set GITHUB_SUBJECT "<result of step 2>:environment:dev"
   azd provision
   azd env get-values
   ```
4. In the GitHub environment `dev`, add four **environment secrets**. They are ids, not keys, but a secret is hidden in the public logs and a variable isn't.

   | Secret | Value from `azd env get-values` |
   |---|---|
   | `AZURE_CLIENT_ID` | `DEPLOY_CLIENT_ID` |
   | `AZURE_TENANT_ID` | The tenant of the subscription: `az account show --query tenantId -o tsv` |
   | `AZURE_SUBSCRIPTION_ID` | `AZURE_SUBSCRIPTION_ID` |
   | `AZURE_CONTAINER_REGISTRY_ENDPOINT` | `AZURE_CONTAINER_REGISTRY_ENDPOINT` |
5. **Settings** → **Secrets and variables** → **Actions** → **Variables** → **New repository variable**: `DEPLOY_ENABLED` with the value `true`.

To stop deploying, remove that variable.

## If it doesn't work

| What you see | Likely cause |
|---|---|
| `MissingSubscriptionRegistration` | Step 1 was skipped, or registering hasn't finished |
| `AuthorizationFailed` | Your account may not assign roles |
| `InsufficientQuota` | Too little model capacity is free in this region. Lower `capacity` in `infra/main.bicep` |
| `FlagMustBeSetForRestore` | A Foundry resource with this name was deleted recently. Restore or purge it in the portal |
| The app doesn't start after `azd deploy` | The portal shows why: container app → **Log stream**. Often one of the three ids in step 2 |
| Microsoft says the redirect URI doesn't match | Step 5 was skipped. The address must match exactly |
| The app works, but there are no agents to mention | `Foundry__Endpoint` is empty in the container app |
| "Documents are not set up in this environment" | `Search__Endpoint` is empty in the container app. Switch on AI Search, see above |
| A document stays on "Reading…" or fails | Application Insights has the reason. Right after `azd provision` it is often a role that doesn't work yet; use **Try again** after some minutes |
| A message says that an agent could not answer | The logs in Application Insights have the reason. Often a missing role, or too many model calls in one minute |
| 403 from a service right after `azd provision` | New roles can take some minutes to work |

## Remove everything

Delete the resource group `rg-mindmaptogether-dev` in the portal. This also deletes all maps. Azure keeps the names of the Key Vault (7 days) and the Foundry resource (48 hours) reserved.
