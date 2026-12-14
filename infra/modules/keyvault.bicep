import { roles } from 'roles.bicep'

// Empty for now: every connection works without secrets. It is here for services that cannot.
param name string
param location string
param tags object
param apiPrincipalId string
param developerPrincipalId string

resource vault 'Microsoft.KeyVault/vaults@2026-05-15' = {
  name: name
  location: location
  tags: tags
  properties: {
    tenantId: tenant().tenantId
    sku: { family: 'A', name: 'standard' }
    enableRbacAuthorization: true
    enableSoftDelete: true
    softDeleteRetentionInDays: 7
  }
}

var assignments = [
  { principalId: apiPrincipalId, principalType: 'ServicePrincipal', role: roles.keyVaultSecretsUser }
  { principalId: developerPrincipalId, principalType: 'User', role: roles.keyVaultSecretsOfficer }
]

resource roleAssignments 'Microsoft.Authorization/roleAssignments@2022-04-01' = [
  for assignment in assignments: {
    scope: vault
    name: guid(vault.id, assignment.principalId, assignment.role)
    properties: {
      principalId: assignment.principalId
      principalType: assignment.principalType
      roleDefinitionId: subscriptionResourceId('Microsoft.Authorization/roleDefinitions', assignment.role)
    }
  }
]

output endpoint string = vault.properties.vaultUri
