import { roles } from 'roles.bicep'

// Azure AI Search, the base of Foundry IQ. Costs a fixed amount per hour, also when nobody uses it.
param name string
param location string
param tags object
param apiPrincipalId string
param developerPrincipalId string
param storageName string
param foundryName string

resource search 'Microsoft.Search/searchServices@2026-11-01' = {
  name: name
  location: location
  tags: tags
  // The cheapest tier with a managed identity.
  sku: { name: 'basic' }
  identity: { type: 'SystemAssigned' }
  properties: {
    replicaCount: 1
    partitionCount: 1
    semanticSearch: 'free'
    // Only Entra ID, no keys.
    disableLocalAuth: true
  }
}

var users = [
  { principalId: apiPrincipalId, principalType: 'ServicePrincipal', role: roles.searchServiceContributor }
  { principalId: apiPrincipalId, principalType: 'ServicePrincipal', role: roles.searchIndexDataContributor }
  { principalId: developerPrincipalId, principalType: 'User', role: roles.searchServiceContributor }
  { principalId: developerPrincipalId, principalType: 'User', role: roles.searchIndexDataContributor }
]

resource userAssignments 'Microsoft.Authorization/roleAssignments@2022-04-01' = [
  for user in users: {
    scope: search
    name: guid(search.id, user.principalId, user.role)
    properties: {
      principalId: user.principalId
      principalType: user.principalType
      roleDefinitionId: subscriptionResourceId('Microsoft.Authorization/roleDefinitions', user.role)
    }
  }
]

// What the search service itself does: read the documents and call the models.
resource storage 'Microsoft.Storage/storageAccounts@2026-09-01' existing = {
  name: storageName
}

resource documentReader 'Microsoft.Authorization/roleAssignments@2022-04-01' = {
  scope: storage
  name: guid(storage.id, search.id, roles.storageBlobDataReader)
  properties: {
    principalId: search.identity.principalId
    principalType: 'ServicePrincipal'
    roleDefinitionId: subscriptionResourceId('Microsoft.Authorization/roleDefinitions', roles.storageBlobDataReader)
  }
}

resource foundry 'Microsoft.CognitiveServices/accounts@2026-09-01' existing = {
  name: foundryName
}

resource modelUser 'Microsoft.Authorization/roleAssignments@2022-04-01' = {
  scope: foundry
  name: guid(foundry.id, search.id, roles.cognitiveServicesOpenAIUser)
  properties: {
    principalId: search.identity.principalId
    principalType: 'ServicePrincipal'
    roleDefinitionId: subscriptionResourceId(
      'Microsoft.Authorization/roleDefinitions',
      roles.cognitiveServicesOpenAIUser
    )
  }
}

output endpoint string = search.properties.endpoint
