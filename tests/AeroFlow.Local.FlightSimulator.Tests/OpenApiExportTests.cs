using System.Net;
using System.Text.Json;
using System.Text.Json.Nodes;
using AeroFlow.Local.FlightSimulator;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Xunit;

namespace AeroFlow.Local.FlightSimulator.Tests;

/// <summary>
/// openapi/flight-simulator.json is written at build time by Microsoft.Extensions.ApiDescription.Server
/// (see the simulator's csproj) and catalogued by Backstage (ADR-0024). These tests prove the exported file is the
/// document the running app serves, and that the Scalar UI is on when docs are enabled (ADR-0015).
/// Commit the file after any API change: the build rewrites it, so it shows up in <c>git diff</c>.
/// </summary>
public sealed class OpenApiExportTests(WebApplicationFactory<Program> factory) : IClassFixture<WebApplicationFactory<Program>>
{
    private HttpClient DocsEnabledClient() =>
        factory.WithWebHostBuilder(b =>
        {
            b.UseSetting("ApiDocs:Enabled", "true");
            // No Service Bus in tests: drop the publishing worker.
            b.ConfigureServices(s =>
            {
                foreach (var d in s.Where(d => d.ServiceType == typeof(IHostedService) && d.ImplementationType == typeof(FlightSimulatorWorker)).ToList())
                {
                    s.Remove(d);
                }
            });
        }).CreateClient();

    [Fact]
    public async Task Build_time_openapi_file_matches_the_live_document()
    {
        var live = Normalise(await DocsEnabledClient().GetStringAsync("/openapi/v1.json"));
        var path = SpecPath();

        Assert.True(File.Exists(path), $"{path} is missing. Build the FlightSimulator project to generate it.");
        Assert.True(
            Normalise(await File.ReadAllTextAsync(path)) == live,
            "openapi/flight-simulator.json differs from the live /openapi/v1.json. Rebuild the FlightSimulator project and commit the file.");
    }

    [Fact]
    public async Task Openapi_document_lists_the_scenario_endpoints()
    {
        using var doc = JsonDocument.Parse(await DocsEnabledClient().GetStringAsync("/openapi/v1.json"));
        var paths = doc.RootElement.GetProperty("paths");

        Assert.True(paths.TryGetProperty("/scenarios/flights", out _), "missing path /scenarios/flights");
        Assert.True(paths.TryGetProperty("/scenarios/delay", out _), "missing path /scenarios/delay");
    }

    [Fact]
    public async Task Scalar_ui_is_served()
    {
        var response = await DocsEnabledClient().GetAsync("/scalar");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("text/html", response.Content.Headers.ContentType?.MediaType);
    }

    [Fact]
    public async Task Docs_are_off_unless_enabled()
    {
        var client = factory.WithWebHostBuilder(b =>
        {
            b.UseSetting("ApiDocs:Enabled", "false");
            b.ConfigureServices(s =>
            {
                foreach (var d in s.Where(d => d.ServiceType == typeof(IHostedService) && d.ImplementationType == typeof(FlightSimulatorWorker)).ToList())
                {
                    s.Remove(d);
                }
            });
        }).CreateClient();

        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync("/openapi/v1.json")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync("/scalar")).StatusCode);
    }

    private static string SpecPath()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && dir.GetFiles("*.sln").Length == 0)
        {
            dir = dir.Parent;
        }

        return Path.Combine(
            dir?.FullName ?? throw new InvalidOperationException("Solution directory not found."),
            "openapi",
            "flight-simulator.json");
    }

    // The live document adds a "servers" entry from the request's host (http://localhost/ in the test host); the
    // build-time export has no request, so it has none. That is the only difference we expect, so drop it.
    private static string Normalise(string json)
    {
        var node = JsonNode.Parse(json)!.AsObject();
        node.Remove("servers");
        return node.ToJsonString(new JsonSerializerOptions { WriteIndented = true }).Replace("\r\n", "\n");
    }
}
