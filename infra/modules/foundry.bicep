import { roles } from 'roles.bicep'

@description('A model and the name under which the app calls it.')
@export()
type modelDeployment = {
  @description('Name of the deployment. The configuration of the agents refers to it.')
  name: string

  model: string
  version: string

  @description('Highest use, in thousands of tokens a minute. This is a limit, not something you pay for.')
  capacity: int
}

param name string
param projectName string
param location string
param tags object
param apiPrincipalId string
param developerPrincipalId string
param applicationInsightsName string
param deployments modelDeployment[]

@description('DataZoneStandard keeps the processing in the EU when the resource is in the EU. GlobalStandard does not.')
param deploymentType string

// Models, agents and Content Understanding are all part of this one resource.
resource account 'Microsoft.CognitiveServices/accounts@2026-09-01' = {
  name: name
  location: location
  tags: tags
  kind: 'AIServices'
  sku: { name: 'S0' }
  identity: { type: 'SystemAssigned' }
  properties: {
    allowProjectManagement: true
    // Signing in with Entra ID needs a subdomain of its own.
    customSubDomainName: name
    publicNetworkAccess: 'Enabled'
    // Only Entra ID, no keys.
    disableLocalAuth: true
  }
}

// One at a time: the resource refuses a second change while the first is still running.
@batchSize(1)
resource modelDeployments 'Microsoft.CognitiveServices/accounts/deployments@2026-09-01' = [
  for deployment in deployments: {
    parent: account
    name: deployment.name
    sku: { name: deploymentType, capacity: deployment.capacity }
    properties: {
      model: { format: 'OpenAI', name: deployment.model, version: deployment.version }
      // Agents behave differently with another version, so we choose when to change it.
      versionUpgradeOption: 'OnceCurrentVersionExpired'
    }
  }
]

resource project 'Microsoft.CognitiveServices/accounts/projects@2026-09-01' = {
  parent: account
  name: projectName
  location: location
  tags: tags
  identity: { type: 'SystemAssigned' }
  properties: {
    displayName: 'MindMapTogether'
    description: 'The agents of MindMapTogether.'
  }
  dependsOn: [modelDeployments]
}

resource applicationInsights 'Microsoft.Insights/components@2020-02-02' existing = {
  name: applicationInsightsName
}

resource projectPublisher 'Microsoft.Authorization/roleAssignments@2022-04-01' = {
  scope: applicationInsights
  name: guid(applicationInsights.id, project.id, roles.monitoringMetricsPublisher)
  properties: {
    principalId: project.identity.principalId
    principalType: 'ServicePrincipal'
    roleDefinitionId: subscriptionResourceId(
      'Microsoft.Authorization/roleDefinitions',
      roles.monitoringMetricsPublisher
    )
  }
}

// Shows the traces and the cost of the agents in the Foundry portal.
resource tracing 'Microsoft.CognitiveServices/accounts/projects/connections@2026-09-01' = {
  parent: project
  name: 'application-insights'
  properties: {
    category: 'AppInsights'
    target: applicationInsights.id
    // The only value without a key that Application Insights accepts. Missing in Bicep's description of the API:
    // https://learn.microsoft.com/azure/foundry/observability/how-to/trace-ingestion-entra-authentication
    #disable-next-line BCP036
    authType: 'ProjectManagedIdentity'
    metadata: {
      ApiType: 'Azure'
      ResourceId: applicationInsights.id
      ApplicationInsightsConnectionString: applicationInsights.properties.ConnectionString
    }
  }
  dependsOn: [projectPublisher]
}

var users = [
  { principalId: apiPrincipalId, principalType: 'ServicePrincipal' }
  { principalId: developerPrincipalId, principalType: 'User' }
]

resource userAssignments 'Microsoft.Authorization/roleAssignments@2022-04-01' = [
  for user in users: {
    scope: account
    name: guid(account.id, user.principalId, roles.foundryUser)
    properties: {
      principalId: user.principalId
      principalType: user.principalType
      roleDefinitionId: subscriptionResourceId('Microsoft.Authorization/roleDefinitions', roles.foundryUser)
    }
  }
]

resource projectUser 'Microsoft.Authorization/roleAssignments@2022-04-01' = {
  scope: account
  name: guid(account.id, project.id, roles.foundryUser)
  properties: {
    principalId: project.identity.principalId
    principalType: 'ServicePrincipal'
    roleDefinitionId: subscriptionResourceId('Microsoft.Authorization/roleDefinitions', roles.foundryUser)
  }
}

output name string = account.name
output endpoint string = account.properties.endpoint
output projectEndpoint string = project.properties.endpoints['AI Foundry API']
