param name string
param location string
param tags object
param principalId string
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

// SignalR App Server: lets an API process connect to the service and send messages.
resource appServer 'Microsoft.Authorization/roleDefinitions@2022-04-01' existing = {
  scope: subscription()
  name: '420fcaa2-552c-430f-98ca-3264be4806c7'
}

resource roleAssignment 'Microsoft.Authorization/roleAssignments@2022-04-01' = {
  scope: signalR
  name: guid(signalR.id, principalId, appServer.id)
  properties: {
    principalId: principalId
    roleDefinitionId: appServer.id
    principalType: 'User'
  }
}

output endpoint string = 'https://${signalR.properties.hostName}'
