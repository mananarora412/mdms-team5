# MDMS Phase 1 Backend API Conventions

Authoritative conventions for parallel Phase 1 read-API development across **Developer 1** (dashboards, analytics, historical comparisons, reports) and **Developer 2** (core entities, billing, readings, alerts, notifications, audit logs, settings).

> **Status:** Convention specification for Phase 1 (`GET`-only). Preserves all 32 existing `GET` endpoints in `backend/MDMS.API`.

---

## 1. API Design & Compatibility

### 1.1 Preserving the Existing 32 `GET` Endpoints
- **Mandatory:** All 32 existing routes and DTOs in [ReadDtos.cs](../backend/MDMS.Application/DTOs/ReadDtos.cs) must remain intact and backwards-compatible:
  - Existing parameterless list routes (`GET /api/zones`, `/api/users`, `/api/meters`, `/api/bills`, `/api/billdays`, `/api/meterreadings`, `/api/alerts`, `/api/notifications`, `/api/auditlogs`, `/api/zonesettings`, `/api/enterprisesettings`) return a bare JSON array (`IReadOnlyList<T>`).
  - Do **not** change the return shape of those existing routes to a paginated wrapper or add required query parameters to them, as that would break existing callers.
- **Compatibility note vs. Requirements Brief:** Existing controller routes use single-word lowercase names from `[Route("api/[controller]")]` (e.g., `/api/auditlogs`, `/api/zonesettings`, `/api/enterprisesettings`, `/api/meterreadings`) rather than the hyphenated examples in Section 11 of the Phase 1 brief (`/api/audit-logs`, `/api/settings/zone`). Keep the existing controller names for consistency.

### 1.2 Route Hierarchy for New Endpoints
- **Paginated / filtered table endpoints:** Add `/paged` on the existing resource controller (e.g., `GET /api/meters/paged`, `GET /api/users/paged`, `GET /api/bills/paged`, `GET /api/alerts/paged`, `GET /api/notifications/paged`, `GET /api/auditlogs/paged`, `GET /api/meterreadings/paged`, `GET /api/zones/paged`).
- **Detail / joined endpoints (when extra fields like owner name or zone name are needed):** Add `/details` or `/{id}/details` (e.g., `GET /api/meters/{id}/details`, `GET /api/bills/{id}/details`).
- **User notification preferences:** `GET /api/users/{userId}/notification-preferences` on `UsersController`.
- **Dashboards (`DashboardsController`, `[Route("api/dashboards")]`):**
  - `GET /api/dashboards/end-user?userId={id}`
  - `GET /api/dashboards/zone?zoneId={id}`
  - `GET /api/dashboards/enterprise`
- **Analytics & Reports (`AnalyticsController` `[Route("api/analytics")]`, `ReportsController` `[Route("api/reports")]`):**
  - `GET /api/analytics/consumption` (supports `scope`, `scopeId`, `timeRange`, `from`, `to`)
  - `GET /api/analytics/user-status?year={year}`
  - `GET /api/reports/zone-usage?zoneId={id}&from={date}&to={date}&meterId={id}`
  - `GET /api/reports/zone-comparison?timeRange={range}&from={date}&to={date}`

### 1.3 Query Parameter & DTO Conventions
- **Query parameter names:** Always `camelCase` (`page`, `pageSize`, `search`, `sortBy`, `sortDir`, `zoneId`, `userId`, `meterId`, `status`, `severity`, `type`, `role`, `isRead`, `from`, `to`, `timeRange`, `year`, `scope`, `scopeId`).
- **DTOs:** Immutable positional `record` types in `MDMS.Application/DTOs/`:
  - Keep existing `ReadDtos.cs` unchanged.
  - Organize new DTOs by feature: `CommonDtos.cs` (`PagedResult<T>`), `QueryDtos.cs` / `DetailDtos.cs`, `DashboardDtos.cs`, `AnalyticsDtos.cs`, `ReportDtos.cs`.
  - Naming: `<Entity>ListItemDto` (joined table rows), `<Entity>DetailDto`, `<Role>DashboardDto`, `ChartSeriesDto`, `ChartPointDto`.
- **Layer boundaries:**
  - `MDMS.API`: Thin `[ApiController]` classes injecting `I*ReadService` only. Validate query inputs, return `400`/`404`/`200`, forward `CancellationToken`. Never reference `MdmsDbContext`.
  - `MDMS.Application`: Service interfaces, DTOs, and pure query/pagination models. No EF Core dependency.
  - `MDMS.Infrastructure`: `MdmsDbContext` queries using `.AsNoTracking()`, SQL-side filtering/sorting/paging, and direct `.Select(...)` projections.

---

## 2. Search, Filtering, Sorting & Pagination

Applies to all `/paged` table endpoints.

| Parameter | Type | Default | Rules |
|---|---|---|---|
| `page` | `int` | `1` | 1-based; must be `>= 1` |
| `pageSize` | `int` | `10` | Must be `1..100` |
| `search` | `string?` | `null` | Trimmed, max 100 chars; translated to PostgreSQL `EF.Functions.ILike` |
| `sortBy` | `string?` | Endpoint default | Case-insensitive allowlist per endpoint |
| `sortDir` | `string?` | Endpoint default | `"asc"` or `"desc"` (case-insensitive) |

- **Deterministic ordering (Mandatory):** Every paginated query must append a unique primary-key tie-breaker (e.g., `.ThenBy(m => m.MeterId)`) after the primary sort column so pages never drift or duplicate rows.
- **Database-side execution (Mandatory):** `Where`, `OrderBy`, `CountAsync`, `Skip`, `Take`, and `Select` must run in PostgreSQL before materialization (`ToListAsync`). Never call `ToListAsync()` before filtering or paging.
- **Invalid parameters (Mandatory):** Return `400 Bad Request` for `page < 1`, `pageSize < 1 || pageSize > 100`, unknown `sortBy`, invalid `sortDir`, invalid enum filter values (e.g., `status=Bogus`), or `from > to`. Do not silently clamp invalid values.

### Standard `PagedResult<T>` Contract
```json
{
  "items": [
    {
      "meterId": 1,
      "meterNumber": "KA-MNG-0021",
      "ownerUserId": 2,
      "ownerName": "Ananya Shenoy",
      "zoneId": 1,
      "zoneName": "Mangalore",
      "status": "Active",
      "tariffCategory": "Domestic",
      "lastReading": 4408.52
    }
  ],
  "page": 1,
  "pageSize": 10,
  "totalCount": 60,
  "totalPages": 6,
  "hasPrevious": false,
  "hasNext": true
}
```

---

## 3. Response Contracts

| Endpoint Category | Success (`200 OK`) Shape | Empty Result Behavior |
|---|---|---|
| Single resource (`/{id}`) | Flat DTO object | `404 Not Found` (`{ "message": "<Entity> not found" }`) |
| Unpaged collection (existing + small lookups) | JSON array `[...]` | `200 OK` with `[]` |
| Paginated table (`/paged`) | `PagedResult<T>` | `200 OK` with `items: []`, `totalCount: 0`, `totalPages: 0` |
| Dashboard summary | Role-specific flat DTO + embedded summary lists | `200 OK` with `0` counts / `[]` lists (or `404` if `userId`/`zoneId` does not exist) |
| Analytics / Chart series | `ChartSeriesDto` with `points: [...]` | `200 OK` with `points: []` |

- **JSON naming:** Standard `System.Text.Json` `camelCase`.
- **Nullable values:** Return `null` for absent optional fields (e.g., `paidOn`, `notes`, `effectiveTo`). Never return `NaN` or `Infinity`.

### Representative Dashboard & Analytics Examples

**`GET /api/dashboards/end-user?userId=2`**
```json
{
  "userId": 2,
  "customerName": "Ananya Shenoy",
  "zoneId": 1,
  "zoneName": "Mangalore",
  "sourceMeterNumber": "KA-MNG-0021",
  "lastSyncedAt": "2026-11-28T23:00:00Z",
  "currentConsumptionKwh": 248.60,
  "currentBillAmount": 1615.90,
  "currentBillDueDate": "2026-11-15",
  "outstandingBalance": 1615.90,
  "lastPaymentAmount": 1492.40,
  "lastPaidOn": "2026-10-06",
  "currency": "INR"
}
```

**`GET /api/analytics/consumption?scope=user&scopeId=2&timeRange=Week`**
```json
{
  "scope": "user",
  "scopeId": 2,
  "timeRange": "Week",
  "from": "2026-11-22",
  "to": "2026-11-28",
  "unit": "kWh",
  "points": [
    {
      "label": "2026-11-22",
      "currentKwh": 16.40,
      "previousKwh": 15.10,
      "hasData": true
    }
  ]
}
```

---

## 4. Validation & Error Handling

- **`200 OK`:** Valid read request (including empty list/table results).
- **`400 Bad Request`:** Invalid query parameters, invalid enum filter, or `from > to`. Use ASP.NET Core's standard `ValidationProblemDetails` (`ControllerBase.ValidationProblem(...)`) so model-binding and manual validation errors share one JSON format.
- **`404 Not Found`:** Requested resource ID (`zoneId`, `userId`, `meterId`, `billId`, etc.) does not exist. Use `{ "message": "<Entity> not found" }` (preserving existing middleware/controller convention).
- **`500 Internal Server Error`:** Handled globally by [ExceptionHandlingMiddleware.cs](../backend/MDMS.API/Middleware/ExceptionHandlingMiddleware.cs) returning `{ "message": "An unexpected error occurred while processing the request." }` without stack traces.

---

## 5. Date, Time & Aggregation

- **Formats:**
  - `DateOnly` (`YYYY-MM-DD`) for calendar dates (`from`, `to`, `billingMonth`, `dueDate`, `paidOn`, `readingDate`, `installedDate`). Treat `DateOnly` billing fields as calendar dates without timezone conversion.
  - `DateTime` UTC ISO-8601 (`YYYY-MM-DDTHH:mm:ssZ`) for timestamps (`readingTime`, `createdAt`, `timestamp`).
- **Timezone & reporting boundaries (Finalized):**
  - Store all timestamps in **UTC** (`timestamptz` in PostgreSQL, `DateTimeKind.Utc` in C#).
  - Use **`Asia/Kolkata` (IST, UTC+05:30)** for business reporting and chart aggregation boundaries. Convert requested IST `DateOnly` range boundaries (`from 00:00:00+05:30` inclusive to `to+1 00:00:00+05:30` exclusive) to UTC before querying `timestamptz` columns.
  - **Compatibility note with existing seeded timestamps:** `MdmsDbSeeder` seeds daily `MeterReadings` at `23:59:00Z` and hourly readings at `00:00:00Z..23:00:00Z`. In `Asia/Kolkata` (`+05:30`), `23:59:00Z` corresponds to `05:29:00+05:30` on the *following* IST calendar day. Analytics/chart queries should account for this boundary shift when grouping or interpreting seeded demo series.
- **Inclusive boundaries:** `from` and `to` `DateOnly` parameters are **inclusive** on both ends.
- **Chart granularity (Finalized):**
  - **End-user Dashboard Consumption Overview `Month` view:** 4–5 weekly buckets (`Week 1` to `Week 5`), per explicit Phase 1 requirement in Section 07 of `MDMS_DOTNET_PHASE_1_REQUIREMENTS.md`.
  - **All other chart views (default):**
    - `Day`: Hourly buckets (24).
    - `Week`: Daily buckets (7).
    - `Month`: Daily buckets (e.g., Zone Admin Dashboard `Month` view and End-user Meter Data `Month` view).
    - `Year`: Monthly buckets (12).
- **Previous period comparisons:** The previous period immediately precedes the current window with the exact same day/month span.
- **Missing readings vs. zero consumption:** Include `hasData` (`bool`) or nullable `decimal?` on chart buckets where appropriate so UI charts can distinguish missing telemetry from a genuine `0.00 kWh` reading.
- **Aggregation precision, units & currency (Finalized):**
  - Perform all sums and averages using the underlying stored `decimal` precision.
  - Apply rounding (`Math.Round(value, 2, MidpointRounding.AwayFromZero)`) only to final response values, not to individual records before aggregation.
  - Consumption unit is `kWh`; currency is `INR` (from `EnterpriseSettings.Currency`).

---

## 6. Role-Specific Data Scoping (Phase 1 Preview)

- **Functional scoping (not security):** Phase 1 has no authentication or authorization. `userId` and `zoneId` parameters scope data for the role preview UI only:
  - **Enterprise:** No required scope ID; optional `zoneId` filter.
  - **Zone Admin:** Required `zoneId` parameter for zone-scoped lists, dashboards, alerts, and settings.
  - **End-user:** Required `userId` parameter for personal dashboard, bills, meters, notifications, and preferences.
- **Ownership & relationship validation:** When a scoped query combines `userId` + `meterId` (or `zoneId` + `meterId`), verify `meter.OwnerUserId == userId` (or `meter.ZoneId == zoneId`) and return `404` on mismatch.
- **Do not** add `[Authorize]`, JWT, cookies, or session checks in Phase 1.

---

## 7. Implementation Practices

- Use `.AsNoTracking()` on all EF Core read queries.
- Project directly into DTOs using `.Select(...)` before materialization.
- Pass `CancellationToken` from controller actions through to all `ToListAsync`, `FirstOrDefaultAsync`, `CountAsync`, and `AnyAsync` calls.
- Keep shared helpers minimal: a single `PagedResult<T>` record and a small `IQueryable` pagination extension (`ToPagedResultAsync`) are sufficient—do not build a generic repository or dynamic expression engine.

---

## 8. Verification & Documentation Expectations

Before merging any new read API PR:
1. `dotnet build backend/MDMS.API/MDMS.API.csproj` passes with 0 errors.
2. Verify `/openapi/v1.json` includes the new endpoints and response schemas.
3. Test `200` (populated & empty), `400` (invalid `page`/`pageSize`/`from > to`/enum), and `404` (missing ID) against live seeded PostgreSQL.
4. Confirm all 32 baseline `GET` endpoints still return `200`.
5. Document new routes, query parameters, and sample JSON in `backend/README.md` (or a linked contract section) for Razor MVC consumers.

---

## 9. Implemented Shared Pagination Infrastructure

The following shared building blocks are implemented and ready for parallel API development:

- [CommonDtos.cs](../backend/MDMS.Application/DTOs/CommonDtos.cs):
  - `PagedResult<T>(Items, Page, PageSize, TotalCount, TotalPages, HasPrevious, HasNext)` with `PagedResult<T>.Create(...)`.
  - `PagedQuery` (`Page = 1`, `PageSize = 10`, `MaxPageSize = 100`, `Search`, `SortBy`, `SortDir`, `NormalizedSearch`) with `DataAnnotations` + `IValidatableObject` validation so `[ApiController]` automatically returns `400 ValidationProblemDetails` on invalid parameters.
- [QueryableExtensions.cs](../backend/MDMS.Infrastructure/Extensions/QueryableExtensions.cs):
  - `ToPagedResultAsync<T>(this IQueryable<T> query, PagedQuery pagedQuery, CancellationToken cancellationToken = default)` (and `(page, pageSize)` overload) executing `CountAsync` and `Skip`/`Take` + `ToListAsync` in PostgreSQL.

### Concise Pagination Usage Example

```csharp
// Controller (MDMS.API)
[HttpGet("paged")]
public async Task<ActionResult<PagedResult<MeterListItemDto>>> GetPagedMeters(
    [FromQuery] PagedQuery query,
    [FromQuery] int? zoneId,
    CancellationToken cancellationToken)
    => Ok(await meterService.GetPagedAsync(query, zoneId, cancellationToken));

// Service (MDMS.Infrastructure)
var baseQuery = context.Meters
    .AsNoTracking()
    .Where(m => !zoneId.HasValue || m.ZoneId == zoneId.Value);

var ordered = baseQuery
    .OrderBy(m => m.MeterNumber)
    .ThenBy(m => m.MeterId) // deterministic tie-breaker
    .Select(m => new MeterListItemDto(...));

return await ordered.ToPagedResultAsync(query, cancellationToken);
```

### Implemented Core Query & Detail DTOs
- [QueryDtos.cs](../backend/MDMS.Application/DTOs/QueryDtos.cs) and [DetailDtos.cs](../backend/MDMS.Application/DTOs/DetailDtos.cs) implement all M4 Groups 1–3 `/paged`, `/details`, and `/notification-preferences` contracts (see [backend/README.md](../backend/README.md#core-read-apis-phase-1--m4-groups-13) for full route and parameter tables).
### Shared DTOs
- Core read contracts include `UserNotificationPreferenceDto` and `MeterReadingListItemDto` (with `Source` and `Notes`) in `MDMS.Application/DTOs/DetailDtos.cs`. `UserStatusHistoryDto` remains specific to historical user-status analytics.

---

## 10. Finalized Decisions Summary

1. **Paginated route paths:** Use `/paged` sub-routes; all 32 existing `GET` endpoints and contracts remain unchanged.
2. **Timezone & reporting boundaries:** Store timestamps in UTC; use `Asia/Kolkata` (IST) for business reporting and chart aggregation boundaries; keep `DateOnly` billing fields as calendar dates.
3. **Chart granularity:** End-user Dashboard Consumption Overview `Month` uses `Week 1`–`Week 5` (per explicit Phase 1 brief); all other `Day`/`Week`/`Month`/`Year` charts default to Hourly / Daily / Daily / Monthly.
4. **Aggregation precision:** Aggregate using full stored `decimal` precision and round (`2` decimal places) only on final response values.
