import { roles } from 'roles.bicep'

param name string
param location string
param tags object
param apiPrincipalId string
param developerPrincipalId string
param allowedOrigins string[]

resource signalR 'Microsoft.SignalRService/signalR@2024-03-01' = {
  name: name
  location: location
  tags: tags
  kind: 'SignalR'
  // Free: 20 connections at a time and 20,000 messages a day, enough for development.
  sku: { name: 'Free_F1', capacity: 1 }
  properties: {
    features: [{ flag: 'ServiceMode', value: 'Default' }]
    cors: { allowedOrigins: allowedOrigins }
    // Only Entra ID, no keys.
    disableLocalAuth: true
  }
}

var appServerRole = subscriptionResourceId('Microsoft.Authorization/roleDefinitions', roles.signalRAppServer)

var appServers = [
  { principalId: developerPrincipalId, principalType: 'User' }
  { principalId: apiPrincipalId, principalType: 'ServicePrincipal' }
]

resource roleAssignments 'Microsoft.Authorization/roleAssignments@2022-04-01' = [
  for appServer in appServers: {
    scope: signalR
    name: guid(signalR.id, appServer.principalId, appServerRole)
    properties: {
      principalId: appServer.principalId
      principalType: appServer.principalType
      roleDefinitionId: appServerRole
    }
  }
]

output endpoint string = 'https://${signalR.properties.hostName}'
