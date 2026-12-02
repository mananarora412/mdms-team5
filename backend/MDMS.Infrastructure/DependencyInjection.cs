using MDMS.Application.Interfaces;
using MDMS.Infrastructure.Persistence;
using MDMS.Infrastructure.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace MDMS.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddInfrastructure(this IServiceCollection services, IConfiguration configuration)
    {
        var connectionString = configuration.GetConnectionString("DefaultConnection");
        if (string.IsNullOrWhiteSpace(connectionString))
        {
            throw new InvalidOperationException(
                "Database connection string 'ConnectionStrings:DefaultConnection' is not configured. " +
                "Configure it via .NET User Secrets or the ConnectionStrings__DefaultConnection environment variable.");
        }

        services.AddDbContext<MdmsDbContext>(options =>
            options.UseNpgsql(connectionString));

        services.AddScoped<IAlertReadService, AlertReadService>();
        services.AddScoped<ICorePagedReadService, CorePagedReadService>();
        services.AddScoped<IAnalyticsReadService, AnalyticsReadService>();
        services.AddScoped<IAuditLogReadService, AuditLogReadService>();
        services.AddScoped<IBillReadService, BillReadService>();
        services.AddScoped<IBillDayReadService, BillDayReadService>();
        services.AddScoped<IDashboardReadService, DashboardReadService>();
        services.AddScoped<IEnterpriseSettingReadService, EnterpriseSettingReadService>();
        services.AddScoped<IMeterReadService, MeterReadService>();
        services.AddScoped<IMeterReadingReadService, MeterReadingReadService>();
        services.AddScoped<INotificationReadService, NotificationReadService>();
        services.AddScoped<IReportReadService, ReportReadService>();
        services.AddScoped<IUserReadService, UserReadService>();
        services.AddScoped<IZoneReadService, ZoneReadService>();
        services.AddScoped<IZoneSettingReadService, ZoneSettingReadService>();

        return services;
    }
}
