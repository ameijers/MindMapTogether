var builder = DistributedApplication.CreateBuilder(args);

// Local emulators. Aspire injects their connection settings at run time; nothing is stored in config files.
var cosmos = builder.AddAzureCosmosDB("cosmos")
    .RunAsEmulator();

// Same names and partition keys as CosmosContainers.cs and infra/modules/cosmos.bicep.
var database = cosmos.AddCosmosDatabase("mindmap");
database.AddContainer("maps", "/tenantId");
database.AddContainer("mapcontent", ["/tenantId", "/mapId"]);
database.AddContainer("runs", ["/tenantId", "/mapId"]);
database.AddContainer("usage", "/tenantId");

var storage = builder.AddAzureStorage("storage")
    .RunAsEmulator();
var blobs = storage.AddBlobs("blobs");

// Same name as in BlobDocumentStore.cs and infra/modules/storage.bicep.
var documents = storage.AddBlobContainer("documents");

var api = builder.AddDotnetProject("api", "../MindMapTogether.Api/MindMapTogether.Api.csproj")
    .WithReference(cosmos)
    .WithReference(blobs)
    .WaitFor(cosmos)
    .WaitFor(documents)
    .WithHttpHealthCheck("/health");

// The Vite dev server proxies /api and /hubs to the API (see src/web/vite.config.ts). The port is
// fixed because it is in the redirect URI of the Entra ID app registration (docs/setup-entra.md).
builder.AddViteApp("web", "../web")
    .WithReference(api)
    .WaitFor(api)
    .WithEndpoint("http", endpoint => endpoint.Port = 5173)
    .WithExternalHttpEndpoints();

await builder.Build().RunAsync();
