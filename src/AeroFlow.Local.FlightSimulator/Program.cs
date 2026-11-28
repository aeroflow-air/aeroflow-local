using System.Reflection;
using AeroFlow.Local.FlightEvents;
using AeroFlow.Local.FlightSimulator;
using Microsoft.Extensions.Options;
using Microsoft.OpenApi;
using OpenTelemetry.Trace;
using Scalar.AspNetCore;

FlightEventTracing.Enable();

var builder = WebApplication.CreateBuilder(args);

builder.AddServiceDefaults();
builder.Services.AddOpenTelemetry()
    .WithTracing(t => t.AddSource(FlightSimulatorWorker.ActivitySource.Name));

// The build-time OpenAPI export (Microsoft.Extensions.ApiDescription.Server) runs this startup under the
// GetDocument.Insider tool, which does start hosted services. Without a Service Bus connection the publishing worker
// would fail the build, so under that tool we skip the bus client and the worker. Nothing else is skipped, so the
// exported document is the one the real app serves.
var isBuildTimeDocumentExport = Assembly.GetEntryAssembly()?.GetName().Name == "GetDocument.Insider";

// Aspire client integration: connection string comes from the AppHost's WithReference(messaging).
if (!isBuildTimeDocumentExport)
{
    builder.AddAzureServiceBusClient(FlightEventTopics.ConnectionName);
}

builder.Services.AddSingleton(TimeProvider.System);
builder.Services.Configure<SimulatorOptions>(builder.Configuration.GetSection(SimulatorOptions.SectionName));
// One generator shared by the worker (ticks and publishes) and the scenario endpoints (demo controls).
builder.Services.AddSingleton(sp => new FlightGenerator(
    sp.GetRequiredService<IOptions<SimulatorOptions>>().Value.Seed,
    sp.GetRequiredService<TimeProvider>()));
if (!isBuildTimeDocumentExport)
{
    builder.Services.AddHostedService<FlightSimulatorWorker>();
}

// API docs (ADR-0015, net9+ path): the built-in generator produces the OpenAPI document and Scalar renders it.
// AddOpenApi registers the generator only, so the build-time export (Microsoft.Extensions.ApiDescription.Server,
// see the csproj) works without any configuration. The endpoints that expose the document and the UI are gated by
// ApiDocs:Enabled (true in appsettings.Development.json, off by default), like the svc-* services.
builder.Services.AddOpenApi(options => options.AddDocumentTransformer((document, _, _) =>
{
    document.Info = new OpenApiInfo
    {
        Title = "AeroFlow Flight Simulator API",
        Version = "v1",
        Description = "Local demo controls for the flight simulator: list flights that can be delayed and ask for a delay. Changes only the simulated flights; everything downstream arrives as normal flight-events.",
    };
    return Task.CompletedTask;
}));
var apiDocsEnabled = builder.Configuration.GetValue("ApiDocs:Enabled", false);

var app = builder.Build();
app.MapDefaultEndpoints();
app.MapScenarios();

if (apiDocsEnabled)
{
    app.MapOpenApi("/openapi/{documentName}.json");
    app.MapScalarApiReference(options => options.WithTitle("AeroFlow Flight Simulator API"));
}

app.Run();

// Expose for WebApplicationFactory in tests.
public partial class Program;
