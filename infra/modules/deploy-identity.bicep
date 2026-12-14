import { roles } from 'roles.bicep'

// The identity that GitHub Actions deploys with. It can replace the running version of the app, and
// cannot change other resources or give anybody access.
param name string
param location string
param tags object

@description('The GitHub environment that may sign in: repo:<owner>@<id>/<repository>@<id>:environment:<name>.')
param githubSubject string

param registryName string
param containerEnvironmentName string
param containerAppName string
param apiIdentityName string

resource identity 'Microsoft.ManagedIdentity/userAssignedIdentities@2024-11-30' = {
  name: name
  location: location
  tags: tags

  // GitHub proves who it is with a token of its own, so there is no secret to store there.
  resource github 'federatedIdentityCredentials' = {
    name: 'github'
    properties: {
      issuer: 'https://token.actions.githubusercontent.com'
      subject: githubSubject
      audiences: ['api://AzureADTokenExchange']
    }
  }
}

resource registry 'Microsoft.ContainerRegistry/registries@2025-11-01' existing = {
  name: registryName
}

resource push 'Microsoft.Authorization/roleAssignments@2022-04-01' = {
  scope: registry
  name: guid(registry.id, identity.id, roles.acrPush)
  properties: {
    principalId: identity.properties.principalId
    principalType: 'ServicePrincipal'
    roleDefinitionId: subscriptionResourceId('Microsoft.Authorization/roleDefinitions', roles.acrPush)
  }
}

resource app 'Microsoft.App/containerApps@2026-07-01' existing = {
  name: containerAppName
}

resource updateApp 'Microsoft.Authorization/roleAssignments@2022-04-01' = {
  scope: app
  name: guid(app.id, identity.id, roles.containerAppsContributor)
  properties: {
    principalId: identity.properties.principalId
    principalType: 'ServicePrincipal'
    roleDefinitionId: subscriptionResourceId('Microsoft.Authorization/roleDefinitions', roles.containerAppsContributor)
  }
}

// On an environment, this role can only read it and put an app in it.
resource containerEnvironment 'Microsoft.App/managedEnvironments@2026-07-01' existing = {
  name: containerEnvironmentName
}

resource joinEnvironment 'Microsoft.Authorization/roleAssignments@2022-04-01' = {
  scope: containerEnvironment
  name: guid(containerEnvironment.id, identity.id, roles.containerAppsContributor)
  properties: {
    principalId: identity.properties.principalId
    principalType: 'ServicePrincipal'
    roleDefinitionId: subscriptionResourceId('Microsoft.Authorization/roleDefinitions', roles.containerAppsContributor)
  }
}

// Updating an app that runs as another identity needs the right to use that identity.
resource apiIdentity 'Microsoft.ManagedIdentity/userAssignedIdentities@2024-11-30' existing = {
  name: apiIdentityName
}

resource useApiIdentity 'Microsoft.Authorization/roleAssignments@2022-04-01' = {
  scope: apiIdentity
  name: guid(apiIdentity.id, identity.id, roles.managedIdentityOperator)
  properties: {
    principalId: identity.properties.principalId
    principalType: 'ServicePrincipal'
    roleDefinitionId: subscriptionResourceId('Microsoft.Authorization/roleDefinitions', roles.managedIdentityOperator)
  }
}

// azd looks up the app in the resource group by its tag.
resource readGroup 'Microsoft.Authorization/roleAssignments@2022-04-01' = {
  name: guid(resourceGroup().id, identity.id, roles.reader)
  properties: {
    principalId: identity.properties.principalId
    principalType: 'ServicePrincipal'
    roleDefinitionId: subscriptionResourceId('Microsoft.Authorization/roleDefinitions', roles.reader)
  }
}

output clientId string = identity.properties.clientId
