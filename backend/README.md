# MDMS Backend

Shared ASP.NET Core Web API backend for MDMS using EF Core and SQL Server.

## Layered Architecture

```text
backend/
├── MDMS.Domain/          # Entities and core domain relationships (no external dependencies)
├── MDMS.Application/     # Read DTOs and service/query interfaces (depends on Domain)
├── MDMS.Infrastructure/  # MdmsDbContext, SQL Server config, read services, SQL scripts (depends on Application & Domain)
└── MDMS.API/             # Thin REST controllers, middleware, DI, OpenAPI (depends on Application & Infrastructure)
```

- Controllers in `MDMS.API` must not reference `MdmsDbContext` or EF Core directly; they depend only on `MDMS.Application.Interfaces`.
- `MDMS.Infrastructure/Database/` preserves the supplied `MDMS_DB.sql`, `seed_data.sql`, and setup notes for Task 3 database initialization.

## Configuration

The API reads `ConnectionStrings:DefaultConnection`. Keep credentials out of source control by using .NET User Secrets or environment variables:

```bash
cd backend/MDMS.API
dotnet user-secrets set "ConnectionStrings:DefaultConnection" "Server=localhost;Database=MDMS_DB;Trusted_Connection=True;TrustServerCertificate=True;"
```

Or via environment variable:

```powershell
$env:ConnectionStrings__DefaultConnection="Server=localhost;Database=MDMS_DB;Trusted_Connection=True;TrustServerCertificate=True;"
```

## Build and Run

```bash
cd backend/MDMS.API
dotnet build
dotnet run --launch-profile http
```

- HTTP: `http://localhost:5175`
- HTTPS: `https://localhost:7218`
- OpenAPI (Development): `http://localhost:5175/openapi/v1.json`

## Existing Read API Coverage

Preserved from `references/existing-backend/MDMS.Api/`:

- `GET /api/alerts`, `GET /api/alerts/{id}`, `GET /api/alerts/zone/{zoneId}`
- `GET /api/auditlogs`, `GET /api/auditlogs/{id}`, `GET /api/auditlogs/user/{userId}`
- `GET /api/billdays`, `GET /api/billdays/{id}`, `GET /api/billdays/bill/{billId}`
- `GET /api/bills`, `GET /api/bills/{id}`, `GET /api/bills/user/{userId}`
- `GET /api/enterprisesettings`, `GET /api/enterprisesettings/{id}`
- `GET /api/meterreadings`, `GET /api/meterreadings/{id}`, `GET /api/meterreadings/meter/{meterId}`
- `GET /api/meters`, `GET /api/meters/{id}`, `GET /api/meters/zone/{zoneId}`, `GET /api/meters/user/{userId}`
- `GET /api/notifications`, `GET /api/notifications/{id}`, `GET /api/notifications/user/{userId}`
- `GET /api/users`, `GET /api/users/{id}`, `GET /api/users/zone/{zoneId}`
- `GET /api/zones`, `GET /api/zones/{id}`
- `GET /api/zonesettings`, `GET /api/zonesettings/{id}`, `GET /api/zonesettings/zone/{zoneId}`

## Known Gaps & Pending Task 3 Work

- EF Core migrations, database initialization, and runtime endpoint verification against SQL Server are pending Task 3.
- Dashboard, analytics, report, and filtered/paged endpoints are outside Task 2 scope and tracked separately.
