using MDMS.Application.Interfaces;
using MDMS.Domain.Entities;
using MDMS.Infrastructure.Identity;
using MDMS.Infrastructure.Persistence;
using MDMS.Infrastructure.Services;
using Microsoft.AspNetCore.Identity;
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

        services.AddDataProtection();

        services
            .AddIdentityCore<User>(options =>
            {
                options.User.RequireUniqueEmail = true;
                options.Password.RequiredLength = 8;
                options.Password.RequireDigit = true;
                options.Password.RequireLowercase = true;
                options.Password.RequireUppercase = true;
                options.Password.RequireNonAlphanumeric = false;
                options.Lockout.AllowedForNewUsers = true;
                options.Lockout.MaxFailedAccessAttempts = 5;
                options.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(15);
            })
            .AddRoles<IdentityRole<int>>()
            .AddEntityFrameworkStores<MdmsDbContext>()
            .AddDefaultTokenProviders();

        services.Configure<DataProtectionTokenProviderOptions>(options =>
        {
            options.TokenLifespan = TimeSpan.FromHours(24);
        });

        services.AddSingleton(TimeProvider.System);
        services.AddScoped<IAuditWriter, AuditWriter>();
        services.AddScoped<SingleRoleAssignmentService>();
        services.AddScoped<CurrentUserService>();
        services.AddScoped<ICurrentUserService>(sp => sp.GetRequiredService<CurrentUserService>());
        services.AddScoped<IJwtTokenService, JwtTokenService>();
        services.AddScoped<IEmailService, SmtpEmailService>();
        services.AddScoped<IAccountProvisioningService, AccountProvisioningService>();
        services.AddScoped<IAuthService, AuthService>();

        services.AddScoped<IAlertReadService, AlertReadService>();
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

        services.AddScoped<IZoneWriteService, ZoneWriteService>();
        services.AddScoped<IUserWriteService, UserWriteService>();
        services.AddScoped<IMeterWriteService, MeterWriteService>();
        services.AddScoped<IProfileService, ProfileService>();
        services.AddScoped<ISettingsWriteService, SettingsWriteService>();
        services.AddScoped<INotificationOperationsService, NotificationOperationsService>();
        services.AddScoped<IAlertWriteService, AlertWriteService>();
        services.AddScoped<ICsvImportService, CsvImportService>();
        services.AddScoped<IMeterExportAndBulkService, MeterExportAndBulkService>();
        services.AddScoped<IDocumentExportService, DocumentExportService>();

        return services;
    }
}
