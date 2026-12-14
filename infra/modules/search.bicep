import { roles } from 'roles.bicep'

// Azure AI Search, the base of Foundry IQ, in the tier that is paid per use: computing stops ten
// minutes after the last question. The tier can't be changed later. A service with another tier is a
// new one, for which the documents have to be read again.
param name string
param location string
param tags object
param apiPrincipalId string
param developerPrincipalId string

resource search 'Microsoft.Search/searchServices@2026-11-01' = {
  name: name
  location: location
  tags: tags
  sku: { name: 'serverless' }
  properties: {
    // Only Entra ID, no keys.
    disableLocalAuth: true
  }
}

// The API creates the index and fills it. The service does nothing by itself, so it needs no
// identity and no rights to our documents and models.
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

output endpoint string = search.properties.endpoint
