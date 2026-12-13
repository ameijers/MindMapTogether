// One database with the containers of README section 13. Same names and partition keys as
// CosmosContainers.cs and the AppHost. A partition key cannot be changed afterwards.
param accountName string
param databaseName string

@description('Seconds after which documents disappear; -1 is never.')
param defaultTtl int

var tenantKey = { paths: ['/tenantId'], kind: 'Hash', version: 2 }
var mapKey = { paths: ['/tenantId', '/mapId'], kind: 'MultiHash', version: 2 }

var indexEverything = {
  indexingMode: 'consistent'
  includedPaths: [{ path: '/*' }]
  excludedPaths: [{ path: '/"_etag"/?' }]
}

// Only what we search on. Indexing the text of every node and operation would make writing expensive.
var indexMapContent = {
  indexingMode: 'consistent'
  includedPaths: [
    { path: '/tenantId/?' }
    { path: '/mapId/?' }
    { path: '/type/?' }
    { path: '/seq/?' }
    { path: '/operationId/?' }
    { path: '/clientOpId/?' }
    { path: '/actorKind/?' }
    { path: '/actorId/?' }
    { path: '/messageId/?' }
  ]
  excludedPaths: [{ path: '/*' }]
}

var containers = [
  { name: 'maps', partitionKey: tenantKey, indexingPolicy: indexEverything }
  { name: 'mapcontent', partitionKey: mapKey, indexingPolicy: indexMapContent }
  { name: 'runs', partitionKey: mapKey, indexingPolicy: indexEverything }
  { name: 'usage', partitionKey: tenantKey, indexingPolicy: indexEverything }
]

resource account 'Microsoft.DocumentDB/databaseAccounts@2025-10-15' existing = {
  name: accountName
}

resource database 'Microsoft.DocumentDB/databaseAccounts/sqlDatabases@2025-10-15' = {
  parent: account
  name: databaseName
  properties: {
    resource: { id: databaseName }
  }
}

resource container 'Microsoft.DocumentDB/databaseAccounts/sqlDatabases/containers@2025-10-15' = [
  for item in containers: {
    parent: database
    name: item.name
    properties: {
      resource: {
        id: item.name
        partitionKey: item.partitionKey
        indexingPolicy: item.indexingPolicy
        defaultTtl: defaultTtl
      }
    }
  }
]
