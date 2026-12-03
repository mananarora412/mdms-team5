using System.Text.Json;
using MDMS.API.Middleware;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace MDMS.Tests;

public class ExceptionHandlingMiddlewareTests
{
    [Fact]
    public async Task UnhandledException_ReturnsProblemDetails500_WithoutLeakingInternalDetails()
    {
        var services = new ServiceCollection();
        services.AddOptions();
        services.AddLogging();
        services.AddProblemDetails();
        using var provider = services.BuildServiceProvider();
        var problemDetailsService = provider.GetRequiredService<IProblemDetailsService>();

        var context = new DefaultHttpContext
        {
            RequestServices = provider,
            TraceIdentifier = "trace-test-123"
        };
        context.Request.Method = "GET";
        context.Request.Path = "/api/meters";
        context.Response.Body = new MemoryStream();

        const string secretInternalMessage = "Sensitive SQL connection detail";
        var middleware = new ExceptionHandlingMiddleware(
            _ => throw new InvalidOperationException(secretInternalMessage),
            NullLogger<ExceptionHandlingMiddleware>.Instance,
            problemDetailsService);

        await middleware.InvokeAsync(context);

        Assert.Equal(StatusCodes.Status500InternalServerError, context.Response.StatusCode);
        Assert.StartsWith("application/problem+json", context.Response.ContentType);

        context.Response.Body.Position = 0;
        using var doc = await JsonDocument.ParseAsync(context.Response.Body);
        var root = doc.RootElement;

        Assert.Equal(500, root.GetProperty("status").GetInt32());
        Assert.Equal("trace-test-123", root.GetProperty("traceId").GetString());
        Assert.DoesNotContain(secretInternalMessage, root.GetRawText(), StringComparison.OrdinalIgnoreCase);
    }
}
