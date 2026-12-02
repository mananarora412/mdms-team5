# MDMS Backend

Shared ASP.NET Core Web API backend for MDMS using EF Core and **PostgreSQL (Npgsql)**.

For detailed backend architecture, PostgreSQL/EF Core conventions, owner-zone integrity rules, and verification expectations, see [docs/BACKEND.md](../docs/BACKEND.md).

## Layered Architecture

```text
backend/
├── MDMS.Domain/          # Entities and core domain relationships (no external dependencies)
├── MDMS.Application/     # Read DTOs and service/query interfaces (depends on Domain)
├── MDMS.Infrastructure/  # MdmsDbContext, Npgsql config, EF Core Migrations, MdmsDbSeeder, read services
└── MDMS.API/             # Thin REST controllers, middleware, DI, OpenAPI (depends on Application & Infrastructure)
```

- Controllers in `MDMS.API` must not reference `MdmsDbContext` or EF Core directly; they depend only on `MDMS.Application.Interfaces`.
- `MDMS.Infrastructure/Migrations/` is the authoritative mechanism for establishing and evolving the PostgreSQL schema.
- `MDMS.Infrastructure/Database/` preserves the original SQL Server scripts (`MDMS_DB.sql`, `seed_data.sql`, `README.md`) strictly for historical reference.

## Configuration

The API reads `ConnectionStrings:DefaultConnection`. Keep credentials out of source control by using .NET User Secrets or environment variables:

```bash
cd backend/MDMS.API
dotnet user-secrets init
dotnet user-secrets set "ConnectionStrings:DefaultConnection" "Host=localhost;Port=5432;Database=MDMS_DB;Username=postgres;Password=<your-password>"
```

Or via environment variable (supports SSL for managed cloud PostgreSQL such as Neon):

```powershell
$env:ConnectionStrings__DefaultConnection="Host=localhost;Port=5432;Database=MDMS_DB;Username=postgres;Password=<your-password>"
```

For production/shared environments, use a dedicated least-privilege application database user rather than the `postgres` superuser.

## Migrations & Seeding

Apply EF Core migrations to `MDMS_DB`:

```bash
dotnet ef database update --project backend/MDMS.Infrastructure/MDMS.Infrastructure.csproj --startup-project backend/MDMS.API/MDMS.API.csproj
```

Run the idempotent development seeder (non-Production only):

```bash
dotnet run --project backend/MDMS.API/MDMS.API.csproj -- --seed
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

Implemented read-only GET endpoints:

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

## Known Gaps (Tracked for Subsequent Tasks)

- Schema status: Phase 1 schema gaps (`UserNotificationPreferences`, `MeterReadings.Source`/`Notes`, and `UserStatusHistories`) are resolved in migration `20261202093442_CompletePhase1Schema`.
- Seed gaps: `MeterReadings` currently seeds 24 hourly readings for 1 sample meter only; daily/hourly coverage across all zones, comparison periods, `UserNotificationPreferences`, and `UserStatusHistories` is pending data-foundation expansion.
- API gaps: dashboard, analytics, report, and filtered/paged endpoints (plus read exposure for the newly added schema fields/tables) are tracked separately.
