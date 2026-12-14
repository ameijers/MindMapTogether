// The image that a container app runs now. A module of its own, because a template cannot read a
// resource that it also changes.
param containerAppName string

resource app 'Microsoft.App/containerApps@2026-07-01' existing = {
  name: containerAppName
}

output image string = app.properties.template.containers[0].image
