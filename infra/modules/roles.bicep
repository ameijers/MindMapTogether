// Ids of the built-in Azure roles we use. These are the same in every subscription.
@export()
var roles = {
  acrPull: '7f951dda-4ed3-4680-a7ca-43fe172d538d'
  acrPush: '8311e382-0749-4cb8-b61a-304f252e45ec'
  cognitiveServicesOpenAIUser: '5e0bd9bd-7b93-4f28-af87-19fc36ad61bd'
  containerAppsContributor: '358470bc-b998-42bd-ab17-a7e34c199c0f'
  // Calls models, agents and Content Understanding. Cannot deploy models or change the resource.
  foundryUser: '53ca6127-db72-4b80-b1b0-d745d6d5456d'
  keyVaultSecretsOfficer: 'b86a8fe4-44ce-4948-aee5-eccb2c155cd7'
  keyVaultSecretsUser: '4633458b-17de-408a-b874-0445c86b69e6'
  logAnalyticsReader: '73c42c96-874c-492b-b04d-ab87d138a893'
  managedIdentityOperator: 'f1a07417-d97a-45cb-824c-7a7467783830'
  // Sends telemetry.
  monitoringMetricsPublisher: '3913510d-42f4-4e42-8a64-420c390055eb'
  reader: 'acdd72a7-3385-48ef-bd42-f606fba81ae7'
  searchIndexDataContributor: '8ebe5a00-799e-43f5-93ac-243d3dce84a7'
  searchServiceContributor: '7ca78c08-252a-4471-8644-bb5ff32d4ba0'
  // Lets an API process connect to the service and send messages.
  signalRAppServer: '420fcaa2-552c-430f-98ca-3264be4806c7'
  storageBlobDataContributor: 'ba92f5b4-2d11-453d-a403-e96b0029c9fe'
  storageBlobDataReader: '2a2b9908-6ea1-4ae2-8e65-a410df84e7d1'
}
