// The Azure environment of MindMapTogether. Everything is in one resource group that is used for
// nothing else. Build step 4 adds the rest of README section 12.
targetScope = 'subscription'

@minLength(1)
@maxLength(20)
@description('Name of the azd environment, for example dev.')
param environmentName string

@minLength(1)
@description('An EU region.')
param location string

@description('Object id of the person who develops against this environment. azd fills it in.')
param principalId string

@description('Where the web app runs. Browsers on other sites cannot connect to SignalR.')
param webOrigins string[] = ['http://localhost:5173']

var tags = { 'azd-env-name': environmentName }
var uniqueSuffix = uniqueString(subscription().id, environmentName, location)

resource resourceGroup 'Microsoft.Resources/resourceGroups@2025-04-01' = {
  name: 'rg-mindmaptogether-${environmentName}'
  location: location
  tags: tags
}

module cosmos 'modules/cosmos.bicep' = {
  name: 'cosmos'
  scope: resourceGroup
  params: {
    name: 'cosmos-mindmap-${uniqueSuffix}'
    location: location
    tags: tags
    principalId: principalId
  }
}

module signalR 'modules/signalr.bicep' = {
  name: 'signalr'
  scope: resourceGroup
  params: {
    name: 'signalr-mindmap-${uniqueSuffix}'
    location: location
    tags: tags
    principalId: principalId
    allowedOrigins: webOrigins
  }
}

output AZURE_RESOURCE_GROUP string = resourceGroup.name
output COSMOS_ENDPOINT string = cosmos.outputs.endpoint
output SIGNALR_ENDPOINT string = signalR.outputs.endpoint
