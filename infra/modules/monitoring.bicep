import { roles } from 'roles.bicep'

param workspaceName string
param applicationInsightsName string
param location string
param tags object
param apiPrincipalId string
param developerPrincipalId string

@description('Logging stops for the day after this many GB, so that a mistake cannot become expensive.')
param dailyQuotaGb int = 1

@description('Where alerts are sent. Empty: they only show in the portal.')
param alertEmail string = ''

@description('An alert when the models cost more than this in 24 hours, in the currency of the price list.')
param dailyModelCostAlert int = 5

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

// The dashboards and alerts of README §16. The same queries are in docs/monitoring.md.
var queries = {
  activeMaps: 'AppRequests | where Url has "/snapshot" | extend map = extract(@"/api/maps/([^/?]+)/snapshot", 1, Url) | summarize ["Maps opened"] = dcount(map) by bin(TimeGenerated, 1d) | render columnchart'
  runsPerDay: 'AppMetrics | where Name == "mindmap.runs.started" | summarize Runs = sum(Sum) by bin(TimeGenerated, 1d), Mode = tostring(Properties.mode) | render columnchart'
  costPerAgent: 'AppMetrics | where Name == "mindmap.model.cost" | summarize Cost = round(sum(Sum), 2) by Agent = tostring(Properties.agent), Model = tostring(Properties.deployment) | order by Cost desc'
  failedRuns: 'AppMetrics | where Name == "mindmap.runs.ended" | summarize Ended = sum(Sum), Failed = sumif(Sum, tostring(Properties.status) == "Failed") by bin(TimeGenerated, 1d) | extend ["Failed %"] = round(100.0 * Failed / Ended, 1) | render timechart'
  ingestionFailures: 'AppMetrics | where Name == "mindmap.documents.read" | summarize Documents = sum(Sum) by bin(TimeGenerated, 1d), Outcome = tostring(Properties.outcome) | render columnchart'
  agentLatency: 'AppDependencies | where Name == "agent_turn" | summarize ["p95 seconds"] = round(percentile(DurationMs, 95) / 1000, 1) by bin(TimeGenerated, 1h), Agent = tostring(Properties.agentName) | render timechart'
}

var panels = [
  { title: 'Active maps per day', query: queries.activeMaps }
  { title: 'Runs of the agents per day', query: queries.runsPerDay }
  { title: 'Model cost per agent and model', query: queries.costPerAgent }
  { title: 'Failed runs', query: queries.failedRuns }
  { title: 'Documents read, and why not', query: queries.ingestionFailures }
  { title: 'p95 time of an agent turn', query: queries.agentLatency }
]

var workbookItems = [
  for (panel, index) in panels: {
    type: 3
    name: 'panel-${index}'
    content: {
      version: 'KqlItem/1.0'
      title: panel.title
      query: panel.query
      queryType: 0
      resourceType: 'microsoft.operationalinsights/workspaces'
      timeContext: { durationMs: 2592000000 }
    }
    customWidth: '50'
  }
]

resource workbook 'Microsoft.Insights/workbooks@2023-06-01' = {
  // A workbook needs a GUID as its name.
  name: guid(workspace.id, 'mindmap-workbook')
  location: location
  tags: tags
  kind: 'shared'
  properties: {
    displayName: 'MindMapTogether'
    category: 'workbook'
    sourceId: workspace.id
    serializedData: string({ version: 'Notebook/1.0', items: workbookItems })
  }
}

resource actionGroup 'Microsoft.Insights/actionGroups@2023-01-01' = if (!empty(alertEmail)) {
  name: 'ag-mindmap'
  location: 'global'
  tags: tags
  properties: {
    groupShortName: 'mindmap'
    enabled: true
    emailReceivers: [{ name: 'team', emailAddress: alertEmail, useCommonAlertSchema: true }]
  }
}

var alerts = [
  {
    name: 'alert-mindmap-model-cost'
    title: 'Model cost is high'
    description: 'The models cost more than ${dailyModelCostAlert} in the last 24 hours. Budgets per map and per person still apply; this is about the environment as a whole.'
    severity: 2
    frequency: 'PT1H'
    window: 'P1D'
    query: 'AppMetrics | where Name == "mindmap.model.cost" | summarize Cost = sum(Sum)'
    measure: 'Cost'
    threshold: dailyModelCostAlert
  }
  {
    name: 'alert-mindmap-ingestion-failures'
    title: 'Documents cannot be read'
    description: 'More than a quarter of the documents in the last hour could not be read because of a timeout or an error, and at least three.'
    severity: 2
    frequency: 'PT15M'
    window: 'PT1H'
    query: 'AppMetrics | where Name == "mindmap.documents.read" | summarize All = sum(Sum), Failed = sumif(Sum, tostring(Properties.outcome) in ("timeout", "error")) | where Failed >= 3 | extend Percent = 100.0 * Failed / All'
    measure: 'Percent'
    threshold: 25
  }
  {
    name: 'alert-mindmap-agent-errors'
    title: 'Agents fail'
    description: 'More than a fifth of the runs of the agents in the last hour failed, and at least three.'
    severity: 1
    frequency: 'PT15M'
    window: 'PT1H'
    query: 'AppMetrics | where Name == "mindmap.runs.ended" | summarize All = sum(Sum), Failed = sumif(Sum, tostring(Properties.status) == "Failed") | where Failed >= 3 | extend Percent = 100.0 * Failed / All'
    measure: 'Percent'
    threshold: 20
  }
]

resource alertRules 'Microsoft.Insights/scheduledQueryRules@2023-12-01' = [
  for alert in alerts: {
    name: alert.name
    location: location
    tags: tags
    properties: {
      displayName: alert.title
      description: alert.description
      severity: alert.severity
      enabled: true
      scopes: [workspace.id]
      evaluationFrequency: alert.frequency
      windowSize: alert.window
      criteria: {
        allOf: [
          {
            query: alert.query
            timeAggregation: 'Maximum'
            metricMeasureColumn: alert.measure
            operator: 'GreaterThan'
            threshold: alert.threshold
            failingPeriods: { numberOfEvaluationPeriods: 1, minFailingPeriodsToAlert: 1 }
          }
        ]
      }
      autoMitigate: true
      actions: { actionGroups: empty(alertEmail) ? [] : [actionGroup.id] }
    }
  }
]

output workspaceId string = workspace.id
output applicationInsightsName string = applicationInsights.name
output connectionString string = applicationInsights.properties.ConnectionString
