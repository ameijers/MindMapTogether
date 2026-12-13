# Infrastructure

Bicep templates for the Azure environment, deployed with `azd`. See README sections 12 and 19.

| File | What it creates |
|---|---|
| `main.bicep` | The resource group `rg-mindmaptogether-<environment>`, used for nothing else |
| `modules/cosmos.bicep` | Cosmos DB (serverless) with the databases `mindmap` and `mindmap-tests`, and data access for you |
| `modules/cosmos-database.bicep` | The containers of one database |
| `modules/signalr.bicep` | Azure SignalR Service (free tier), and access for you |

Both services accept only Entra ID sign-in; keys are switched off. Build step 4 adds the rest.

## Create or update the environment

```bash
az account show              # is this the right subscription?
azd env new dev              # once; asks for the subscription and an EU region
azd provision --preview      # shows what would change
azd provision
azd env get-values           # the endpoints
```

A subscription that has never used SignalR needs `az provider register -n Microsoft.SignalRService` first.

Subscription and tenant IDs stay in `.azure/`, which git ignores. To remove everything, delete the resource group.
