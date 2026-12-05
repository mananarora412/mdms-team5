using Microsoft.AspNetCore.OpenApi;
using Microsoft.OpenApi;

namespace MDMS.API.OpenApi;

internal sealed class MdmsOpenApiDocumentTransformer : IOpenApiDocumentTransformer
{
    public const string BearerSchemeId = "Bearer";

    public static readonly IReadOnlyList<OpenApiTag> OrderedTags =
    [
        new()
        {
            Name = "Authentication and Account Setup",
            Description = "JWT login, stateless logout, current session lookup, password setup/reset, and password changes."
        },
        new()
        {
            Name = "Profile and Password",
            Description = "Self-service profile retrieval, profile updates, and authenticated password changes."
        },
        new()
        {
            Name = "Dashboards",
            Description = "Role-specific dashboard summaries and enterprise zone map telemetry."
        },
        new()
        {
            Name = "Zones",
            Description = "Zone directory, details, creation, updates, deactivation impact preview, and status transitions."
        },
        new()
        {
            Name = "Users and Customers",
            Description = "User/customer management, account provisioning, status transitions, setup link resend, and notification preferences."
        },
        new()
        {
            Name = "Meters",
            Description = "Meter inventory, details, creation, updates, status transitions, and filtered CSV export."
        },
        new()
        {
            Name = "Meter Readings",
            Description = "Meter reading history and paginated/filtered reading queries."
        },
        new()
        {
            Name = "Bills",
            Description = "Customer bills, daily bill breakdowns, and bill PDF statement downloads."
        },
        new()
        {
            Name = "Alerts",
            Description = "Zone-scoped operational alerts, acknowledgement, resolution, and status transitions."
        },
        new()
        {
            Name = "Notifications",
            Description = "User notifications, unread counts, read/read-all actions, and notification preferences."
        },
        new()
        {
            Name = "Settings",
            Description = "Zone threshold/notification settings and organization-wide enterprise settings."
        },
        new()
        {
            Name = "CSV Imports and Bulk Operations",
            Description = "CSV template downloads, multipart CSV upload previews, all-or-nothing import confirmation, and bulk meter deactivation."
        },
        new()
        {
            Name = "Analytics",
            Description = "Time-series consumption analytics, user status lifecycle analytics, and meter lifecycle analytics."
        },
        new()
        {
            Name = "Reports and Downloads",
            Description = "Zone usage, meter usage, and enterprise zone comparison reports with CSV and PDF exports."
        },
        new()
        {
            Name = "Audit Logs",
            Description = "Enterprise audit trail queries and CSV/PDF audit log exports."
        }
    ];

    public Task TransformAsync(
        OpenApiDocument document,
        OpenApiDocumentTransformerContext context,
        CancellationToken cancellationToken)
    {
        document.Info = new OpenApiInfo
        {
            Title = "MDMS API",
            Version = "v1",
            Description =
                "Shared ASP.NET Core Web API for the Meter Data Management System (MDMS), consumed by both React and Razor frontends.\n\n" +
                "### Authentication & Authorization\n" +
                "- Execute `POST /api/auth/login` to obtain a JWT `accessToken`.\n" +
                "- Click **Authorize** and enter the token (Swagger UI sends `Authorization: Bearer <token>`).\n" +
                "- All business endpoints enforce default-deny authentication and database-backed role/scope checks (`EnterpriseAdmin`, `ZoneAdmin` scoped to assigned zone, `Consumer` scoped to own records).\n" +
                "- Public endpoints are limited to `POST /api/auth/login`, `POST /api/auth/logout`, `POST /api/auth/forgot-password`, `POST /api/auth/reset-password`, and `POST /api/auth/setup-password`.\n\n" +
                "### Pagination, Exports & Imports\n" +
                "- `/paged` endpoints return `PagedResult<T>` (`page=1`, `pageSize=10` up to `100`, allowlisted `sortBy`, `sortDir=asc|desc`, `search` max 100 chars).\n" +
                "- Binary exports return `application/pdf` or `text/csv` with `Content-Disposition: attachment`.\n" +
                "- CSV previews accept `multipart/form-data` (`.csv`, max 2 MB) followed by JSON `confirm` endpoints with all-or-nothing persistence."
        };

        document.Components ??= new OpenApiComponents();
        document.Components.SecuritySchemes ??= new Dictionary<string, IOpenApiSecurityScheme>();
        document.Components.SecuritySchemes[BearerSchemeId] = new OpenApiSecurityScheme
        {
            Type = SecuritySchemeType.Http,
            Scheme = "bearer",
            BearerFormat = "JWT",
            In = ParameterLocation.Header,
            Name = "Authorization",
            Description = "JWT Bearer access token returned by POST /api/auth/login or password-change endpoints."
        };

        document.Tags = new HashSet<OpenApiTag>(OrderedTags);

        return Task.CompletedTask;
    }
}
