import { roles } from 'roles.bicep'

param workspaceName string
param applicationInsightsName string
param location string
param tags object
param apiPrincipalId string
param developerPrincipalId string

@description('Logging stops for the day after this many GB, so that a mistake cannot become expensive.')
param dailyQuotaGb int = 1

resource workspace 'Microsoft.OperationalInsights/workspaces@2026-03-01' = {
  name: workspaceName
  location: location
  tags: tags
  properties: {
    sku: { name: 'PerGB2018' }
    retentionInDays: 30
    workspaceCapping: { dailyQuotaGb: dailyQuotaGb }
    features: { disableLocalAuth: true }
  }
}

resource applicationInsights 'Microsoft.Insights/components@2020-02-02' = {
  name: applicationInsightsName
  location: location
  tags: tags
  kind: 'web'
  properties: {
    Application_Type: 'web'
    WorkspaceResourceId: workspace.id
    // The connection string alone is not enough to send telemetry; that needs a role.
    DisableLocalAuth: true
  }
}

var publishers = [
  { principalId: apiPrincipalId, principalType: 'ServicePrincipal' }
  { principalId: developerPrincipalId, principalType: 'User' }
]

resource publisherAssignments 'Microsoft.Authorization/roleAssignments@2022-04-01' = [
  for publisher in publishers: {
    scope: applicationInsights
    name: guid(applicationInsights.id, publisher.principalId, roles.monitoringMetricsPublisher)
    properties: {
      principalId: publisher.principalId
      principalType: publisher.principalType
      roleDefinitionId: subscriptionResourceId(
        'Microsoft.Authorization/roleDefinitions',
        roles.monitoringMetricsPublisher
      )
    }
  }
]

resource readerAssignment 'Microsoft.Authorization/roleAssignments@2022-04-01' = {
  scope: workspace
  name: guid(workspace.id, developerPrincipalId, roles.logAnalyticsReader)
  properties: {
    principalId: developerPrincipalId
    principalType: 'User'
    roleDefinitionId: subscriptionResourceId('Microsoft.Authorization/roleDefinitions', roles.logAnalyticsReader)
  }
}

output workspaceId string = workspace.id
output applicationInsightsName string = applicationInsights.name
output connectionString string = applicationInsights.properties.ConnectionString
