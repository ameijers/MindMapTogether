// The API, which also serves the web app.
param name string
param location string

@description('azd finds the app by the tag azd-service-name.')
param tags object

param environmentId string
param identityId string
param registryServer string

@description('Whether the app has been created before. azd fills it in.')
param exists bool

param settings { name: string, value: string }[]

// `azd provision` describes the whole app, including its image. Without this it would replace the
// deployed version with the placeholder.
module current 'current-image.bicep' = if (exists) {
  name: 'current-image'
  params: { containerAppName: name }
}

// Runs until the first `azd deploy`. Listens on port 8080, as our own image does.
var placeholder = 'mcr.microsoft.com/dotnet/samples:aspnetapp'
var port = 8080

resource app 'Microsoft.App/containerApps@2026-07-01' = {
  name: name
  location: location
  tags: tags
  identity: {
    type: 'UserAssigned'
    userAssignedIdentities: { '${identityId}': {} }
  }
  properties: {
    environmentId: environmentId
    workloadProfileName: 'Consumption'
    configuration: {
      activeRevisionsMode: 'Single'
      ingress: {
        external: true
        targetPort: port
        transport: 'auto'
        allowInsecure: false
      }
      registries: [{ server: registryServer, identity: identityId }]
    }
    template: {
      containers: [
        {
          name: 'api'
          image: current.?outputs.image ?? placeholder
          env: settings
          resources: { cpu: json('0.25'), memory: '0.5Gi' }
          // The placeholder has no /alive, so this starts with the first `azd provision` after a
          // deployment. Until then, Container Apps only checks the port.
          probes: exists
            ? [
                {
                  type: 'Startup'
                  httpGet: { path: '/alive', port: port }
                  periodSeconds: 3
                  failureThreshold: 30
                }
                {
                  type: 'Liveness'
                  httpGet: { path: '/alive', port: port }
                  periodSeconds: 30
                  timeoutSeconds: 5
                }
              ]
            : []
        }
      ]
      // Exactly one. Not zero: people work through Azure SignalR Service, which Container Apps does
      // not see as traffic, so the app would stop during a session. Not more: who is in a room is
      // kept in memory (README section 12).
      scale: { minReplicas: 1, maxReplicas: 1 }
    }
  }
}

output name string = app.name
output uri string = 'https://${app.properties.configuration.ingress.fqdn}'
