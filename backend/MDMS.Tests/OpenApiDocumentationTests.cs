using System.Net;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.HttpsPolicy;
using Microsoft.AspNetCore.Mvc.Abstractions;
using Microsoft.AspNetCore.Mvc.ApiExplorer;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace MDMS.Tests;

public sealed class OpenApiDocumentationTests
{
    private static WebApplicationFactory<Program> CreateFactory(string environment, Dictionary<string, string?>? overrides = null)
    {
        return new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment(environment);
            builder.UseSetting("ConnectionStrings:DefaultConnection", "Host=localhost;Port=5432;Database=mdms_openapi_unused;Username=postgres;Password=postgres");
            builder.UseSetting("Jwt:Issuer", "MDMS.API.Test");
            builder.UseSetting("Jwt:Audience", "MDMS.Clients.Test");
            builder.UseSetting("Jwt:SigningKey", "OpenApi_Test_SigningKey_AtLeast32Chars_2026!");
            builder.UseSetting("Jwt:AccessTokenLifetimeMinutes", "60");
            builder.UseSetting("Cors:AllowedOrigins:0", "http://localhost:5173");
            // TestServer has no TLS listener; configure the production redirect port
            // so the HTTPS middleware exercises its redirect path instead of logging
            // a missing-port warning through the Windows Event Log provider.
            builder.ConfigureServices(services =>
                services.Configure<HttpsRedirectionOptions>(options => options.HttpsPort = 443));

            if (overrides is not null)
            {
                foreach (var kvp in overrides)
                {
                    builder.UseSetting(kvp.Key, kvp.Value);
                }
            }
        });
    }

    [Fact]
    public async Task Development_SwaggerUi_And_OpenApiJson_Load_Without_Authentication()
    {
        await using var factory = CreateFactory("Development");
        using var client = factory.CreateClient();

        var swaggerResponse = await client.GetAsync("/swagger/index.html");
        Assert.Equal(HttpStatusCode.OK, swaggerResponse.StatusCode);
        var swaggerHtml = await swaggerResponse.Content.ReadAsStringAsync();
        Assert.Contains("MDMS API", swaggerHtml, StringComparison.Ordinal);

        var openApiResponse = await client.GetAsync("/openapi/v1.json");
        Assert.Equal(HttpStatusCode.OK, openApiResponse.StatusCode);
        var json = await openApiResponse.Content.ReadAsStringAsync();
        using var doc = JsonDocument.Parse(json);

        Assert.Equal("MDMS API", doc.RootElement.GetProperty("info").GetProperty("title").GetString());
        Assert.Equal("v1", doc.RootElement.GetProperty("info").GetProperty("version").GetString());
        Assert.True(doc.RootElement.GetProperty("components").GetProperty("securitySchemes").TryGetProperty("Bearer", out _));
    }

    [Fact]
    public async Task Production_Does_Not_Expose_OpenApi_Or_SwaggerUi_By_Default()
    {
        await using var factory = CreateFactory("Production");
        using var client = factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            AllowAutoRedirect = false
        });

        var swaggerResponse = await client.GetAsync("/swagger/index.html");
        var openApiResponse = await client.GetAsync("/openapi/v1.json");

        Assert.Equal(HttpStatusCode.TemporaryRedirect, swaggerResponse.StatusCode);
        Assert.Equal(HttpStatusCode.TemporaryRedirect, openApiResponse.StatusCode);
        Assert.Equal("https", swaggerResponse.Headers.Location?.Scheme);
        Assert.Equal("https", openApiResponse.Headers.Location?.Scheme);
    }

    [Fact]
    public async Task OpenApiJson_Covers_All_Controller_Endpoints_And_Functional_Tags()
    {
        await using var factory = CreateFactory("Development");
        using var client = factory.CreateClient();

        var json = await client.GetStringAsync("/openapi/v1.json");
        using var doc = JsonDocument.Parse(json);
        var paths = doc.RootElement.GetProperty("paths");
        Assert.True(paths.TryGetProperty("/api/auth/context", out _), "Missing authenticated client configuration endpoint.");

        var apiDescriptionProvider = factory.Services.GetRequiredService<IApiDescriptionGroupCollectionProvider>();
        var discoveredEndpoints = apiDescriptionProvider.ApiDescriptionGroups.Items
            .SelectMany(g => g.Items)
            .Where(d => d.ActionDescriptor is ControllerActionDescriptor)
            .ToList();

        Assert.True(discoveredEndpoints.Count >= 100, $"Expected at least 100 endpoints, found {discoveredEndpoints.Count}.");

        foreach (var endpoint in discoveredEndpoints)
        {
            var route = "/" + (endpoint.RelativePath ?? string.Empty).TrimStart('/');
            var method = (endpoint.HttpMethod ?? "GET").ToLowerInvariant();

            Assert.True(paths.TryGetProperty(route, out var pathItem), $"Missing OpenAPI path: {route}");
            Assert.True(pathItem.TryGetProperty(method, out var op), $"Missing OpenAPI method {method.ToUpperInvariant()} on {route}");
            Assert.False(string.IsNullOrWhiteSpace(op.GetProperty("summary").GetString()), $"Missing summary on {method.ToUpperInvariant()} {route}");
            Assert.True(op.TryGetProperty("tags", out var tags) && tags.GetArrayLength() == 1, $"Expected 1 tag on {method.ToUpperInvariant()} {route}");
        }

        var expectedTags = new[]
        {
            "Authentication and Account Setup",
            "Profile and Password",
            "Dashboards",
            "Zones",
            "Users and Customers",
            "Meters",
            "Meter Readings",
            "Bills",
            "Alerts",
            "Notifications",
            "Settings",
            "CSV Imports and Bulk Operations",
            "Analytics",
            "Reports and Downloads",
            "Audit Logs"
        };

        var documentTags = doc.RootElement.GetProperty("tags")
            .EnumerateArray()
            .Select(t => t.GetProperty("name").GetString())
            .ToHashSet(StringComparer.Ordinal);

        foreach (var tag in expectedTags)
        {
            Assert.Contains(tag, documentTags);
        }
    }

    [Fact]
    public async Task OpenApiJson_Security_Matches_Public_And_Protected_Endpoints()
    {
        await using var factory = CreateFactory("Development");
        using var client = factory.CreateClient();

        var json = await client.GetStringAsync("/openapi/v1.json");
        using var doc = JsonDocument.Parse(json);
        var paths = doc.RootElement.GetProperty("paths");

        var publicRoutes = new[]
        {
            ("/api/auth/login", "post"),
            ("/api/auth/logout", "post"),
            ("/api/auth/forgot-password", "post"),
            ("/api/auth/reset-password", "post"),
            ("/api/auth/setup-password", "post")
        };

        foreach (var (route, method) in publicRoutes)
        {
            var op = paths.GetProperty(route).GetProperty(method);
            var hasSecurity = op.TryGetProperty("security", out var sec) && sec.GetArrayLength() > 0;
            Assert.False(hasSecurity, $"Public endpoint {method.ToUpperInvariant()} {route} should not require security.");
        }

        var protectedRoutes = new[]
        {
            ("/api/auth/me", "get"),
            ("/api/auth/change-password", "post"),
            ("/api/Zones", "get"),
            ("/api/Bills/{id}/pdf", "get"),
            ("/api/Imports/customers/preview", "post"),
            ("/api/reports/zone-usage/export", "get")
        };

        foreach (var (route, method) in protectedRoutes)
        {
            var op = paths.GetProperty(route).GetProperty(method);
            Assert.True(op.TryGetProperty("security", out var sec) && sec.GetArrayLength() > 0,
                $"Protected endpoint {method.ToUpperInvariant()} {route} must require Bearer security.");
            Assert.True(op.GetProperty("responses").TryGetProperty("401", out _),
                $"Protected endpoint {method.ToUpperInvariant()} {route} must document 401.");
        }
    }

    [Fact]
    public async Task OpenApiJson_Documents_Binary_Downloads_And_Multipart_Csv_Uploads()
    {
        await using var factory = CreateFactory("Development");
        using var client = factory.CreateClient();

        var json = await client.GetStringAsync("/openapi/v1.json");
        using var doc = JsonDocument.Parse(json);
        var paths = doc.RootElement.GetProperty("paths");

        // Bill PDF
        var billPdfContent = paths.GetProperty("/api/Bills/{id}/pdf").GetProperty("get")
            .GetProperty("responses").GetProperty("200").GetProperty("content");
        Assert.True(billPdfContent.TryGetProperty("application/pdf", out var pdfMedia));
        Assert.False(billPdfContent.TryGetProperty("application/json", out _));
        Assert.Equal("binary", pdfMedia.GetProperty("schema").GetProperty("format").GetString());

        // CSV-only downloads
        foreach (var csvRoute in new[] { "/api/Imports/customers/template", "/api/Imports/meters/template", "/api/Meters/export" })
        {
            var content = paths.GetProperty(csvRoute).GetProperty("get")
                .GetProperty("responses").GetProperty("200").GetProperty("content");
            Assert.True(content.TryGetProperty("text/csv", out var csvMedia), $"Expected text/csv on {csvRoute}");
            Assert.Equal("binary", csvMedia.GetProperty("schema").GetProperty("format").GetString());
        }

        // Dual CSV/PDF exports
        foreach (var exportRoute in new[]
        {
            "/api/reports/zone-usage/export",
            "/api/reports/meter-usage/export",
            "/api/reports/zone-comparison/export",
            "/api/AuditLogs/export"
        })
        {
            var content = paths.GetProperty(exportRoute).GetProperty("get")
                .GetProperty("responses").GetProperty("200").GetProperty("content");
            Assert.True(content.TryGetProperty("text/csv", out _), $"Expected text/csv on {exportRoute}");
            Assert.True(content.TryGetProperty("application/pdf", out _), $"Expected application/pdf on {exportRoute}");
        }

        // Multipart CSV preview uploads
        foreach (var uploadRoute in new[] { "/api/Imports/customers/preview", "/api/Imports/meters/preview" })
        {
            var formSchema = paths.GetProperty(uploadRoute).GetProperty("post")
                .GetProperty("requestBody").GetProperty("content").GetProperty("multipart/form-data").GetProperty("schema");
            var fileSchema = formSchema.GetProperty("properties").GetProperty("file");
            Assert.Equal("string", fileSchema.GetProperty("type").GetString());
            Assert.Equal("binary", fileSchema.GetProperty("format").GetString());
        }
    }
}
