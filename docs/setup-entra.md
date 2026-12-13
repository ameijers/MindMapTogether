# Set up sign-in with Entra ID

MindMapTogether needs two app registrations in your Entra ID tenant: one for the API and one for the web app. You create them once per environment. There are no client secrets or certificates.

You need the **Application Developer** role, or somebody who has it.

Everything is in the [Entra admin center](https://entra.microsoft.com) under **App registrations**.

## 1. Register the API

1. **New registration**
   - Name: `MindMapTogether API (dev)`
   - Supported account types: **this organizational directory only** (single tenant)
   - Redirect URI: leave empty
2. On the overview page, copy the **Application (client) ID** and the **Directory (tenant) ID**.
3. **Expose an API** → next to *Application ID URI*, choose **Add** and accept the suggestion `api://<API client ID>`.
4. **Add a scope**

   | Field | Value |
   |---|---|
   | Scope name | `access_as_user` |
   | Who can consent | Admins and users |
   | Admin consent display name | Access MindMapTogether |
   | Admin consent description | Lets the app use MindMapTogether as the signed-in user |
   | User consent display name and description | The same texts |
   | State | Enabled |

5. **Manifest** → in the `api` section, set `requestedAccessTokenVersion` to `2` and save. Without this the API refuses every token, because the older format has another issuer and audience.

## 2. Register the web app

1. **New registration**
   - Name: `MindMapTogether Web (dev)`
   - Supported account types: **this organizational directory only**
   - Redirect URI: choose **Single-page application (SPA)** and enter `http://localhost:5173/redirect.html`
2. **Authentication** → under *Single-page application*, also add `http://localhost:5173`. Signing in ends on the first address, signing out on the second.
3. On the same page, leave both boxes under *Implicit grant and hybrid flows* empty. The app uses the authorization code flow with PKCE.
4. **API permissions** → **Add a permission** → **My APIs** → `MindMapTogether API (dev)` → **Delegated permissions** → tick `access_as_user`.
5. Copy the **Application (client) ID** of this app too.

Choose the platform *Single-page application* and not *Web*: with *Web*, the browser isn't allowed to fetch a token.

## 3. Let the web app use the API without a consent prompt

Back in the registration of the API: **Expose an API** → **Add a client application** → enter the client ID of the web app, tick `access_as_user`, and save.

## 4. Configure the API

These IDs aren't secrets, but this repository is public. They go in .NET user secrets, which are stored in your user profile, outside the repository.

```bash
dotnet user-secrets set AzureAd:TenantId <tenant ID> --project src/MindMapTogether.Api
dotnet user-secrets set AzureAd:ClientId <API client ID> --project src/MindMapTogether.Api
dotnet user-secrets set AzureAd:WebClientId <web app client ID> --project src/MindMapTogether.Api
```

Without them the API doesn't start, and its log points to this page. In Azure, the same settings are environment variables: `AzureAd__TenantId`, `AzureAd__ClientId` and `AzureAd__WebClientId`. The web app gets its settings from the API.

## 5. Try it

Start the app with `dotnet run --project src/MindMapTogether.AppHost`, open http://localhost:5173 and sign in.

### Optional: call the API with a token

You can also test the API without the web app, through the Azure CLI.

1. In the registration of the API: **Expose an API** → **Add a client application** → `04b07795-8ddb-461a-bbee-02f9e1bf7b46` (the Azure CLI), with `access_as_user` ticked.
2. Start the app: `dotnet run --project src/MindMapTogether.AppHost`
3. In your own PowerShell window:

   ```powershell
   $token = az account get-access-token --tenant <tenant ID> --scope api://<API client ID>/access_as_user --query accessToken -o tsv
   $headers = @{ Authorization = "Bearer $token" }

   # Create a map
   $body = '{ "title": "My first map", "goal": "See whether it works", "outcomeType": "Plan" }'
   Invoke-RestMethod http://localhost:5173/api/maps -Method Post -Headers $headers -ContentType application/json -Body $body

   # List your maps
   Invoke-RestMethod http://localhost:5173/api/maps -Headers $headers
   ```

A token gives access as you for about an hour. Don't paste it in a chat, an issue or a file. When you are done you can remove the Azure CLI from the list of client applications.

## If it doesn't work

| What you see | Likely cause |
|---|---|
| The API stops with "Sign-in is not configured" | Step 4 was skipped, or the settings belong to another project |
| 401 with a token | `requestedAccessTokenVersion` isn't `2` (after changing it, get a new token), or `AzureAd:ClientId` is the ID of the web app instead of the API |
| 403 with a token | The token has no `access_as_user` scope, or comes from another tenant |
| `AADSTS65001` (no consent) | The client isn't in the list of step 3 |
| `AADSTS50011` (redirect URI) | `http://localhost:5173/redirect.html` isn't registered, the web app runs on another address, or the platform isn't *Single-page application* |

## Good to know

- **The port is fixed.** The AppHost always starts the web app on 5173. Entra ID ignores the port of `localhost` addresses, so don't add redirect URIs that differ only in their port.
- **Who can sign in:** everybody in your tenant. To limit that, open the app under **Enterprise applications** → **Properties**, turn on **Assignment required**, and add people under **Users and groups**. What somebody can see is decided per map.
- **What the API checks:** signature, issuer, audience, expiry, that the token is from your tenant (`tid`), that it belongs to a person (`oid`), and the scope.
- **Other environments** get their own two registrations, with the address of that web app, and its `/redirect.html`, as redirect URIs.
