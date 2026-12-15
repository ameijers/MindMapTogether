// The Azure environment of MindMapTogether. Everything is in one resource group that is used for
// nothing else. See README section 12 and docs/setup-deploy.md.
targetScope = 'subscription'

import { modelDeployment } from 'modules/foundry.bicep'

@minLength(1)
@maxLength(20)
@description('Name of the azd environment, for example dev.')
param environmentName string

@minLength(1)
@description('An EU region.')
param location string

@description('Object id of the person who develops against this environment. azd fills it in.')
param principalId string

@minLength(36)
@description('Tenant in which people sign in to the app. See docs/setup-entra.md.')
param entraTenantId string

@minLength(36)
@description('Client id of the app registration of the API.')
param entraApiClientId string

@minLength(36)
@description('Client id of the app registration of the web app.')
param entraWebClientId string

@description('Other places where the web app runs. Browsers on other sites cannot connect to SignalR.')
param webOrigins string[] = ['http://localhost:5173']

@description('Model for short, frequent work.')
param fastModelDeployment modelDeployment = {
  name: 'fast-model'
  model: 'gpt-6-luna'
  version: '2026-09-22'
  capacity: 200
}

@description('Model for work that needs thinking.')
param reasoningModelDeployment modelDeployment = {
  name: 'reasoning-model'
  model: 'gpt-6.1-sol'
  version: '2026-09-29'
  capacity: 200
}

@description('Model that makes documents searchable by meaning.')
param embeddingModelDeployment modelDeployment = {
  name: 'embedding-model'
  model: 'text-embedding-3-large'
  version: '1'
  capacity: 200
}

@allowed(['DataZoneStandard', 'GlobalStandard', 'Standard'])
@description('DataZoneStandard keeps the processing of model calls in the EU. GlobalStandard does not.')
param modelDeploymentType string = 'DataZoneStandard'

@description('Creates Azure AI Search, which is paid per use. Maps can only have documents with it.')
param deploySearch bool = false

@description('Whether the API has been deployed before. azd fills it in.')
param apiExists bool = false

@description('The GitHub environment that may deploy the app; empty for none. See docs/setup-deploy.md.')
param githubSubject string = ''

@description('Where alerts are sent; from the azd environment value ALERT_EMAIL. Empty: only in the portal.')
param alertEmail string = ''

var tags = { 'azd-env-name': environmentName }
var uniqueSuffix = uniqueString(subscription().id, environmentName, location)
var apiName = 'ca-mindmap-api-${environmentName}'

resource resourceGroup 'Microsoft.Resources/resourceGroups@2025-04-01' = {
  name: 'rg-mindmaptogether-${environmentName}'
  location: location
  tags: tags
}

module apiIdentity 'modules/identity.bicep' = {
  name: 'api-identity'
  scope: resourceGroup
  params: {
    name: 'id-mindmap-api-${environmentName}'
    location: location
    tags: tags
  }
}

module monitoring 'modules/monitoring.bicep' = {
  name: 'monitoring'
  scope: resourceGroup
  params: {
    workspaceName: 'log-mindmap-${uniqueSuffix}'
    applicationInsightsName: 'appi-mindmap-${uniqueSuffix}'
    location: location
    tags: tags
    apiPrincipalId: apiIdentity.outputs.principalId
    developerPrincipalId: principalId
    alertEmail: alertEmail
  }
}

module cosmos 'modules/cosmos.bicep' = {
  name: 'cosmos'
  scope: resourceGroup
  params: {
    name: 'cosmos-mindmap-${uniqueSuffix}'
    location: location
    tags: tags
    apiPrincipalId: apiIdentity.outputs.principalId
    developerPrincipalId: principalId
  }
}

module storage 'modules/storage.bicep' = {
  name: 'storage'
  scope: resourceGroup
  params: {
    name: 'stmindmap${uniqueSuffix}'
    location: location
    tags: tags
    apiPrincipalId: apiIdentity.outputs.principalId
    developerPrincipalId: principalId
  }
}

module keyVault 'modules/keyvault.bicep' = {
  name: 'keyvault'
  scope: resourceGroup
  params: {
    name: 'kv-mindmap-${uniqueSuffix}'
    location: location
    tags: tags
    apiPrincipalId: apiIdentity.outputs.principalId
    developerPrincipalId: principalId
  }
}

module foundry 'modules/foundry.bicep' = {
  name: 'foundry'
  scope: resourceGroup
  params: {
    name: 'aif-mindmap-${uniqueSuffix}'
    projectName: 'mindmaptogether'
    location: location
    tags: tags
    apiPrincipalId: apiIdentity.outputs.principalId
    developerPrincipalId: principalId
    applicationInsightsName: monitoring.outputs.applicationInsightsName
    deployments: [fastModelDeployment, reasoningModelDeployment, embeddingModelDeployment]
    deploymentType: modelDeploymentType
  }
}

module search 'modules/search.bicep' = if (deploySearch) {
  name: 'search'
  scope: resourceGroup
  params: {
    name: 'srch-mindmap-${uniqueSuffix}'
    location: location
    tags: tags
    apiPrincipalId: apiIdentity.outputs.principalId
    developerPrincipalId: principalId
  }
}

module registry 'modules/registry.bicep' = {
  name: 'registry'
  scope: resourceGroup
  params: {
    name: 'crmindmap${uniqueSuffix}'
    location: location
    tags: tags
    apiPrincipalId: apiIdentity.outputs.principalId
    developerPrincipalId: principalId
  }
}

module containerEnvironment 'modules/container-environment.bicep' = {
  name: 'container-environment'
  scope: resourceGroup
  params: {
    name: 'cae-mindmap-${uniqueSuffix}'
    location: location
    tags: tags
    workspaceId: monitoring.outputs.workspaceId
  }
}

module signalR 'modules/signalr.bicep' = {
  name: 'signalr'
  scope: resourceGroup
  params: {
    name: 'signalr-mindmap-${uniqueSuffix}'
    location: location
    tags: tags
    apiPrincipalId: apiIdentity.outputs.principalId
    developerPrincipalId: principalId
    allowedOrigins: concat(webOrigins, ['https://${apiName}.${containerEnvironment.outputs.defaultDomain}'])
  }
}

module api 'modules/container-app.bicep' = {
  name: 'api'
  scope: resourceGroup
  params: {
    name: apiName
    location: location
    tags: union(tags, { 'azd-service-name': 'api' })
    environmentId: containerEnvironment.outputs.id
    identityId: apiIdentity.outputs.id
    registryServer: registry.outputs.loginServer
    exists: apiExists
    // Addresses and ids, no keys.
    settings: [
      // Which identity DefaultAzureCredential uses, and that it tries nothing else.
      { name: 'AZURE_CLIENT_ID', value: apiIdentity.outputs.clientId }
      { name: 'AZURE_TOKEN_CREDENTIALS', value: 'ManagedIdentityCredential' }
      // Container Apps handles HTTPS; this tells the API how the browser connected.
      { name: 'ASPNETCORE_FORWARDEDHEADERS_ENABLED', value: 'true' }
      { name: 'APPLICATIONINSIGHTS_CONNECTION_STRING', value: monitoring.outputs.connectionString }
      { name: 'AzureAd__TenantId', value: entraTenantId }
      { name: 'AzureAd__ClientId', value: entraApiClientId }
      { name: 'AzureAd__WebClientId', value: entraWebClientId }
      { name: 'ConnectionStrings__cosmos', value: cosmos.outputs.endpoint }
      { name: 'ConnectionStrings__blobs', value: storage.outputs.blobEndpoint }
      { name: 'Azure__SignalR__Endpoint', value: signalR.outputs.endpoint }
      { name: 'Foundry__Endpoint', value: foundry.outputs.endpoint }
      { name: 'Foundry__ProjectEndpoint', value: foundry.outputs.projectEndpoint }
      { name: 'Foundry__FastModelDeployment', value: fastModelDeployment.name }
      { name: 'Foundry__ReasoningModelDeployment', value: reasoningModelDeployment.name }
      { name: 'Foundry__EmbeddingModelDeployment', value: embeddingModelDeployment.name }
      { name: 'Search__Endpoint', value: search.?outputs.endpoint ?? '' }
    ]
  }
}

module deployIdentity 'modules/deploy-identity.bicep' = if (!empty(githubSubject)) {
  name: 'deploy-identity'
  scope: resourceGroup
  params: {
    name: 'id-mindmap-deploy-${environmentName}'
    location: location
    tags: tags
    githubSubject: githubSubject
    registryName: registry.outputs.name
    containerEnvironmentName: containerEnvironment.outputs.name
    containerAppName: api.outputs.name
    apiIdentityName: apiIdentity.outputs.name
  }
}

// `azd env get-values` shows these. None of them is secret.
output AZURE_RESOURCE_GROUP string = resourceGroup.name
output AZURE_CONTAINER_REGISTRY_ENDPOINT string = registry.outputs.loginServer
output APP_URL string = api.outputs.uri
output COSMOS_ENDPOINT string = cosmos.outputs.endpoint
output SIGNALR_ENDPOINT string = signalR.outputs.endpoint
output BLOB_ENDPOINT string = storage.outputs.blobEndpoint
output KEY_VAULT_ENDPOINT string = keyVault.outputs.endpoint
output FOUNDRY_ENDPOINT string = foundry.outputs.endpoint
output FOUNDRY_PROJECT_ENDPOINT string = foundry.outputs.projectEndpoint
output FAST_MODEL_DEPLOYMENT string = fastModelDeployment.name
output REASONING_MODEL_DEPLOYMENT string = reasoningModelDeployment.name
output EMBEDDING_MODEL_DEPLOYMENT string = embeddingModelDeployment.name
output SEARCH_ENDPOINT string = search.?outputs.endpoint ?? ''
output APPLICATIONINSIGHTS_CONNECTION_STRING string = monitoring.outputs.connectionString
output DEPLOY_CLIENT_ID string = deployIdentity.?outputs.clientId ?? ''
