# MDMS API Contracts & Handoff Reference

**Version:** `v1` (M01-B Baseline)  
**Base URL (Local Development):** `http://localhost:5175` (HTTPS: `https://localhost:7218`)  
**OpenAPI Document (Development):** `GET /openapi/v1.json`

> [!IMPORTANT]
> **Current Security Status (Post-M02):** ASP.NET Core Identity (`User : IdentityUser<int>` mapped to `Users` with `UserId` PK and authoritative `AspNetRoles`) is integrated at the persistence and service layers. All 57 existing `GET` endpoints documented below remain **unauthenticated** until **M03–M04**, when login/JWT issuance and role/zone/customer resource scoping will be enforced.

---

## 1. Shared Contract Conventions

Derived directly from `backend/MDMS.Application/DTOs/` and `backend/MDMS.API/`:

- **Unified User Identity & Numeric Identifiers:** Each account has a single persistent `Users` record (`User : IdentityUser<int>`) with numeric `int` `UserId` as the primary key. All primary and foreign keys remain numeric (`int` for `UserId`, `ZoneId`, `MeterId`, `BillId`, `AlertId`, `NotificationId`, `ZoneSettingId`, `EnterpriseSettingId`, `PreferenceId`, `StatusHistoryId`; `long` for `ReadingId`, `LogId`, `BillDayId`). Internal Identity security fields (`PasswordHash`, `SecurityStamp`, `ConcurrencyStamp`, lockout/token fields) are never exposed in API DTOs.
- **Authoritative Role Representation:** Roles are managed authoritatively via ASP.NET Core Identity (`AspNetRoles` / `AspNetUserRoles`) with a strict single-role-per-user invariant, and projected into existing DTO `Role` string fields:
  - `EnterpriseAdmin` (organization-wide scope, subject to policy; no Add Customer)
  - `ZoneAdmin` (assigned `ZoneId` scope only)
  - `Consumer` (End-user; own `UserId` scope only)
- **Account Status Conventions:** Business lifecycle status (`Active`, `Deactivated`, `Pending`) on `User` and `UserStatusHistories` is distinct from Identity security lockout, email confirmation, and initial password setup. Existing external DTO shapes (`UserDto`, `UserListItemDto`, `UserDetailDto`, `ZoneDto`, `AuditLogListItemDto`, etc.) remain backward-compatible.
- **Date/Time & Timezone Handling:**
  - Persisted timestamps (`CreatedAt`, `UpdatedAt`, `ReadingTime`, `Timestamp`, `LastSyncedAt`) use UTC (`DateTime` / ISO-8601 `Z`).
  - Calendar date fields (`InstalledDate`, `DueDate`, `BillingMonth`, `ReadingDate`, `from`, `to`) use `DateOnly` (`YYYY-MM-DD`).
  - Date-range query bounds (`from`, `to`) are inclusive IST (`Asia/Kolkata`, UTC+05:30) calendar dates converted to UTC on the server.
- **DTO Naming & Source Files (`backend/MDMS.Application/DTOs/`):**
  - `ReadDtos.cs`: Base Phase 1 entity DTOs (`ZoneDto`, `UserDto`, `MeterDto`, `BillDto`, `BillDayDto`, `MeterReadingDto`, `AlertDto`, `NotificationDto`, `AuditLogDto`, `ZoneSettingDto`, `EnterpriseSettingDto`).
  - `CommonDtos.cs`: `PagedResult<T>`, `PagedQuery`, `ScopedReadResult<T>`.
  - `QueryDtos.cs` / `DetailDtos.cs`: Joined table row DTOs (`*ListItemDto`), detail DTOs (`*DetailDto`), and query models (`*PagedQuery`).
  - `DashboardDtos.cs`: `EnterpriseDashboardDto`, `ZoneDashboardDto`, `EndUserDashboardDto`.
  - `AnalyticsDtos.cs`: `ConsumptionAnalyticsDto`, `UserStatusAnalyticsDto`, `ChartSeriesDto`, `ChartPointDto`.
  - `ReportDtos.cs`: `ZoneUsageReportDto`, `ZoneComparisonReportDto`.
- **Pagination (`PagedQuery` & `PagedResult<T>`):**
  - Query parameters: `page` (1-based, default `1`, min `1`), `pageSize` (default `10`, range `1..100`), `search` (trimmed, max `100` chars), `sortBy` (case-insensitive endpoint allowlist), `sortDir` (`asc` or `desc`).
  - Response envelope (`PagedResult<T>`): `{ items, page, pageSize, totalCount, totalPages, hasPrevious, hasNext }`.
- **Error Handling & Status Codes:**
  - `200 OK`: Successful read returning DTO, array, or `PagedResult<T>`.
  - `400 Bad Request`: `ValidationProblemDetails` (`application/problem+json`) for invalid query parameters, out-of-range paging, invalid `sortBy`/`sortDir`, or `from > to`.
  - `401 Unauthorized` *(planned M03–M04)*: `ProblemDetails` when JWT is missing, expired, malformed, or invalid.
  - `403 Forbidden` *(planned M03–M04)*: `ProblemDetails` when authenticated user lacks role or zone/customer permission.
  - `404 Not Found`: Returned for missing resource IDs (existing Phase 1 endpoints return `{ "message": "..." }`; new Phase 2 endpoints use `ProblemDetails`).
  - `409 Conflict` *(planned M07–M09)*: `ProblemDetails` for uniqueness or concurrency conflicts.
  - `500 Internal Server Error`: `ProblemDetails` (`application/problem+json`) with `status: 500`, generic safe `title`/`detail`, `instance`, and `traceId` (never leaks stack traces or SQL details).

### Representative Examples

**Paginated Request & Response (`GET /api/meters/paged?zoneId=1&status=Active&page=1&pageSize=10&sortBy=meterNumber&sortDir=asc`):**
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
      "address": "Bejai Main Road, Mangalore",
      "status": "Active",
      "installedDate": "2025-01-15",
      "tariffCategory": "Domestic",
      "lastReading": 4408.52
    }
  ],
  "page": 1,
  "pageSize": 10,
  "totalCount": 14,
  "totalPages": 2,
  "hasPrevious": false,
  "hasNext": true
}
```

**Validation Error (`400 Bad Request` on `GET /api/meters/paged?page=0`):**
```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.1",
  "title": "One or more validation errors occurred.",
  "status": 400,
  "errors": {
    "Page": ["Page must be at least 1."]
  },
  "traceId": "00-..."
}
```

---

## 2. Existing Phase 1 Endpoint Inventory (57 `GET` Endpoints)

All endpoints below are currently **Implemented (Phase 1 Unauthenticated)**. "Intended Phase 2 Scope" indicates the target policy to be enforced in **M04**.

### Zones (`ZonesController` — `/api/zones`)
| Method & Route | Purpose | Parameters | Response DTO | Intended Phase 2 Scope |
|---|---|---|---|---|
| `GET /api/zones` | List all zones | — | `IReadOnlyList<ZoneDto>` | `EnterpriseAdmin` (all); `ZoneAdmin` (own zone) |
| `GET /api/zones/paged` | Paged/filtered zones | `page`, `pageSize`, `search`, `status`, `sortBy`, `sortDir` | `PagedResult<ZoneListItemDto>` | `EnterpriseAdmin` |
| `GET /api/zones/{id:int}` | Get zone by ID | `id` | `ZoneDto` | `EnterpriseAdmin`; `ZoneAdmin` (own zone) |
| `GET /api/zones/{id:int}/details` | Zone details with counts | `id` | `ZoneDetailDto` | `EnterpriseAdmin`; `ZoneAdmin` (own zone) |

### Users (`UsersController` — `/api/users`)
| Method & Route | Purpose | Parameters | Response DTO | Intended Phase 2 Scope |
|---|---|---|---|---|
| `GET /api/users` | List all users | — | `IReadOnlyList<UserDto>` | `EnterpriseAdmin` |
| `GET /api/users/paged` | Paged/filtered users | `zoneId`, `role`, `status`, `search`, `page`, `pageSize`, `sortBy`, `sortDir` | `PagedResult<UserListItemDto>` | `EnterpriseAdmin` (all); `ZoneAdmin` (own zone customers) |
| `GET /api/users/{id:int}` | Get user by ID | `id` | `UserDto` | `EnterpriseAdmin`; `ZoneAdmin` (own zone); `Consumer` (self) |
| `GET /api/users/{id:int}/details` | User details with zone & meter count | `id` | `UserDetailDto` | Same as above |
| `GET /api/users/{userId:int}/notification-preferences` | Get user email/SMS prefs | `userId` | `UserNotificationPreferenceDto` | Authenticated user (self) / `EnterpriseAdmin` |
| `GET /api/users/zone/{zoneId:int}` | List users in a zone | `zoneId` | `IReadOnlyList<UserDto>` | `EnterpriseAdmin`; `ZoneAdmin` (own zone) |

### Meters (`MetersController` — `/api/meters`)
| Method & Route | Purpose | Parameters | Response DTO | Intended Phase 2 Scope |
|---|---|---|---|---|
| `GET /api/meters` | List all meters | — | `IReadOnlyList<MeterDto>` | `EnterpriseAdmin` |
| `GET /api/meters/paged` | Paged/filtered meters | `zoneId`, `userId`, `status`, `search`, `page`, `pageSize`, `sortBy`, `sortDir` | `PagedResult<MeterListItemDto>` | `EnterpriseAdmin` (all); `ZoneAdmin` (own zone); `Consumer` (own) |
| `GET /api/meters/{id:int}` | Get meter by ID | `id` | `MeterDto` | Scoped by role/zone/owner |
| `GET /api/meters/{id:int}/details` | Meter details with owner & zone | `id`, `zoneId?`, `userId?` | `MeterDetailDto` | Scoped by role/zone/owner |
| `GET /api/meters/zone/{zoneId:int}` | List meters in zone | `zoneId` | `IReadOnlyList<MeterDto>` | `EnterpriseAdmin`; `ZoneAdmin` (own zone) |
| `GET /api/meters/user/{userId:int}` | List meters for user | `userId` | `IReadOnlyList<MeterDto>` | `EnterpriseAdmin`; `ZoneAdmin` (own zone); `Consumer` (self) |

### Meter Readings (`MeterReadingsController` — `/api/meterreadings`)
| Method & Route | Purpose | Parameters | Response DTO | Intended Phase 2 Scope |
|---|---|---|---|---|
| `GET /api/meterreadings` | List all readings | — | `IReadOnlyList<MeterReadingDto>` | `EnterpriseAdmin` |
| `GET /api/meterreadings/paged` | Paged/filtered readings | `meterId`, `userId`, `zoneId`, `source`, `from`, `to`, `search`, `page`, `pageSize`, `sortBy`, `sortDir` | `PagedResult<MeterReadingListItemDto>` | Scoped by role/zone/owner |
| `GET /api/meterreadings/{id:long}` | Get reading by ID | `id` | `MeterReadingDto` | Scoped by role/zone/owner |
| `GET /api/meterreadings/meter/{meterId:int}` | Readings for a meter | `meterId` | `IReadOnlyList<MeterReadingDto>` | Scoped by role/zone/owner |

### Bills & Bill Days (`BillsController` — `/api/bills`, `BillDaysController` — `/api/billdays`)
| Method & Route | Purpose | Parameters | Response DTO | Intended Phase 2 Scope |
|---|---|---|---|---|
| `GET /api/bills` | List all bills | — | `IReadOnlyList<BillDto>` | `EnterpriseAdmin` |
| `GET /api/bills/paged` | Paged/filtered bills | `userId`, `status`, `from`, `to`, `search`, `page`, `pageSize`, `sortBy`, `sortDir` | `PagedResult<BillListItemDto>` | `EnterpriseAdmin`; `ZoneAdmin` (own zone); `Consumer` (own) |
| `GET /api/bills/{id:int}` | Get bill by ID | `id` | `BillDto` | Scoped by role/zone/owner |
| `GET /api/bills/{id:int}/details` | Bill with daily breakdown | `id`, `userId?` | `BillDetailDto` | Scoped by role/zone/owner |
| `GET /api/bills/user/{userId:int}` | Bills for a user | `userId` | `IReadOnlyList<BillDto>` | `EnterpriseAdmin`; `Consumer` (self) |
| `GET /api/billdays` | List all bill days | — | `IReadOnlyList<BillDayDto>` | `EnterpriseAdmin` |
| `GET /api/billdays/paged` | Paged bill days | `billId?`, `page`, `pageSize`, `sortBy`, `sortDir` | `PagedResult<BillDayDto>` | Scoped by role/owner |
| `GET /api/billdays/{id}` | Get bill day by ID | `id` | `BillDayDto` | Scoped by role/owner |
| `GET /api/billdays/bill/{billId}` | Bill days for a bill | `billId` | `IReadOnlyList<BillDayDto>` | Scoped by role/owner |

### Alerts, Notifications & Audit Logs
| Method & Route | Purpose | Parameters | Response DTO | Intended Phase 2 Scope |
|---|---|---|---|---|
| `GET /api/alerts` | List all alerts | — | `IReadOnlyList<AlertDto>` | `EnterpriseAdmin` |
| `GET /api/alerts/paged` | Paged/filtered alerts | `zoneId`, `meterId`, `status`, `severity`, `from`, `to`, `search`, `page`, `pageSize`, `sortBy`, `sortDir` | `PagedResult<AlertListItemDto>` | `EnterpriseAdmin`; `ZoneAdmin` (own zone) |
| `GET /api/alerts/{id:int}` | Get alert by ID | `id` | `AlertDto` | `EnterpriseAdmin`; `ZoneAdmin` (own zone) |
| `GET /api/alerts/zone/{zoneId:int}` | Alerts in a zone | `zoneId` | `IReadOnlyList<AlertDto>` | `EnterpriseAdmin`; `ZoneAdmin` (own zone) |
| `GET /api/notifications` | List all notifications | — | `IReadOnlyList<NotificationDto>` | `EnterpriseAdmin` |
| `GET /api/notifications/paged` | Paged notifications | `userId`, `isRead`, `type`, `from`, `to`, `search`, `page`, `pageSize`, `sortBy`, `sortDir` | `PagedResult<NotificationListItemDto>` | Authenticated user (own) |
| `GET /api/notifications/{id:int}` | Get notification by ID | `id` | `NotificationDto` | Authenticated user (own) |
| `GET /api/notifications/user/{userId:int}` | Notifications for user | `userId` | `IReadOnlyList<NotificationDto>` | Authenticated user (self) |
| `GET /api/auditlogs` | List all audit logs | — | `IReadOnlyList<AuditLogDto>` | `EnterpriseAdmin` |
| `GET /api/auditlogs/paged` | Paged/filtered audit logs | `userId`, `status`, `action`, `from`, `to`, `search`, `page`, `pageSize`, `sortBy`, `sortDir` | `PagedResult<AuditLogListItemDto>` | `EnterpriseAdmin` |
| `GET /api/auditlogs/{id:long}` | Get audit log by ID | `id` | `AuditLogDto` | `EnterpriseAdmin` |
| `GET /api/auditlogs/user/{userId:int}` | Audit logs by user | `userId` | `IReadOnlyList<AuditLogDto>` | `EnterpriseAdmin` |

### Settings (`ZoneSettingsController`, `EnterpriseSettingsController`)
| Method & Route | Purpose | Parameters | Response DTO | Intended Phase 2 Scope |
|---|---|---|---|---|
| `GET /api/zonesettings` | List all zone settings | — | `IReadOnlyList<ZoneSettingDto>` | `EnterpriseAdmin` |
| `GET /api/zonesettings/paged` | Paged zone settings | `zoneId?`, `page`, `pageSize`, `sortBy`, `sortDir` | `PagedResult<ZoneSettingDto>` | `EnterpriseAdmin`; `ZoneAdmin` (own zone) |
| `GET /api/zonesettings/details` | All zone settings w/ names | — | `IReadOnlyList<ZoneSettingDetailDto>` | `EnterpriseAdmin` |
| `GET /api/zonesettings/{id:int}` | Get zone setting by ID | `id` | `ZoneSettingDto` | `EnterpriseAdmin`; `ZoneAdmin` (own zone) |
| `GET /api/zonesettings/zone/{zoneId:int}` | Settings for zone | `zoneId` | `ZoneSettingDto` | `EnterpriseAdmin`; `ZoneAdmin` (own zone) |
| `GET /api/zonesettings/zone/{zoneId:int}/details` | Zone settings w/ zone name | `zoneId` | `ZoneSettingDetailDto` | `EnterpriseAdmin`; `ZoneAdmin` (own zone) |
| `GET /api/enterprisesettings` | List enterprise settings | — | `IReadOnlyList<EnterpriseSettingDto>` | `EnterpriseAdmin` |
| `GET /api/enterprisesettings/paged` | Paged enterprise settings | `page`, `pageSize`, `sortBy`, `sortDir` | `PagedResult<EnterpriseSettingDto>` | `EnterpriseAdmin` |
| `GET /api/enterprisesettings/{id}` | Get enterprise setting by ID | `id` | `EnterpriseSettingDto` | `EnterpriseAdmin` |

### Dashboards, Analytics & Reports
| Method & Route | Purpose | Parameters | Response DTO | Intended Phase 2 Scope |
|---|---|---|---|---|
| `GET /api/dashboards/enterprise` | Enterprise KPIs & zone averages | — | `EnterpriseDashboardDto` | `EnterpriseAdmin` |
| `GET /api/dashboards/zone` | Zone KPIs & critical alerts | `zoneId` | `ZoneDashboardDto` | `EnterpriseAdmin`; `ZoneAdmin` (own zone) |
| `GET /api/dashboards/end-user` | Customer summary | `userId` | `EndUserDashboardDto` | `Consumer` (self) |
| `GET /api/analytics/consumption` | Consumption chart series | `scope` (`enterprise\|zone\|meter\|end-user`), `scopeId?`, `meterId?`, `timeRange?`, `granularity?`, `from?`, `to?` | `ConsumptionAnalyticsDto` | Scoped by role/zone/owner |
| `GET /api/analytics/user-status` | Active/deactivated donut | `year?` (`2000..2100`), `role?` | `UserStatusAnalyticsDto` | `EnterpriseAdmin` |
| `GET /api/reports/zone-usage` | Zone usage report | `zoneId`, `meterId?`, `timeRange?`, `from?`, `to?` | `ZoneUsageReportDto` | `EnterpriseAdmin`; `ZoneAdmin` (own zone) |
| `GET /api/reports/zone-comparison` | Cross-zone comparison | `timeRange?`, `from?`, `to?` | `ZoneComparisonReportDto` | `EnterpriseAdmin` |

---

## 3. Phase 2 Contract Handoff Process

New or updated Phase 2 endpoints (starting in **M03**) must be documented using the following template before frontend owners integrate them. Always distinguish **Existing Phase 1**, **Planned Phase 2**, and **Implemented & Verified Phase 2** status.

```markdown
### <Task ID> | <Endpoint Name>
- **Status:** Planned / Implemented & Verified (Commit/PR: `<ref>`)
- **Route:** `METHOD /api/...`
- **Auth & Scope:** Roles (`EnterpriseAdmin` | `ZoneAdmin` | `Consumer`), resource-scope rule
- **Query / Route Params:** Name, type, default, validation rules
- **Request DTO:** `<DtoName>` (`MDMS.Application/DTOs/...`)
- **Response DTO:** `<DtoName>` (`200 OK`, content type if file)
- **Status Codes & Errors:** `400`, `401`, `403`, `404`, `409` with `ProblemDetails` examples
- **Verification:** Positive & negative test coverage summary
```
