using MDMS.Infrastructure;
using MDMS.Worker.Extensions;
using Microsoft.Extensions.Hosting;

namespace MDMS.Worker;

internal static class Program
{
    public static async Task Main(string[] args)
    {
        var builder = Host.CreateApplicationBuilder(args);

        // Shared Application + Infrastructure services (PostgreSQL, EF Core, RabbitMQ messaging, options validation).
        // Note: MDMS.Worker does not reference MDMS.API and never runs EF migrations or seeders on startup.
        builder.Services.AddInfrastructure(builder.Configuration);
        builder.Services.AddMdmsWorkerServices(builder.Configuration);

        var host = builder.Build();
        await host.RunAsync();
    }
}
