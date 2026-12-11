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
- **PDF Generation Dependency (M13):** `MDMS.Infrastructure` uses `QuestPDF` (`2026.9.2`) configured with `LicenseType.Community` (free for open-source, non-commercial, and commercial organizations with under \$1M USD annual gross revenue; commercial organizations above that threshold require a QuestPDF commercial license).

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

### SMTP Email & Frontend URL Configuration (M08)

`SmtpEmailService` is provider-independent and uses standard `SmtpClient` configuration under `Smtp`:

| Key | Description | Example (Gmail SMTP) |
|---|---|---|
| `Smtp:Host` | SMTP server hostname (leave empty in Development to use simulated fallback) | `smtp.gmail.com` |
| `Smtp:Port` | SMTP port (`587` for STARTTLS) | `587` |
| `Smtp:UseSsl` | Enable TLS/SSL (`true` for STARTTLS on port 587) | `true` |
| `Smtp:SenderEmail` | From email address | `your-account@gmail.com` |
| `Smtp:SenderName` | Display name for outgoing emails | `MDMS` |
| `Smtp:Username` | SMTP authentication username | `your-account@gmail.com` |
| `Smtp:Password` | SMTP password or Gmail 16-character App Password | *(User Secrets / env var only)* |

Frontend link targets are configured under `FrontendUrls` in `appsettings.json`:

| Key | Default | Description |
|---|---|---|
| `FrontendUrls:ReactBaseUrl` | `http://localhost:5173` | Base origin for React setup/reset links |
| `FrontendUrls:RazorBaseUrl` | `https://localhost:7180` | Base origin for Razor setup/reset links |
| `FrontendUrls:DefaultClient` | `React` | Fallback client (`React` or `Razor`) when `clientApp` is omitted |

#### Gmail SMTP Setup & User Secrets

1. Enable 2-Step Verification on the Google account and generate a 16-character **App Password** under Google Account → Security → App passwords.
2. Store credentials in .NET User Secrets (never commit credentials to `appsettings.json`):

```powershell
cd backend/MDMS.API
dotnet user-secrets set "Smtp:Host" "smtp.gmail.com"
dotnet user-secrets set "Smtp:Port" "587"
dotnet user-secrets set "Smtp:UseSsl" "true"
dotnet user-secrets set "Smtp:SenderEmail" "your-account@gmail.com"
dotnet user-secrets set "Smtp:SenderName" "MDMS"
dotnet user-secrets set "Smtp:Username" "your-account@gmail.com"
dotnet user-secrets set "Smtp:Password" "<16-char-app-password>"
```

#### Development Fallback & Verifying Real Email Delivery

- **Development fallback:** If `Smtp:Host` or `Smtp:SenderEmail` is empty while `ASPNETCORE_ENVIRONMENT=Development`, `SmtpEmailService` returns `EmailDeliveryStatus: "SimulatedInDevelopment"` and logs only safe metadata (never raw security tokens or passwords).
- **Real delivery verification:** Configure `Smtp:*` via User Secrets above, run `MDMS.API`, provision a user via `POST /api/users` (or call `POST /api/auth/forgot-password`), verify the HTTP response reports `emailDeliveryStatus: "Sent"`, check the recipient inbox for the single-use `/reset-password/{token}?mode=setup` link, complete password setup once, and confirm replaying the same link returns `400 invalid_or_expired_token`.

## Migrations & Seeding

Apply EF Core migrations to `MDMS_DB`:

```bash
dotnet ef database update --project backend/MDMS.Infrastructure/MDMS.Infrastructure.csproj --startup-project backend/MDMS.API/MDMS.API.csproj
```

Run the idempotent development seeder (non-Production only):

```bash
dotnet run --project backend/MDMS.API/MDMS.API.csproj -- --seed
```

Verify seed counts, relationships, and integrity checks:

```bash
dotnet run --project backend/MDMS.API/MDMS.API.csproj -- --verify-seed
```

### Safe Local Database Reset (Development Only)

If your local development database was seeded with an earlier baseline and you want a clean re-seed (for example, to reconcile `Bill.TotalAmount` with `SUM(BillDays.Cost)`):

```bash
dotnet ef database drop --project backend/MDMS.Infrastructure/MDMS.Infrastructure.csproj --startup-project backend/MDMS.API/MDMS.API.csproj --force
dotnet ef database update --project backend/MDMS.Infrastructure/MDMS.Infrastructure.csproj --startup-project backend/MDMS.API/MDMS.API.csproj
dotnet run --project backend/MDMS.API/MDMS.API.csproj -- --seed
dotnet run --project backend/MDMS.API/MDMS.API.csproj -- --verify-seed
```

> Never run `database drop` against shared, staging, or production databases.

### Verified Seed Counts & Demo Identities

| Entity / Table | Verified Count | Notes |
|---|---|---|
| `Zones` | 4 | Mangalore, Udupi, Surathkal, Mulki |
| `Users` | 54 | 1 EnterpriseAdmin, 4 ZoneAdmins, 49 Consumers (including `mananarora1350@gmail.com`) |
| `Meters` | 61 | One meter per customer plus 12 additional meters |
| `Bills` / `BillDays` | 588 / approximately 17,885 | 12 months/customer (`Paid`, `Pending`, `Overdue`) |
| `MeterReadings` | 25,929 | 393 days across 61 meters + 7-day hourly series on 12 demo meters |
| `Alerts` / `Notifications` / `AuditLogs` | 24 / 20+ / 40 | Varied severities, statuses, and read/unread states |
| `ZoneSettings` / `EnterpriseSettings` | 4 / 1 | 1 per zone + 1 organization-wide |
| `UserNotificationPreferences` / `UserStatusHistories` | 53 / 61 | All users covered across 2024–2026 |

| Role | Name | Email | `UserId` | `ZoneId` |
|---|---|---|---|---|
| Enterprise Admin | Vikramaditya Kulkarni | `vikram.kulkarni@example.com` | `53` | `null` |
| Zone Admin (Mangalore) | Raghavendra Kamath | `raghavendra.kamath@example.com` | `1` | `1` |
| Zone Admin (Udupi) | Meenakshi Bhat | `meenakshi.bhat@example.com` | `14` | `2` |
| Zone Admin (Surathkal) | Prashanth Hegde | `prashanth.hegde@example.com` | `27` | `3` |
| Zone Admin (Mulki) | Deepika Alva | `deepika.alva@example.com` | `40` | `4` |
| End-user (Default Demo) | Ananya Shenoy | `ananya.shenoy@example.com` | `2` | `1` |
| End-user (Presentation) | Manan Arora | `mananarora1350@gmail.com` | assigned during seeding | `1` |

## Build and Run

```bash
cd backend/MDMS.API
dotnet build
dotnet run --launch-profile http
```

- HTTP: `http://localhost:5175`
- HTTPS: `https://localhost:7218`
- OpenAPI JSON (Development): `http://localhost:5175/openapi/v1.json`
- Swagger UI (Development): `http://localhost:5175/swagger`

## OpenAPI / Swagger UI (Development)

Interactive API documentation is served by `MDMS.API` using `Microsoft.AspNetCore.OpenApi` (`/openapi/v1.json`) and `Swashbuckle.AspNetCore.SwaggerUI` (`/swagger`).

- **Availability (Development vs. Production):** Swagger UI and `/openapi/v1.json` are enabled automatically when `ASPNETCORE_ENVIRONMENT=Development`. In non-Development environments (including Production), both are disabled by default and are only exposed if `OpenApi:Enabled` is explicitly set to `true` with approval.
- **URLs (with `--launch-profile http` or `https`):**
  - Swagger UI: `http://localhost:5175/swagger` (or `https://localhost:7218/swagger`)
  - OpenAPI v1 JSON: `http://localhost:5175/openapi/v1.json` (or `https://localhost:7218/openapi/v1.json`)
- **Logging in and authorizing with JWT:**
  1. Expand **Authentication and Account Setup** → `POST /api/auth/login` → **Try it out**.
  2. Enter a valid email/password (for seeded dev accounts, use the password configured via `Seed:DefaultPassword`) and click **Execute**.
  3. Copy the `accessToken` value from the `200 OK` response.
  4. Click **Authorize** at the top of Swagger UI, paste the token (without the `Bearer ` prefix), and click **Authorize** → **Close**.
  5. Swagger UI will now attach `Authorization: Bearer <token>` to all protected requests.
- **Finding valid resource IDs:** Use existing read endpoints (`GET /api/zones`, `GET /api/users/paged`, `GET /api/meters/paged`, `GET /api/bills/paged`, `GET /api/alerts/paged`) to discover valid `zoneId`, `userId`, `meterId`, `billId`, and `alertId` values within your role's scope.
- **Testing PDF and CSV downloads:**
  - Bill PDF: `GET /api/bills/{id}/pdf` (`application/pdf`)
  - Reports: `GET /api/reports/zone-usage/export`, `GET /api/reports/meter-usage/export`, `GET /api/reports/zone-comparison/export` (`format=pdf` or `format=csv`)
  - Audit logs & meters: `GET /api/auditlogs/export` (`format=csv` or `format=pdf`), `GET /api/meters/export` (`text/csv`)
  - Click **Execute** in Swagger UI and use the **Download file** link in the response panel.
- **Testing CSV upload, preview, and confirmation:**
  1. Download a template via `GET /api/imports/customers/template` or `GET /api/imports/meters/template`.
  2. Upload the populated `.csv` file (max 2 MB) using the file picker on `POST /api/imports/customers/preview` or `POST /api/imports/meters/preview` (`multipart/form-data`).
  3. Inspect the preview response (`canConfirm`, `rows`, `errors`) and submit the validated `rows` array to `POST /api/imports/customers/confirm` or `POST /api/imports/meters/confirm` (all-or-nothing transaction).
- **Adding documentation for future endpoints:** Keep controllers clean with standard `[ProducesResponseType]` and `[Authorize]` attributes, and add the endpoint's functional group, summary, description, and examples to `backend/MDMS.API/OpenApi/MdmsEndpointDocumentationCatalog.cs` (see `AGENTS.md` → *OpenAPI / Swagger Documentation Standards*).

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

### Core filtered and paged read APIs (Phase 1 — M4 Groups 1–3)

Existing collection and detail routes above remain unchanged for compatibility. The following additive routes support searchable, filtered tables. All `/paged` responses use `PagedResult<T>` (`items`, `page`, `pageSize`, `totalCount`, `totalPages`, `hasPrevious`, `hasNext`); defaults are `page=1`, `pageSize=10` (maximum 100). `search` is trimmed and limited to 100 characters. `sortBy` is case-insensitive and endpoint-allowlisted; `sortDir=asc|desc`. Invalid paging, sort, date range, status, severity, role, or non-positive scope IDs return `400 ValidationProblemDetails`. Queries are projected, filtered, ordered, counted, and paged in PostgreSQL.

| Route | Supported filters | Sort keys |
|---|---|---|
| `GET /api/zones/paged` | `search`, `status` | `zoneName`, `status`, `customerCount`, `meterCount` |
| `GET /api/zones/{id}/details` | — | — |
| `GET /api/users/paged` | `zoneId`, `role`, `status`, `search` | `fullName`, `email`, `role`, `status`, `meterCount`, `createdAt` |
| `GET /api/users/{id}/details` | — | — |
| `GET /api/meters/paged` | `zoneId`, `userId`, `status`, `search` | `meterNumber`, `ownerName`, `zoneName`, `status`, `installedDate`, `lastReading` |
| `GET /api/meters/{id}/details` | — | — |
| `GET /api/bills/paged` | `userId`, `status`, `from`, `to`, `search` (customer name) | `billingMonth`, `totalAmount`, `dueDate`, `status`, `customerName` |
| `GET /api/bills/{id}/details` | — | — |
| `GET /api/meterreadings/paged` | `meterId`, `userId`, `zoneId`, `source`, `from`, `to`, `search` | `readingTime`, `readingId`, `readingValue`, `consumption`, `meterNumber` |
| `GET /api/alerts/paged` | `zoneId`, `meterId`, `status`, `severity`, `ruleType`, `from`, `to`, `search` | `createdAt`, `alertId`, `severity`, `status`, `title`, `zoneName` |
| `GET /api/notifications/paged` | `userId`, `isRead`, `type`, `from`, `to`, `search` | `createdAt`, `notificationId`, `title`, `type`, `isRead` |
| `GET /api/auditlogs/paged` | `userId`, `status`, `action`, `from`, `to`, `search` | `timestamp`, `logId`, `action`, `resource`, `status`, `userName` |
| `GET /api/zonesettings/details` | — | — |
| `GET /api/zonesettings/zone/{zoneId}/details` | — | — |
| `GET /api/users/{userId}/notification-preferences` | — | — |

`from` and `to` are inclusive `YYYY-MM-DD` bounds and must be supplied in chronological order if both are present. Meter reading and audit timestamp bounds represent IST calendar dates and are converted to UTC before querying. Zone and user scoping are preview filters only; no authentication is added.

Joined list rows add zone admin/customer/meter counts; user rows add zone name and meter count; meter rows add owner and zone names; bill rows/details add customer and zone context; alert rows add zone and meter labels; audit rows add user name. Meter reading rows expose `source` and `notes`.

Example: `GET /api/meters/paged?zoneId=1&status=Active&search=Ananya&page=1&pageSize=10&sortBy=meterNumber&sortDir=asc`

```json
{
  "items": [{ "meterId": 1, "meterNumber": "KA-MNG-0021", "ownerUserId": 2, "ownerName": "Ananya Shenoy", "zoneId": 1, "zoneName": "Mangalore", "address": "...", "status": "Active", "installedDate": "2025-01-15", "tariffCategory": "Domestic", "lastReading": 4408.52 }],
  "page": 1, "pageSize": 10, "totalCount": 1, "totalPages": 1, "hasPrevious": false, "hasNext": false
}
```

`GET /api/bills/{id}/details` returns the bill, customer/zone labels, and its daily breakdown ordered by `readingDate`. Notification preferences return email/SMS flags and `updatedAt`. All operations are read-only.

### Dashboard Read APIs (Phase 1 — M4 Group 4)

All dashboard endpoints are read-only `GET` endpoints under `/api/dashboards/*`, backed by EF Core queries against PostgreSQL. All timestamp boundaries use `Asia/Kolkata` (IST, UTC+05:30), consumption is in `kWh`, currency comes from `EnterpriseSettings.Currency` (default `INR`), and final numeric values are rounded to `2` decimal places (`1` decimal place for percentage deltas).

#### 1. Enterprise Admin Dashboard

- **Route:** `GET /api/dashboards/enterprise`
- **Query parameters:** None
- **Response DTO:** `EnterpriseDashboardDto`
  - **Zone & meter counts:** `totalZones`, `activeZones`, `deactivatedZones`, `totalMeters`, `activeMeters`, `deactivatedMeters`, `pendingMeters`
  - **Critical alert counts:** `totalCriticalAlerts`, `openCriticalAlerts`, `acknowledgedCriticalAlerts`, `resolvedCriticalAlerts`, `pendingCriticalAlerts` (`Open + Acknowledged`)
  - **Consumption summary:** `networkAveragePerMeterKwh` (mean of zone averages), `hasConsumptionData`, `asOfDate` (latest IST reading date), `currentPeriodLabel`, `comparisonPeriodLabel`, `unit`, `currency`
  - **Zone-wise averages (`zoneConsumptionAverages`):** per-zone `zoneId`, `zoneName`, `status`, `meterCount`, `activeMeterCount`, `totalConsumptionKwh` (current IST month-to-latest-date), `averageConsumptionPerMeterKwh` (`totalConsumptionKwh / meterCount`), `previousAverageConsumptionPerMeterKwh` (equivalent prior-month IST day span, `null` if no prior data), `changePercent` (`null` if prior average is `null` or `0`), `hasData`
  - **Recent critical alerts (`recentCriticalAlerts`):** top 5 `Critical` alerts ordered by `CreatedAt DESC, AlertId DESC` with `alertId`, `zoneId`, `zoneName`, `meterId`, `meterNumber`, `title`, `description`, `severity`, `status`, `createdAt`

```json
{
  "totalZones": 4,
  "activeZones": 4,
  "deactivatedZones": 0,
  "totalMeters": 60,
  "activeMeters": 56,
  "deactivatedMeters": 4,
  "pendingMeters": 0,
  "totalCriticalAlerts": 6,
  "openCriticalAlerts": 2,
  "acknowledgedCriticalAlerts": 2,
  "resolvedCriticalAlerts": 2,
  "pendingCriticalAlerts": 4,
  "networkAveragePerMeterKwh": 293.30,
  "hasConsumptionData": true,
  "asOfDate": "2026-11-29",
  "currentPeriodLabel": "Nov 1 – Nov 29, 2026",
  "comparisonPeriodLabel": "Oct 1 – Oct 29, 2026",
  "unit": "kWh",
  "currency": "INR",
  "zoneConsumptionAverages": [
    {
      "zoneId": 1,
      "zoneName": "Mangalore",
      "status": "Active",
      "meterCount": 15,
      "activeMeterCount": 14,
      "totalConsumptionKwh": 4752.04,
      "averageConsumptionPerMeterKwh": 316.80,
      "previousAverageConsumptionPerMeterKwh": 321.80,
      "changePercent": -1.6,
      "hasData": true
    }
  ],
  "recentCriticalAlerts": [
    {
      "alertId": 4,
      "zoneId": 1,
      "zoneName": "Mangalore",
      "meterId": 4,
      "meterNumber": "KA-MNG-0041",
      "title": "Sustained peak load exceeded — Mangalore",
      "description": "Meter KA-MNG-0041 recorded 28.40 kWh in 24 hours, exceeding the 25.00 kWh Mangalore zone threshold.",
      "severity": "Critical",
      "status": "Acknowledged",
      "createdAt": "2026-12-01T14:42:21.517706Z"
    }
  ]
}
```

#### 2. Zone Admin Dashboard

- **Route:** `GET /api/dashboards/zone?zoneId={id}`
- **Query parameters:** `zoneId` (required, integer `>= 1`)
- **Scoping & errors:**
  - `400 Bad Request` (`ValidationProblemDetails`) if `zoneId` is missing or `<= 0`.
  - `404 Not Found` (`{ "message": "Zone not found" }`) if `zoneId` does not exist.
  - All meter, alert, and consumption metrics are scoped exclusively to `zoneId`.
- **Response DTO:** `ZoneDashboardDto`
  - **Metadata & counts:** `zoneId`, `zoneName`, `location`, `status`, `totalMeters`, `activeMeters`, `deactivatedMeters`, `pendingMeters`, `pendingAlerts` (`Open + Acknowledged`), `openAlerts`, `acknowledgedAlerts`, `resolvedAlerts`, `criticalPendingAlerts`
  - **Consumption comparison:** `currentTotalKwh` (IST month-to-latest-date), `currentAvgPerMeterKwh` (`currentTotalKwh / totalMeters`), `previousAvgPerMeterKwh` (equivalent prior-month IST day span, `null` if unavailable), `usageDeltaPercent`, `hasConsumptionData`, `isCurrentMonthPartial`, `latestReadingAt`, `latestReadingDate`, `currentPeriodLabel`, `comparisonPeriodLabel`, `unit`, `currency`
  - **Dashboard chart series:** `weeklyConsumptionSeries` (7 IST daily buckets ending on `latestReadingDate` vs prior 7 days) and `monthlyConsumptionSeries` (IST month-to-date daily buckets vs prior month corresponding day)

```json
{
  "zoneId": 1,
  "zoneName": "Mangalore",
  "location": "Mangalore, Karnataka",
  "status": "Active",
  "totalMeters": 15,
  "activeMeters": 14,
  "deactivatedMeters": 1,
  "pendingMeters": 0,
  "pendingAlerts": 4,
  "openAlerts": 2,
  "acknowledgedAlerts": 2,
  "resolvedAlerts": 2,
  "criticalPendingAlerts": 1,
  "currentTotalKwh": 4752.04,
  "currentAvgPerMeterKwh": 316.80,
  "previousAvgPerMeterKwh": 321.80,
  "usageDeltaPercent": -1.6,
  "hasConsumptionData": true,
  "isCurrentMonthPartial": true,
  "latestReadingAt": "2026-11-28T23:59:00Z",
  "latestReadingDate": "2026-11-29",
  "currentPeriodLabel": "Nov 1 – Nov 29, 2026",
  "comparisonPeriodLabel": "Oct 1 – Oct 29, 2026",
  "unit": "kWh",
  "currency": "INR",
  "weeklyConsumptionSeries": [
    { "label": "Nov 23", "date": "2026-11-23", "currentKwh": 153.83, "previousKwh": 166.50, "hasData": true }
  ],
  "monthlyConsumptionSeries": [
    { "label": "Nov 1", "date": "2026-11-01", "currentKwh": 153.00, "previousKwh": 158.00, "hasData": true }
  ]
}
```

#### 3. End-user Dashboard

- **Route:** `GET /api/dashboards/end-user?userId={id}`
- **Query parameters:** `userId` (required, integer `>= 1`)
- **Scoping & errors:**
  - `400 Bad Request` (`ValidationProblemDetails`) if `userId` is missing or `<= 0`.
  - `404 Not Found` (`{ "message": "Consumer not found" }`) if `userId` does not exist or is not a `Consumer`.
  - All meters, readings, and bills are scoped to `OwnerUserId == userId` / `Bill.UserId == userId`.
- **Response DTO:** `EndUserDashboardDto`
  - **Identity & sync:** `userId`, `customerName`, `zoneId`, `zoneName`, `meterCount`, `activeMeterCount`, `sourceMeterId`, `sourceMeterNumber` (meter with latest reading), `lastSyncedAt` (UTC), `lastReadingSource`, `latestReadingDate` (IST)
  - **Consumption:** `currentConsumptionKwh` (current IST month-to-latest-date sum across all owned meters), `latestDayConsumptionKwh` (latest IST day sum across all owned meters), `hasConsumptionData`, `unit`
  - **Billing & payments:** `currentBillId`, `currentBillingMonth`, `currentBillAmount`, `currentBillDueDate`, `currentBillStatus` (latest bill by `BillingMonth DESC`), `outstandingBalance` (sum of `Status != 'Paid'`), `unpaidBillCount`, `lastPaymentAmount`, `lastPaidOn` (latest `Paid` bill by `PaidOn DESC`), `currency`
  - **Owned meters (`meters`):** list of `EndUserDashboardMeterDto` (`meterId`, `meterNumber`, `status`, `tariffCategory`, `lastReading`, `lastSyncedAt`, `lastReadingSource`)

```json
{
  "userId": 2,
  "customerName": "Ananya Shenoy",
  "zoneId": 1,
  "zoneName": "Mangalore",
  "meterCount": 2,
  "activeMeterCount": 2,
  "sourceMeterId": 1,
  "sourceMeterNumber": "KA-MNG-0021",
  "lastSyncedAt": "2026-11-28T23:00:00Z",
  "lastReadingSource": "SmartMeter",
  "latestReadingDate": "2026-11-29",
  "currentConsumptionKwh": 576.86,
  "latestDayConsumptionKwh": 5.99,
  "hasConsumptionData": true,
  "currentBillId": 12,
  "currentBillingMonth": "2026-10-01",
  "currentBillAmount": 2015.00,
  "currentBillDueDate": "2026-11-15",
  "currentBillStatus": "Pending",
  "outstandingBalance": 9040.85,
  "unpaidBillCount": 5,
  "lastPaymentAmount": 1881.75,
  "lastPaidOn": "2026-10-06",
  "unit": "kWh",
  "currency": "INR",
  "meters": [
    {
      "meterId": 1,
      "meterNumber": "KA-MNG-0021",
      "status": "Active",
      "tariffCategory": "Domestic",
      "lastReading": 4408.52,
      "lastSyncedAt": "2026-11-28T23:00:00Z",
      "lastReadingSource": "SmartMeter"
    }
  ]
}
```

#### Known Limitations & Notes

- Because `MdmsDbSeeder` stores daily `MeterReadings` at `23:59:00Z`, converting to `Asia/Kolkata` (`+05:30`) places `2026-11-28T23:59:00Z` on IST calendar date `2026-11-29`. All dashboard period boundaries consistently use IST so current and prior month spans remain aligned.
- End-user `Consumption overview` (`Day`/`Week`/`Month`/`Year`) chart series are served by `GET /api/analytics/consumption` below.

### Analytics & Report Read APIs (Phase 1 — M4 Group 5)

All analytics and report endpoints are read-only `GET` endpoints under `/api/analytics/*` and `/api/reports/*`, following the shared conventions in [docs/API_CONVENTIONS.md](../docs/API_CONVENTIONS.md) (`Asia/Kolkata` IST boundaries, `kWh` units, final 2-decimal rounding, `PagedResult<T>`, and `ValidationProblemDetails`).

#### 1. Consumption Analytics — `GET /api/analytics/consumption`

- **Query parameters:**
  - `scope` (required): `user`, `zone`, `meter`, or `enterprise` (case-insensitive).
  - `scopeId` (required for `user`, `zone`, `meter`; ignored for `enterprise`): positive integer (`>= 1`).
  - `meterId` (optional): positive integer (`>= 1`). Validated for ownership (`OwnerUserId == scopeId` for `user`, `ZoneId == scopeId` for `zone`).
  - `timeRange` (optional, default `Week`): `Day`, `Week`, `Month`, or `Year`.
  - `granularity` (optional): `hourly`, `daily`, `weekly`, or `monthly`. Defaults: `Day` -> `hourly` (24), `Week` -> `daily` (7), `Month` -> `weekly` (`Week 1`–`Week 5`) for `scope=user` without `meterId` and `daily` otherwise, `Year` -> `monthly` (12).
  - `from`, `to` (optional `DateOnly` `YYYY-MM-DD`, inclusive): must be provided together with `from <= to`. When omitted, windows anchor to the latest `ReadingTime` in the requested scope.
- **Response DTO:** `ChartSeriesDto` (`scope`, `scopeId`, `meterId`, `timeRange`, `granularity`, `from`, `to`, `previousFrom`, `previousTo`, `unit`, `totalCurrentKwh`, `totalPreviousKwh`, `averagePerBucketKwh`, `changePercent`, `peakLabel`, `peakKwh`, `hasData`, `points` of `ChartPointDto`).
- **Errors:** `400 ValidationProblemDetails` on invalid parameters or `from > to`; `404` `{ "message": "Requested scope resource not found" }` if user/zone/meter does not exist or fails ownership/zone validation.

```json
{
  "scope": "user",
  "scopeId": 2,
  "meterId": null,
  "timeRange": "Month",
  "granularity": "weekly",
  "from": "2026-11-01",
  "to": "2026-11-29",
  "previousFrom": "2026-10-01",
  "previousTo": "2026-10-29",
  "unit": "kWh",
  "totalCurrentKwh": 576.86,
  "totalPreviousKwh": 565.10,
  "averagePerBucketKwh": 115.37,
  "changePercent": 2.1,
  "peakLabel": "Week 1",
  "peakKwh": 141.70,
  "hasData": true,
  "points": [
    { "label": "Week 1", "periodStart": "2026-11-01", "periodEnd": "2026-11-07", "currentKwh": 141.70, "previousKwh": 140.40, "hasData": true }
  ]
}
```

#### 2. Historical User Status Analytics — `GET /api/analytics/user-status`

- **Query parameters:**
  - `year` (optional, integer `2000..2100`, defaults to current UTC year).
  - `role` (optional): `EnterpriseAdmin`, `ZoneAdmin`, or `Consumer`.
- **Calculation:** Queries `UserStatusHistories` overlapping `[year-01-01 00:00 IST, (year+1)-01-01 00:00 IST)` and takes each user's latest effective status within that year.
- **Response DTO:** `UserStatusAnalyticsDto` (`year`, `roleFilter`, `totalUsers`, `activeUsers`, `deactivatedUsers`, `pendingUsers`, `hasData`, `availableYears`, `breakdown`).

```json
{
  "year": 2026,
  "roleFilter": null,
  "totalUsers": 53,
  "activeUsers": 50,
  "deactivatedUsers": 2,
  "pendingUsers": 1,
  "hasData": true,
  "availableYears": [2024, 2025, 2026],
  "breakdown": [
    { "status": "Active", "count": 50, "percentage": 94.3 },
    { "status": "Deactivated", "count": 2, "percentage": 3.8 },
    { "status": "Pending", "count": 1, "percentage": 1.9 }
  ]
}
```

#### 3. Zone Usage Report — `GET /api/reports/zone-usage`

- **Query parameters:**
  - `zoneId` (required, integer `>= 1`).
  - `from`, `to` (optional `DateOnly` `YYYY-MM-DD`, inclusive; must be provided together with `from <= to`; defaults to IST month-to-latest-reading-date).
  - `meterId` (optional, integer `>= 1`, must belong to `zoneId`).
  - `userId` (optional, integer `>= 1`, must be a `Consumer` in `zoneId`).
  - Pagination/search/sort (`PagedQuery`): `page` (`1`), `pageSize` (`10`, max `100`), `search` (matches `MeterNumber` or `OwnerName` via `ILike`), `sortDir` (`asc`/`desc`), `sortBy` (`meterNumber`, `ownerName`, `status`, `tariffCategory`, `totalConsumptionKwh`, `averageDailyKwh`, `readingCount`, `lastReadingAt`).
- **Response DTO:** `ZoneUsageReportDto` (`zoneId`, `zoneName`, `from`, `to`, `meterId`, `userId`, `unit`, `totalConsumptionKwh`, `averageDailyConsumptionKwh`, `meterCount`, `activeMeterCount`, `readingCount`, `hasData`, `trendSeries`, `meterSummaries` as `PagedResult<ZoneUsageReportRowDto>`).
- **Errors:** `400` on invalid dates/paging/sortBy; `404` `{ "message": "Zone or scoped resource not found" }` if zone/meter/user is missing, outside `zoneId`, or `meterId` does not belong to `userId`.

```json
{
  "zoneId": 1,
  "zoneName": "Mangalore",
  "from": "2026-11-01",
  "to": "2026-11-29",
  "meterId": null,
  "userId": null,
  "unit": "kWh",
  "totalConsumptionKwh": 4752.04,
  "averageDailyConsumptionKwh": 163.86,
  "meterCount": 15,
  "activeMeterCount": 14,
  "readingCount": 506,
  "hasData": true,
  "trendSeries": [
    { "label": "Nov 1", "periodStart": "2026-11-01", "periodEnd": "2026-11-01", "currentKwh": 153.00, "previousKwh": 158.00, "hasData": true }
  ],
  "meterSummaries": {
    "items": [
      {
        "meterId": 8,
        "meterNumber": "KA-MNG-0081",
        "ownerUserId": 7,
        "ownerName": "Nikhil Kamath",
        "status": "Active",
        "tariffCategory": "Commercial",
        "totalConsumptionKwh": 400.10,
        "averageDailyKwh": 13.80,
        "readingCount": 29,
        "lastReadingAt": "2026-11-28T23:59:00Z",
        "lastReadingValue": 5762.80
      }
    ],
    "page": 1,
    "pageSize": 5,
    "totalCount": 15,
    "totalPages": 3,
    "hasPrevious": false,
    "hasNext": true
  }
}
```

#### 4. Enterprise Zone Comparison Report — `GET /api/reports/zone-comparison`

- **Query parameters:**
  - `timeRange` (optional, default `Month`): `Week`, `Month`, or `Year`.
  - `from`, `to` (optional `DateOnly` `YYYY-MM-DD`, inclusive; overrides `timeRange` window when both are provided).
- **Response DTO:** `ZoneComparisonReportDto` (`timeRange`, `from`, `to`, `previousFrom`, `previousTo`, `unit`, `totalCurrentKwh`, `totalPreviousKwh`, `networkAveragePerMeterKwh`, `hasData`, `zones` of `ZoneComparisonItemDto`).
- **Errors:** `400 ValidationProblemDetails` on invalid `timeRange`, single-sided `from`/`to`, or `from > to`.

```json
{
  "timeRange": "Month",
  "from": "2026-11-01",
  "to": "2026-11-29",
  "previousFrom": "2026-10-01",
  "previousTo": "2026-10-29",
  "unit": "kWh",
  "totalCurrentKwh": 17597.84,
  "totalPreviousKwh": 17697.00,
  "networkAveragePerMeterKwh": 293.30,
  "hasData": true,
  "zones": [
    {
      "zoneId": 1,
      "zoneName": "Mangalore",
      "status": "Active",
      "meterCount": 15,
      "activeMeterCount": 14,
      "currentTotalKwh": 4752.04,
      "previousTotalKwh": 4827.00,
      "currentAvgPerMeterKwh": 316.80,
      "previousAvgPerMeterKwh": 321.80,
      "changePercent": -1.6,
      "hasData": true
    }
  ]
}
```

#### Historical Data Limitations

- Seeded `MeterReadings` span `2025-11-01` through `2026-11-28` UTC (`2026-11-29` IST), with hourly readings on 12 demo meters for `2026-11-22`–`2026-11-28`. Requests outside seeded ranges return `hasData: false` and `0.00` bucket values rather than fabricated data.
- `UserStatusHistories` cover `2024–2026`; querying earlier years returns `totalUsers: 0` and `hasData: false`.

## Known Gaps (Tracked for Subsequent Tasks)

- Schema status: Phase 1 schema gaps (`UserNotificationPreferences`, `MeterReadings.Source`/`Notes`, and `UserStatusHistories`) are resolved in migration `20261202093442_CompletePhase1Schema`.
- Seed status: Phase 1 seed coverage is implemented and idempotent via `--seed` (and verifiable via `--verify-seed`). Databases seeded prior to this update retain earlier `Bill.TotalAmount` values until reset locally via the safe local reset procedure above.
- API status: Phase 1 read APIs for core entities (`M4 Groups 1–3`), dashboards (`M4 Group 4`), and analytics/reports (`M4 Group 5`) are implemented and verified against PostgreSQL. Phase 2 write operations (`POST`/`PUT`/`PATCH`/`DELETE`) and authentication/authorization remain out of scope for Phase 1.

---

## Core Read APIs (Phase 1 — M4 Groups 1–3)

All 32 baseline `GET` endpoints above remain unchanged for backward compatibility. The new `/paged`, `/details`, and preference endpoints below follow [docs/API_CONVENTIONS.md](../docs/API_CONVENTIONS.md).

### Shared Pagination & Error Rules (`/paged` endpoints)

- **Query defaults & bounds:** `page=1` (`>= 1`), `pageSize=10` (`1..100`), `search` (trimmed, max 100 chars, case-insensitive PostgreSQL `ILIKE`), `sortBy` (case-insensitive allowlist per endpoint), `sortDir` (`asc` or `desc`).
- **Response wrapper (`PagedResult<T>`):** `{ "items": [...], "page": 1, "pageSize": 10, "totalCount": 60, "totalPages": 6, "hasPrevious": false, "hasNext": true }`.
- **Errors:**
  - `400 Bad Request` (`ValidationProblemDetails`): invalid `page`, `pageSize`, `sortBy`, `sortDir`, enum filter (`status`, `role`, `severity`), non-positive IDs, or `from > to`.
  - `404 Not Found` (`{ "message": "<Entity> not found" }`): missing `id`, `zoneId`, `userId`, `meterId`, or scope mismatch (e.g. `meterId` does not belong to `userId`/`zoneId`).

### Group 1 — Zones, Users, and Meters

| Method & Route | Query Parameters | Sortable `sortBy` (default) | Response DTO |
|---|---|---|---|
| `GET /api/zones/paged` | `page`, `pageSize`, `search`, `status` (`Active`, `Deactivated`), `sortBy`, `sortDir` (`asc`) | `zoneId` (default), `zoneName`, `location`, `status`, `meterCount`, `customerCount`, `createdAt` | `PagedResult<ZoneListItemDto>` |
| `GET /api/zones/{id}/details` | — | — | `ZoneDetailDto` |
| `GET /api/users/paged` | `page`, `pageSize`, `search`, `zoneId`, `role` (`EnterpriseAdmin`, `ZoneAdmin`, `Consumer`), `status` (`Active`, `Deactivated`, `Pending`), `sortBy`, `sortDir` (`asc`) | `userId` (default), `fullName`, `email`, `role`, `status`, `zoneName`, `meterCount`, `createdAt` | `PagedResult<UserListItemDto>` |
| `GET /api/users/{id}/details` | — | — | `UserDetailDto` (includes `meters: MeterListItemDto[]`) |
| `GET /api/meters/paged` | `page`, `pageSize`, `search`, `zoneId`, `userId`, `status` (`Active`, `Deactivated`, `Pending`), `tariffCategory`, `sortBy`, `sortDir` (`asc`) | `meterId` (default), `meterNumber`, `ownerName`, `zoneName`, `status`, `tariffCategory`, `lastReading`, `installedDate` | `PagedResult<MeterListItemDto>` |
| `GET /api/meters/{id}/details` | Optional scope: `zoneId`, `userId` | — | `MeterDetailDto` |

**Sample `GET /api/zones/1/details`:**
```json
{
  "zoneId": 1,
  "zoneName": "Mangalore",
  "location": "Mangalore, Karnataka",
  "pincode": "575001",
  "description": "Coastal grid zone",
  "status": "Active",
  "createdAt": "2026-12-01T14:42:21Z",
  "adminUserId": 1,
  "adminName": "Raghavendra Kamath",
  "adminEmail": "raghavendra.kamath@example.com",
  "meterCount": 15,
  "activeMeterCount": 14,
  "deactivatedMeterCount": 1,
  "pendingMeterCount": 0,
  "customerCount": 12
}
```

### Group 2 — Bills, BillDays, and MeterReadings

| Method & Route | Query Parameters | Sortable `sortBy` (default) | Response DTO |
|---|---|---|---|
| `GET /api/bills/paged` | `page`, `pageSize`, `search`, `userId`, `zoneId`, `status` (`Paid`, `Pending`, `Overdue`), `from`, `to` (`DateOnly` `YYYY-MM-DD` on `billingMonth`), `sortBy`, `sortDir` (`desc`) | `billingMonth` (default, latest-first), `billId`, `totalAmount`, `dueDate`, `status`, `paidOn`, `customerName` | `PagedResult<BillListItemDto>` |
| `GET /api/bills/{id}/details` | Optional scope: `userId`, `zoneId` | — | `BillDetailDto` (includes `currency`, `meterNumbers`, `billDays`) |
| `GET /api/billdays/paged` | `page`, `pageSize`, `billId`, `from`, `to` (`DateOnly` `YYYY-MM-DD` on `readingDate`), `sortBy`, `sortDir` (`asc`) | `readingDate` (default), `billDayId`, `consumption`, `cost` | `PagedResult<BillDayDto>` |
| `GET /api/meterreadings/paged` | `page`, `pageSize`, `search`, `meterId`, `userId`, `zoneId`, `source`, `from`, `to` (`DateOnly` IST boundaries), `sortBy`, `sortDir` (`desc`) | `readingTime` (default), `readingId`, `readingValue`, `consumption`, `meterNumber` | `PagedResult<MeterReadingListItemDto>` (includes `source`, `notes`) |

**Sample `GET /api/bills/12/details?userId=2`:**
```json
{
  "billId": 12,
  "userId": 2,
  "customerName": "Ananya Shenoy",
  "customerEmail": "ananya.shenoy@example.com",
  "customerPhone": "+91-98450-10002",
  "zoneId": 1,
  "zoneName": "Mangalore",
  "billingMonth": "2026-11-01",
  "totalAmount": 1615.90,
  "dueDate": "2026-11-15",
  "status": "Pending",
  "paidOn": null,
  "createdAt": "2026-12-01T14:42:21Z",
  "totalConsumptionKwh": 248.60,
  "currency": "INR",
  "meterNumbers": ["KA-MNG-0021", "KA-MNG-0022"],
  "billDays": [
    {
      "billDayId": 337,
      "billId": 12,
      "readingDate": "2026-11-01",
      "meterReading": 4168.12,
      "consumption": 8.20,
      "cost": 53.30
    }
  ]
}
```

### Group 3 — Alerts, Notifications, Audit Logs, Zone Settings, and Preferences

| Method & Route | Query Parameters | Sortable `sortBy` (default) | Response DTO |
|---|---|---|---|
| `GET /api/alerts/paged` | `page`, `pageSize`, `search`, `zoneId`, `meterId`, `severity` (`Critical`, `Warning`, `Info`), `ruleType` (`HighConsumption`, `LowConsumption`, `AbnormalFrequency`, `InactiveMeter`, `Manual`), `status` (`Open`, `Acknowledged`, `Resolved`), `from`, `to` (`DateOnly` IST), `sortBy`, `sortDir` (`desc`) | `createdAt` (default), `alertId`, `severity`, `status`, `title`, `zoneName` | `PagedResult<AlertListItemDto>` |
| `GET /api/notifications/paged` | `page`, `pageSize`, `search`, `userId`, `type`, `isRead` (`bool`), `from`, `to` (`DateOnly` IST), `sortBy`, `sortDir` (`desc`) | `createdAt` (default), `notificationId`, `title`, `type`, `isRead` | `PagedResult<NotificationListItemDto>` |
| `GET /api/auditlogs/paged` | `page`, `pageSize`, `search`, `userId`, `status`, `action`, `from`, `to` (`DateOnly` IST), `sortBy`, `sortDir` (`desc`) | `timestamp` (default), `logId`, `action`, `resource`, `status`, `userName` | `PagedResult<AuditLogListItemDto>` |
| `GET /api/zonesettings/paged` | `page`, `pageSize`, `zoneId`, `sortBy`, `sortDir` (`asc`) | `zoneId` (default), `settingId`, `highConsumptionThreshold` | `PagedResult<ZoneSettingDto>` |
| `GET /api/zonesettings/details` | — | — | `IReadOnlyList<ZoneSettingDetailDto>` |
| `GET /api/zonesettings/zone/{zoneId}/details` | — | — | `ZoneSettingDetailDto` |
| `GET /api/enterprisesettings/paged` | `page`, `pageSize`, `sortBy`, `sortDir` (`asc`) | `settingId` (default), `currency`, `timeZone` | `PagedResult<EnterpriseSettingDto>` |
| `GET /api/users/{userId}/notification-preferences` | — | — | `UserNotificationPreferenceDto` |

> **JSON naming note (`smsNotifications` vs `smsnotifications`):** Existing baseline `GET /api/zonesettings*` and `GET /api/enterprisesettings*` endpoints retain `smsnotifications` for backward compatibility. New contracts (`ZoneSettingDetailDto` and `UserNotificationPreferenceDto`) use standard camelCase `smsNotifications`.

---

## RabbitMQ & `MDMS.Worker` Setup (M03)

### Local Development Configuration

Both `MDMS.API` and `MDMS.Worker` share the `ConnectionStrings:DefaultConnection`, `RabbitMq`, and `Worker` configuration sections:

- **RabbitMQ (`RabbitMq__*`):**
  - `HostName`: `localhost` (in Docker Compose, set `RabbitMq__HostName=rabbitmq` or the Compose service name)
  - `Port`: `5672`
  - `VirtualHost`: `/`
  - `UserName`: `guest`
  - `Password`: *(User Secrets or `RabbitMq__Password` environment variable; `guest` for local Docker RabbitMQ)*
  - `ExchangeName`: `mdms.commands` (Direct, durable)
  - `QueueName`: `mdms.meter-commands` (durable)
  - `RoutingKey`: `meter.command`
  - `PrefetchCount`: `10`
  - `AutomaticRecoveryEnabled`: `true`, `NetworkRecoveryIntervalSeconds`: `10`, `ConnectionTimeoutSeconds`: `15`, `PublishTimeoutSeconds`: `10`, `ConnectRetryAttempts`: `5`, `ConnectRetryBaseDelayMs`: `500`
- **Worker (`Worker__*`):**
  - `EnableCommandConsumer`: `false` in `appsettings.json` (production/default), `true` in `appsettings.Development.json` (enabled for local M04 testing)
  - `EnableCommandRecovery`: `true`, `MaxCommandAttempts`: `3`, `StaleClaimTimeoutSeconds`: `120`, `StaleQueuedThresholdSeconds`: `60`, `PendingPublishGraceSeconds`: `5`, `PendingPublishRecoveryIntervalSeconds`: `30`, `RecoveryBatchSize`: `50`, `CommandRetryDelayMs`: `500`, `CommandExecutionTimeoutSeconds`: `30`, `ShutdownTimeoutSeconds`: `30`
- **BulkCommands (`BulkCommands__*`):**
  - `MaxBatchSize`: `200`, `SimulatedPingLatencyMinMs`: `15`, `SimulatedPingLatencyMaxMs`: `85`, `SimulatedUnreachableMeterIds`: `[]`
- **Simulator (`Simulator__*` — M05):**
  - `Enabled`: `false` in `appsettings.json`, `true` in `appsettings.Development.json` (set `Simulator__Enabled=true` in Docker Compose when live simulation is desired; run **only one** simulator-enabled Worker instance in the current deployment architecture)
  - `IntervalSeconds`: `20` (valid range `10–30`), `MaxMetersPerCycle`: `10` (`1–100`), `BatchSize`: `10` (`1–100`), `MeterSelectionStrategy`: `RoundRobin` (default throughput: up to `30` readings/min, `1,800`/hour, `43,200`/day; ~`41,040`/day with 5% gaps)
  - `EnableSpikes`: `true`, `EnableGaps`: `true`, `RandomVariationPercent`: `0.15`, `SpikeProbability`: `0.03`, `SpikeMultiplierMin`: `2.5`, `SpikeMultiplierMax`: `4.0`, `GapProbability`: `0.05`, `MaxElapsedGapSeconds`: `300`, `MaxConcurrency`: `4`
- **BillingScheduler (`BillingScheduler__*` — M06.3):**
  - `Enabled`: `false` in `appsettings.json` (set `BillingScheduler__Enabled=true` when scheduled monthly generation & overdue processing should run)
  - `CheckIntervalMinutes`: `60` (`1–1440`), `EnableMonthlyGeneration`: `true`, `EnableMissedScheduleCatchUp`: `true` (bounded catch-up for the latest eligible completed month only)
  - `EnableOverdueProcessing`: `true`, `OverdueCheckIntervalMinutes`: `60` (`1–1440`), `GenerationBatchSize`: `50` (`1–500`), `OverdueBatchSize`: `100` (`1–1000`), `OperationTimeoutSeconds`: `120` (`5–3600`)

### Local Worker Startup & Integration Test Commands

```powershell
# Configure local Worker secrets (never commit secrets)
cd backend/MDMS.Worker
dotnet user-secrets set "ConnectionStrings:DefaultConnection" "Host=localhost;Port=5432;Database=MDMS_DB;Username=postgres;Password=<your-password>"
dotnet user-secrets set "RabbitMq:Password" "guest"

# Build & run Worker (runs M04 command consumer + recovery + M05 reading simulator in Development)
dotnet build backend/MDMS.Worker/MDMS.Worker.csproj
dotnet run --project backend/MDMS.Worker/MDMS.Worker.csproj

# Run M03 unit and live RabbitMQ integration tests
dotnet test backend/MDMS.Tests/MDMS.Tests.csproj --filter "FullyQualifiedName~M03RabbitMq"

# Run M04 bulk meter command unit, reliability, and E2E integration tests
dotnet test backend/MDMS.Tests/MDMS.Tests.csproj --filter "FullyQualifiedName~M04BulkCommandsTests"

# Run M05 reading ingestion, simulator, and analytics tests
dotnet test backend/MDMS.Tests/MDMS.Tests.csproj --filter "FullyQualifiedName~M05ReadingSimulatorAndIngestionTests"

# Run M06 tariff, aggregation, bill generation, scheduled billing, and overdue tests
dotnet test backend/MDMS.Tests/MDMS.Tests.csproj --filter "FullyQualifiedName~M06"
```

### A03 Docker Handoff Notes

- **Worker project:** `backend/MDMS.Worker/MDMS.Worker.csproj` (`net10.0`, references `MDMS.Application` and `MDMS.Infrastructure`, no `MDMS.API` reference).
- **Publish / Entrypoint:** `dotnet publish backend/MDMS.Worker/MDMS.Worker.csproj -c Release -o /app/publish` → `dotnet MDMS.Worker.dll`.
- **RabbitMQ client / broker:** `RabbitMQ.Client` `7.3.0`, verified against `rabbitmq:4-management` (AMQP `5672`).
- **Required container env vars:** `ConnectionStrings__DefaultConnection` (using Compose PostgreSQL service hostname), `RabbitMq__HostName` (Compose RabbitMQ service hostname, not `localhost`), `RabbitMq__UserName`, `RabbitMq__Password`, `Worker__EnableCommandConsumer=true`, `Worker__EnableCommandRecovery=true`, and optional `BillingScheduler__Enabled=true` (plus `BillingScheduler__EnableMonthlyGeneration`, `BillingScheduler__EnableMissedScheduleCatchUp`, `BillingScheduler__EnableOverdueProcessing`).
- **Startup & shutdown behavior:** Worker does not run EF migrations/seeds on startup, tolerates transient broker startup delays via bounded retry, runs `CommandRecoveryHostedService` alongside `MeterCommandConsumerHostedService`, and drains in-flight deliveries gracefully on `SIGTERM` within `Worker:ShutdownTimeoutSeconds`.
