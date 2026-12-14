import { roles } from 'roles.bicep'

param name string
param location string
param tags object
param apiPrincipalId string
param developerPrincipalId string

resource registry 'Microsoft.ContainerRegistry/registries@2025-11-01' = {
  name: name
  location: location
  tags: tags
  sku: { name: 'Basic' }
  properties: {
    // Only Entra ID, no password.
    adminUserEnabled: false
    anonymousPullEnabled: false
  }
}

var assignments = [
  { principalId: apiPrincipalId, principalType: 'ServicePrincipal', role: roles.acrPull }
  { principalId: developerPrincipalId, principalType: 'User', role: roles.acrPush }
]

resource roleAssignments 'Microsoft.Authorization/roleAssignments@2022-04-01' = [
  for assignment in assignments: {
    scope: registry
    name: guid(registry.id, assignment.principalId, assignment.role)
    properties: {
      principalId: assignment.principalId
      principalType: assignment.principalType
      roleDefinitionId: subscriptionResourceId('Microsoft.Authorization/roleDefinitions', assignment.role)
    }
  }
]

output name string = registry.name
output loginServer string = registry.properties.loginServer
