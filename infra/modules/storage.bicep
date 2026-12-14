import { roles } from 'roles.bicep'

param name string
param location string
param tags object
param apiPrincipalId string
param developerPrincipalId string

resource storage 'Microsoft.Storage/storageAccounts@2026-09-01' = {
  name: name
  location: location
  tags: tags
  kind: 'StorageV2'
  sku: { name: 'Standard_LRS' }
  properties: {
    accessTier: 'Hot'
    minimumTlsVersion: 'TLS1_2'
    supportsHttpsTrafficOnly: true
    allowBlobPublicAccess: false
    // Only Entra ID, no keys.
    allowSharedKeyAccess: false
    defaultToOAuthAuthentication: true
  }

  resource blobs 'blobServices' = {
    name: 'default'
    properties: {
      deleteRetentionPolicy: { enabled: true, days: 7 }
    }

    // Uploaded documents. The path of a blob starts with the tenant id (README section 15).
    resource documents 'containers' = {
      name: 'documents'
      properties: { publicAccess: 'None' }
    }
  }
}

var contributors = [
  { principalId: apiPrincipalId, principalType: 'ServicePrincipal' }
  { principalId: developerPrincipalId, principalType: 'User' }
]

resource roleAssignments 'Microsoft.Authorization/roleAssignments@2022-04-01' = [
  for contributor in contributors: {
    scope: storage
    name: guid(storage.id, contributor.principalId, roles.storageBlobDataContributor)
    properties: {
      principalId: contributor.principalId
      principalType: contributor.principalType
      roleDefinitionId: subscriptionResourceId(
        'Microsoft.Authorization/roleDefinitions',
        roles.storageBlobDataContributor
      )
    }
  }
]

output name string = storage.name
output blobEndpoint string = storage.properties.primaryEndpoints.blob
