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

        services.AddDbContext<MdmsDbContext>(options =>
            options.UseSqlServer(connectionString));

        services.AddScoped<IAlertReadService, AlertReadService>();
        services.AddScoped<IAuditLogReadService, AuditLogReadService>();
        services.AddScoped<IBillReadService, BillReadService>();
        services.AddScoped<IBillDayReadService, BillDayReadService>();
        services.AddScoped<IEnterpriseSettingReadService, EnterpriseSettingReadService>();
        services.AddScoped<IMeterReadService, MeterReadService>();
        services.AddScoped<IMeterReadingReadService, MeterReadingReadService>();
        services.AddScoped<INotificationReadService, NotificationReadService>();
        services.AddScoped<IUserReadService, UserReadService>();
        services.AddScoped<IZoneReadService, ZoneReadService>();
        services.AddScoped<IZoneSettingReadService, ZoneSettingReadService>();

        return services;
    }
}
