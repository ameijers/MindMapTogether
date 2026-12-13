param name string
param location string
param tags object
param principalId string

var databases = [
  { name: 'mindmap', defaultTtl: -1 }
  // For the storage tests. Cosmos DB removes what they leave behind after an hour.
  { name: 'mindmap-tests', defaultTtl: 3600 }
]

resource account 'Microsoft.DocumentDB/databaseAccounts@2025-10-15' = {
  name: name
  location: location
  tags: tags
  kind: 'GlobalDocumentDB'
  properties: {
    databaseAccountOfferType: 'Standard'
    locations: [{ locationName: location, failoverPriority: 0, isZoneRedundant: false }]
    capabilities: [{ name: 'EnableServerless' }]
    consistencyPolicy: { defaultConsistencyLevel: 'Session' }
    minimalTlsVersion: 'Tls12'
    // Only Entra ID, no keys.
    disableLocalAuth: true
  }
}

module content 'cosmos-database.bicep' = [
  for database in databases: {
    name: 'cosmos-${database.name}'
    params: {
      accountName: account.name
      databaseName: database.name
      defaultTtl: database.defaultTtl
    }
  }
]

resource dataContributor 'Microsoft.DocumentDB/databaseAccounts/sqlRoleDefinitions@2025-10-15' existing = {
  parent: account
  // Cosmos DB Built-in Data Contributor: reading and writing data, not changing databases.
  name: '00000000-0000-0000-0000-000000000002'
}

resource roleAssignment 'Microsoft.DocumentDB/databaseAccounts/sqlRoleAssignments@2025-10-15' = {
  parent: account
  name: guid(account.id, principalId, dataContributor.id)
  properties: {
    principalId: principalId
    roleDefinitionId: dataContributor.id
    scope: account.id
  }
}

output endpoint string = account.properties.documentEndpoint
