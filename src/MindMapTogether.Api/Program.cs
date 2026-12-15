using MindMapTogether.Agents;
using MindMapTogether.Agents.Orchestration;
using MindMapTogether.Api.Agents;
using MindMapTogether.Api.Cost;
using MindMapTogether.Api.Documents;
using MindMapTogether.Api.Hubs;
using MindMapTogether.Api.Maps;
using MindMapTogether.Api.RateLimiting;
using MindMapTogether.Api.Security;
using MindMapTogether.Api.Web;
using MindMapTogether.Application;
using MindMapTogether.Application.Chat;
using MindMapTogether.Application.Maps;
using MindMapTogether.Application.Operations;
using MindMapTogether.Application.Security;
using MindMapTogether.Application.Telemetry;
using MindMapTogether.Infrastructure;
using MindMapTogether.ServiceDefaults;
using OpenTelemetry.Metrics;
using OpenTelemetry.Trace;

const long MaxRequestBytes = 1024 * 1024;

var builder = WebApplication.CreateBuilder(args);

builder.AddServiceDefaults();
builder.AddInfrastructure();
builder.AddEntraSignIn();
builder.AddUserRateLimits();
builder.AddMapHub();
builder.AddDocuments();
builder.AddExports();
builder.AddCosts();
builder.AddAgents();
builder.AddWebApp();

builder.WebHost.ConfigureKestrel(options => options.Limits.MaxRequestBodySize = MaxRequestBytes);
builder.Services.AddProblemDetails();
builder.Services.ConfigureHttpJsonOptions(options => MapJson.Configure(options.SerializerOptions));

// A request that cannot be read is an ordinary 400, also in development.
builder.Services.Configure<RouteHandlerOptions>(options => options.ThrowOnBadRequest = false);

builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddSingleton<IMapAuthorization, MapAuthorization>();
builder.Services.AddSingleton<OperationEngine>();
builder.Services.AddSingleton<MapService>();
builder.Services.AddSingleton<ChatService>();
builder.Services.AddSingleton<MapAnnouncer>();

builder.Services.ConfigureOpenTelemetryTracerProvider(tracing => tracing.AddSource(AgentTelemetry.SourceName));
builder.Services.ConfigureOpenTelemetryMeterProvider(metrics => metrics.AddMeter(AppMetrics.MeterName));

var app = builder.Build();

app.UseSecurityHeaders();
app.UseExceptionHandler();
app.UseStatusCodePages();
app.UseWebApp();
app.UseAuthentication();
app.UseAuthorization();
app.UseRateLimiter();

app.MapDefaultEndpoints();
app.MapConfigEndpoint();
app.MapMapEndpoints();
app.MapDocumentEndpoints();
app.MapExportEndpoints();
app.MapCostEndpoints();
app.MapAgentEndpoint();
app.MapMapHub();
app.MapWebApp();

await app.RunAsync();
