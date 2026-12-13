var builder = DistributedApplication.CreateBuilder(args);

// Local emulators. Aspire injects their connection settings at run time; nothing is stored in config files.
var cosmos = builder.AddAzureCosmosDB("cosmos")
    .RunAsEmulator();

var blobs = builder.AddAzureStorage("storage")
    .RunAsEmulator()
    .AddBlobs("blobs");

var api = builder.AddDotnetProject("api", "../MindMapTogether.Api/MindMapTogether.Api.csproj")
    .WithReference(cosmos)
    .WithReference(blobs)
    .WaitFor(cosmos)
    .WaitFor(blobs)
    .WithHttpHealthCheck("/health");

// The Vite dev server proxies /api and /hubs to the API (see src/web/vite.config.ts).
builder.AddViteApp("web", "../web")
    .WithReference(api)
    .WaitFor(api)
    .WithExternalHttpEndpoints();

await builder.Build().RunAsync();
