# MDMS API Contracts & Handoff Reference

**Version:** `v1` (M03 Auth Foundation + Phase 1 Reads)  
**Base URL (Local Development):** `http://localhost:5175` (HTTPS: `https://localhost:7218`)  
**OpenAPI Document (Development):** `GET /openapi/v1.json`

> [!IMPORTANT]
> **Current Security Status (Post-M03):** ASP.NET Core Identity (`User : IdentityUser<int>` mapped to `Users` with `UserId` PK and authoritative `AspNetRoles`), JWT Bearer authentication, `POST /api/auth/login`, `GET /api/auth/me`, and `POST /api/auth/logout` are **Implemented & Verified**. All 57 existing Phase 1 `GET` endpoints documented in §2 remain **unauthenticated** until **M04** (global/endpoint authorization and role/zone/customer resource scoping).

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
  - `401 Unauthorized` *(enforced on `/api/auth/me` and invalid login in M03; M04 extends to business endpoints)*: `ProblemDetails` when JWT is missing, expired, malformed, invalid, or credentials fail.
  - `403 Forbidden` *(enforced on ineligible accounts in M03; M04 extends to role/scope denials)*: `ProblemDetails` when account is inactive, password setup is incomplete, role assignment is invalid, or authenticated user lacks permission.
  - `404 Not Found`: Returned for missing resource IDs (existing Phase 1 endpoints return `{ "message": "..." }`; new Phase 2 endpoints use `ProblemDetails`).
  - `409 Conflict` *(planned M07–M09)*: `ProblemDetails` for uniqueness or concurrency conflicts.
  - `423 Locked` *(enforced on `/api/auth/login` in M03)*: `ProblemDetails` (`errorCode: "account_locked"`) when Identity lockout is active (5 failed attempts, 15-minute lockout window).
  - `429 Too Many Requests` *(enforced on `/api/auth/login` in M03)*: `ProblemDetails` (`errorCode: "rate_limit_exceeded"`) with `Retry-After` header when IP rate limit is exceeded.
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

### Bills & Bill Days (`BillsController` — `/api/bills`, `BillingController` — `/api/billing`, `BillDaysController` — `/api/billdays`)
| Method & Route | Purpose | Parameters | Response DTO | Intended Scope |
|---|---|---|---|---|
| `POST /api/billing/generate` | Generate monthly meter-level bills or dry-run preview (`M06.2`) | Body: `GenerateBillsRequest` (`billingMonth` `yyyy-MM`, `meterIds?`, `dryRun`) | `GenerateBillsResponse` (`billingMonth`, `tariffMode`, `dryRun`, `generatedCount`, `skippedCount`, `skippedItems[]`) | `EnterpriseAdmin` only (`403` for `ZoneAdmin`/`Consumer`; `400` for invalid/incomplete month or duplicate/invalid `meterIds`) |
| `GET /api/bills` | List all bills | — | `IReadOnlyList<BillDto>` | `EnterpriseAdmin` |
| `GET /api/bills/paged` | Paged/filtered bills | `userId`, `zoneId`, `meterId`, `status`, `from`, `to`, `search`, `page`, `pageSize`, `sortBy`, `sortDir` | `PagedResult<BillListItemDto>` (includes `meterId`, `meterNumber`, `tariffMode`, `energyCharge`, `fixedCharge`, `taxAmount`, `lateFee`, `currency`) | `EnterpriseAdmin`; `ZoneAdmin` (own zone); `Consumer` (own) |
| `GET /api/bills/{id:int}` | Get bill by ID | `id` | `BillDto` (includes `meterId`, `meterNumber`, `tariffMode`, `currency`) | Scoped by role/zone/owner |
| `GET /api/bills/{id:int}/details` | Bill with daily breakdown & persisted tariff snapshot | `id`, `userId?`, `zoneId?` | `BillDetailDto` (includes `meterId`, `meterNumber`, `billingPeriodStart`, `billingPeriodEnd`, `tariffMode`, `tariffSnapshotJson`, `energyCharge`, `fixedCharge`, `taxAmount`, `lateFee`, `currency`, `generatedAtUtc`, `lateFeeAppliedAtUtc`, `billDays`) | Scoped by role/zone/owner |
| `GET /api/bills/{id:int}/pdf` | Download bill PDF statement | `id`, `userId?`, `zoneId?` | `application/pdf` (persisted meter, period, tariff snapshot, charge lines, `BillDays`) | Scoped by role/zone/owner |
| `GET /api/bills/user/{userId:int}` | Bills for a user | `userId` | `IReadOnlyList<BillDto>` (supports multiple meter-level bills per month) | `EnterpriseAdmin`; `ZoneAdmin` (own zone); `Consumer` (self) |
| `GET /api/billdays` | List all bill days | — | `IReadOnlyList<BillDayDto>` | `EnterpriseAdmin` |
| `GET /api/billdays/paged` | Paged bill days | `billId?`, `page`, `pageSize`, `sortBy`, `sortDir` | `PagedResult<BillDayDto>` | Scoped by role/owner |
| `GET /api/billdays/{id}` | Get bill day by ID | `id` | `BillDayDto` | Scoped by role/owner |
| `GET /api/billdays/bill/{billId}` | Bill days for a bill | `billId` | `IReadOnlyList<BillDayDto>` | Scoped by role/owner |

### Alerts, Notifications & Audit Logs
| Method & Route | Purpose | Parameters | Response DTO | Intended Phase 2 Scope |
|---|---|---|---|---|
| `GET /api/alerts` | List all alerts | — | `IReadOnlyList<AlertDto>` including rule, observed/threshold values, evaluation window, lifecycle, meter, and owner fields | `EnterpriseAdmin` |
| `GET /api/alerts/paged` | Paged/filtered alerts | `zoneId`, `meterId`, `status`, `severity`, `ruleType`, `from`, `to`, `search`, `page`, `pageSize`, `sortBy`, `sortDir` | `PagedResult<AlertListItemDto>` including rule, observed/threshold values, evaluation window, and lifecycle metadata | `EnterpriseAdmin`; `ZoneAdmin` (own zone); `Consumer` (own meters only) |
| `GET /api/alerts/{id:int}` | Get alert by ID | `id` | `AlertDto` including rule and lifecycle metadata | `EnterpriseAdmin`; `ZoneAdmin` (own zone); `Consumer` (own meters only) |
| `GET /api/alerts/zone/{zoneId:int}` | Alerts in a zone | `zoneId` | `IReadOnlyList<AlertDto>` including rule, observed/threshold values, evaluation window, lifecycle, meter, and owner fields | `EnterpriseAdmin`; `ZoneAdmin` (own zone) |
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


---

## 4. Phase 2 Authentication Contracts (M03 — Implemented & Verified)

> [!NOTE]
> **Scope Boundary:** M03 implements `POST /api/auth/login`, `GET /api/auth/me`, and `POST /api/auth/logout`, plus JWT Bearer authentication middleware and strict `Jwt` startup validation. Resource-level authorization on business endpoints (**M04**), React client wiring (**M05**), Razor cookie/handler wiring (**M06**), and account setup/password reset email endpoints (**M08**) are tracked separately.

### M03 | Login (`POST /api/auth/login`)
- **Status:** Implemented & Verified (`feature/backend-auth`)
- **Route:** `POST /api/auth/login`
- **Auth & Scope:** `[AllowAnonymous]`, rate-limited (`auth-login` fixed-window policy, default `10` requests per `60` seconds per client IP).
- **Request DTO:** `LoginRequest` (`MDMS.Application/DTOs/AuthDtos.cs`)
  - `email`: `string` (required, valid email address, max 150 chars; normalized via Identity `FindByEmailAsync`).
  - `password`: `string` (required, non-empty).
- **Response DTO:** `LoginResponse` (`200 OK`, `application/json`)
  - `accessToken`: `string` (signed HS256 JWT).
  - `tokenType`: `"Bearer"`.
  - `expiresAtUtc`: `DateTime` (ISO-8601 UTC timestamp).
  - `expiresInSeconds`: `int` (default `3600` for 60-minute lifetime).
  - `user`: `AuthUserDto` (`userId`: `int`, `fullName`: `string`, `email`: `string`, `role`: `"EnterpriseAdmin" | "ZoneAdmin" | "Consumer"`, `zoneId`: `int?`, `zoneName`: `string?`, `status`: `string`).

**Example Request:**
```json
{
  "email": "raghavendra.kamath@example.com",
  "password": "<local-dev-password>"
}
```

**Example `200 OK` Response (dummy token):**
```json
{
  "accessToken": "eyJhbGciOiJIUzI1NiIsInR5cCI6IkpXVCJ9.dummyPayload.dummySignature",
  "tokenType": "Bearer",
  "expiresAtUtc": "2026-12-04T12:00:00Z",
  "expiresInSeconds": 3600,
  "user": {
    "userId": 1,
    "fullName": "Raghavendra Kamath",
    "email": "raghavendra.kamath@example.com",
    "role": "ZoneAdmin",
    "zoneId": 1,
    "zoneName": "Mangalore",
    "status": "Active"
  }
}
```

**Error Responses (`ProblemDetails` / `ValidationProblemDetails`):**
| HTTP Status | `errorCode` | Trigger |
|---|---|---|
| `400 Bad Request` | *(ValidationProblemDetails)* | Missing/invalid `email` or empty `password`. |
| `401 Unauthorized` | `invalid_credentials` | Unknown email or incorrect password (generic `"Invalid email or password."` to prevent account enumeration). |
| `403 Forbidden` | `account_inactive` | Valid credentials for an account whose `Status` is not `"Active"` (e.g., `Deactivated`). |
| `403 Forbidden` | `password_setup_required` | Account exists without a configured password (`Pending` setup). |
| `403 Forbidden` | `invalid_role_assignment` | User does not have exactly one valid MDMS Identity role. |
| `423 Locked` | `account_locked` | Identity lockout triggered (5 failed attempts; 15-minute lockout window). |
| `429 Too Many Requests` | `rate_limit_exceeded` | Per-IP login rate limit exceeded (includes `Retry-After` header). |

> [!NOTE]
> **Security Trade-off (Enumeration vs. Distinct Errors):** `PHASE_2_REQUIREMENTS.md` §3.1 mentions distinct errors for unknown email, wrong password, and deactivated accounts. To prevent unauthenticated account enumeration, M03 returns the same generic `401` (`invalid_credentials`: `"Invalid email or password."`) for both unknown emails and wrong passwords, and evaluates `account_inactive` (`403`) only after credential verification succeeds.

### M03 | Current Authenticated Session (`GET /api/auth/me`)
- **Status:** Implemented & Verified (`feature/backend-auth`)
- **Route:** `GET /api/auth/me`
- **Auth & Scope:** `[Authorize]` (requires `Authorization: Bearer <accessToken>`). Resolves `userId` strictly from the validated `sub` JWT claim, then queries PostgreSQL for current user status, authoritative Identity role, and `ZoneName` (never trusts stale `role` claims or client-supplied IDs).
- **Response DTO:** `AuthUserDto` (`200 OK`) — identical shape to `LoginResponse.user`.
- **Error Responses:**
  - `401 Unauthorized` (`unauthorized` / `invalid_token` / `account_not_found` / `account_inactive`): Missing, malformed, tampered, expired, wrong-issuer/audience, or claim-incomplete JWT, or user deleted/deactivated after token issuance.
  - `403 Forbidden` (`invalid_role_assignment`): Authenticated user lacks a valid single MDMS role in the database.

### M03 | Logout (`POST /api/auth/logout`)
- **Status:** Implemented & Verified (`feature/backend-auth`)
- **Route:** `POST /api/auth/logout`
- **Auth & Scope:** `[AllowAnonymous]` (safe to call even if the client's access token has already expired).
- **Response DTO:** `LogoutResponse` (`200 OK`):
  ```json
  {
    "message": "Logged out. Discard the access token on the client; stateless JWT access tokens remain valid until expiry."
  }
  ```
- **Semantics & Limitations:** MDMS uses stateless, short-lived JWT access tokens (default 60 minutes) without refresh tokens or server-side token blacklists. Frontends must discard the access token (React clears `AuthContext` and storage; Razor signs out of its MVC cookie). Already-issued tokens remain cryptographically valid until `expiresAtUtc`, though `/api/auth/me` (and M04 protected endpoints) reject deactivated/deleted accounts immediately.
- **Audit:** A request carrying a validated bearer token writes one independent `Auth.Logout` audit row with the token subject as actor and `User:{id}` resource. Razor reads the token only from its protected server-side cookie ticket and forwards it to this route for attribution. Anonymous/expired-token logout calls remain supported and are not attributed to a user. The audit records the logout request; it does not claim server-side token revocation.

### JWT Configuration & Claims Summary
- **Required Configuration (`Jwt` section):** `Jwt:Issuer`, `Jwt:Audience`, `Jwt:SigningKey` (>= 32 chars, stored in User Secrets / environment variables, never committed), `Jwt:AccessTokenLifetimeMinutes` (> 0, default `60`). Startup fails with `OptionsValidationException` if invalid.
- **Claims Included:** `sub` (numeric `UserId`), `role` (`EnterpriseAdmin` | `ZoneAdmin` | `Consumer`), `jti` (unique token GUID), `iat`, `nbf`, `exp`, `iss`, `aud`. No passwords, emails, or Identity security stamps are embedded.
- **Clock Skew:** `30` seconds.
- **Role Landing Routes (Frontend Reference):**
  - `EnterpriseAdmin`: `/enterprise`
  - `ZoneAdmin`: `/zone`
  - `Consumer`: `/end-user`

---

## 5. Phase 2 Authorization & Resource Scoping Contracts (M04 — Implemented & Verified)

All **57 existing business `GET` endpoints** and `/api/auth/me` require `Authorization: Bearer <accessToken>`. A global default-deny `FallbackPolicy` is active; only `POST /api/auth/login` and `POST /api/auth/logout` (plus Development `/openapi/v1.json`) allow anonymous access.

### Current-User Resolution & Session Eligibility
- On every authenticated request, `JwtBearerEvents.OnTokenValidated` extracts `sub` (positive integer `UserId`) and validates current state in PostgreSQL **once per request** via `CurrentUserService` (`ICurrentUserService`):
  - **Deleted / missing user** (`account_not_found`) or **non-Active status** (`account_inactive`) → `401 Unauthorized` (`ProblemDetails`), even if the JWT is unexpired.
  - **Invalid role assignment** (not exactly 1 valid MDMS role) or **`ZoneAdmin` without an assigned `ZoneId`** → `403 Forbidden` (`ProblemDetails`).
  - **Authoritative role & zone:** The `ClaimsPrincipal` `"role"` claim is synchronized from PostgreSQL on every request, and `ZoneId` is read exclusively from `Users.ZoneId`. Role or zone changes take effect immediately without waiting for token expiry.

### Resource Scoping & Error Semantics
- **Scope-before-query / scope-before-aggregation:** Read services inject `ICurrentUserService` and apply role/zone/owner predicates in EF Core **before** filtering, searching, sorting, `CountAsync()`, pagination, or dashboard/report/analytics aggregation.
- **Status code conventions:**
  - `400 Bad Request` (`ValidationProblemDetails`): Invalid `page`, `pageSize` (1..100), `sortBy`, `sortDir`, `from > to`, or non-positive route/query IDs.
  - `401 Unauthorized` (`ProblemDetails`): Missing, malformed, expired, or invalid Bearer token, or deactivated/deleted user.
  - `403 Forbidden` (`ProblemDetails`, `errorCode: "forbidden"`): Role not permitted for the endpoint, OR explicit scope parameter mismatch (e.g., `ZoneAdmin` requesting a foreign `zoneId`, `Consumer` requesting a foreign `userId`, or `Consumer` requesting `scope=enterprise`/`scope=zone`).
  - `404 Not Found`: Missing resource, OR resource ID (`meterId`, `billId`, `alertId`, `notificationId`, `readingId`, `billDayId`, `zoneSettingId`, `userId` for `ZoneAdmin`) that exists outside the caller's authorized zone/owner scope (concealing foreign resource existence).

### Endpoint Authorization Summary
| Controller / Area | `EnterpriseAdmin` | `ZoneAdmin` | `Consumer` |
|---|---|---|---|
| `ZonesController` | All endpoints (`GET /api/zones`, `/paged`, `/{id}`, `/{id}/details`) | `/api/zones` (own zone only), `/{ownZoneId}`, `/{ownZoneId}/details`; `/paged` → `403` | `403` |
| `UsersController` | All endpoints | `/paged` (own zone `Consumer`s only), `/zone/{ownZoneId}`, `/{id}` & `/{id}/details` (self or own-zone `Consumer`), `/{selfId}/notification-preferences` | `/{selfId}`, `/{selfId}/details`, `/{selfId}/notification-preferences`; others → `403` |
| `MetersController` | All endpoints | `/paged`, `/{id}`, `/{id}/details`, `/zone/{ownZoneId}`, `/user/{zoneConsumerId}` (own zone) | `/paged`, `/{id}`, `/{id}/details`, `/user/{selfId}` (own meters) |
| `MeterReadingsController` | All endpoints | `/paged`, `/{id}`, `/meter/{ownZoneMeterId}` (own zone) | `/paged`, `/{id}`, `/meter/{ownMeterId}` (own meters) |
| `BillsController` & `BillDaysController` | All endpoints | `/paged`, `/{id}`, `/{id}/details`, `/user/{zoneConsumerId}`, `/billdays/*` (own zone) | `/paged`, `/{id}`, `/{id}/details`, `/user/{selfId}`, `/billdays/*` (own bills) |
| `AlertsController` | All endpoints | `/paged`, `/{id}`, `/zone/{ownZoneId}` (own zone) | `/paged`, `/{ownAlertId}` (own meters); zone list and mutations → `403` |
| `NotificationsController` | All endpoints | `/paged` (own), `/{id}` (own), `/user/{selfId}` | `/paged` (own), `/{id}` (own), `/user/{selfId}` |
| `AuditLogsController` | All endpoints | `403` | `403` |
| `ZoneSettingsController` | All endpoints | `/paged`, `/{id}`, `/zone/{ownZoneId}`, `/zone/{ownZoneId}/details` (own zone) | `403` |
| `EnterpriseSettingsController` | All endpoints | `403` | `403` |
| `DashboardsController` | `/enterprise`, `/zone`; `/end-user` → `403` | `/zone?zoneId={ownZoneId}`; `/enterprise` & `/end-user` → `403` | `/end-user?userId={selfId}`; `/enterprise` & `/zone` → `403` |
| `AnalyticsController` | `/consumption` (all scopes), `/user-status` | `/consumption` (`zone` for own zone; `user`/`meter` in own zone); `/user-status` → `403` | `/consumption` (`user` for self; `meter` for own meters); `enterprise`/`zone`/`user-status` → `403` |
| `ReportsController` | `/zone-usage`, `/zone-comparison` | `/zone-usage?zoneId={ownZoneId}`; `/zone-comparison` → `403` | `403` |

> [!IMPORTANT]
> **Frontend Cutover Note (M05/M06):** Unauthenticated frontend requests to business endpoints now receive `401 Unauthorized`. React (`M05`) is wired via `apiClient` (`src/services/http.ts`) and `AuthProvider` (`src/features/auth/context/AuthProvider.tsx`); Razor (`M06`) will wire cookie + `DelegatingHandler` next.

---

## 6. React Client Integration Examples (M05 — Implemented)

### Shared Authenticated Client & Error Handling (`src/services/http.ts`, `src/shared/types/api.ts`)
```ts
import { apiClient } from "@/services/http";
import {
  isApiError,
  toDataTablePage,
  toPagedQueryParams,
  type PagedQuery,
  type PagedResult,
} from "@/shared/types/api";

export interface MeterListItemDto {
  meterId: number;
  meterNumber: string;
  ownerUserId: number;
  ownerName: string;
  zoneId: number;
  zoneName: string;
  status: string;
}

export async function fetchMetersPaged(query: PagedQuery & { zoneId?: number; status?: string }) {
  try {
    const { data } = await apiClient.get<PagedResult<MeterListItemDto>>("/api/meters/paged", {
      params: toPagedQueryParams(query),
    });
    return toDataTablePage(data); // { rows, currentPage, pageSize, totalRecords, ... }
  } catch (error: unknown) {
    if (isApiError(error)) {
      // Normalized ProblemDetails / ValidationProblemDetails:
      // error.status, error.errorCode, error.message, error.fieldErrors, error.retryAfterSeconds
      throw error;
    }
    throw error;
  }
}
```

### Authentication & Current User (`useAuth`)
```tsx
import { useAuth } from "@/features/auth/context/useAuth";

function ExampleHeaderStatus() {
  const { user, userId, zoneId, isAuthenticated, logout } = useAuth();
  if (!isAuthenticated || !user) return null;
  // user.role is authoritative ("EnterpriseAdmin" | "ZoneAdmin" | "Consumer")
  // userId and zoneId are numeric IDs from PostgreSQL via /api/auth/me
  return <button onClick={() => void logout()}>Sign out ({user.fullName})</button>;
}
```

### Session Expiry & Logout Behavior
- `apiClient` attaches `Authorization: Bearer <accessToken>` only to requests targeting `VITE_API_BASE_URL`.
- Any `401 Unauthorized` on a non-login/non-logout request triggers a single-flight session clear + toast notification (`setUnauthorizedHandler`), preventing concurrent redirect loops.
- `403 Forbidden` is surfaced as an `ApiError` without logging the user out.
- `logout()` clears `sessionStorage`/`localStorage` immediately, cancels the expiry timer, and calls `POST /api/auth/logout` best-effort.

---

## 7. Razor Authentication & Shared API Contracts (M06 — Implemented)

### Cookie Authentication & Token Storage
- **Scheme:** `CookieAuthenticationDefaults.AuthenticationScheme` (`MDMS.Auth` cookie, `HttpOnly = true`, `SameSite = SameSiteMode.Lax`, `SecurePolicy = Always` outside Development, `SlidingExpiration = false`).
- **Token storage:** `access_token` and `expires_at` from `POST /api/auth/login` are stored inside the Data-Protected `AuthenticationTicket` via `AuthenticationProperties.StoreTokens`. `ExpiresUtc` is pinned to `LoginResponse.ExpiresAtUtc` (even when `RememberMe = true`, `IsPersistent = true` does not extend expiry beyond backend JWT validity).
- **Session validation:** `CookieAuthenticationEvents.OnValidatePrincipal` rejects missing/expired tokens and calls `GET /api/auth/me` via `IAuthApiClient` to reject deactivated/ineligible accounts (`401`/`403`) and refresh claims (`Role`, `ZoneId`, `ZoneName`, `FullName`, `Email`) if changed in PostgreSQL.
- **Limitations:** Cookie size increases slightly with the embedded JWT (~1 KB); multi-instance production deployments require shared ASP.NET Core Data Protection keys; no refresh tokens exist (users re-authenticate after JWT expiry).

### `AccountController` & ViewModel Contracts (for S01 / M08)
| Route | Method | Auth | ViewModel / Fields | Behavior |
|---|---|---|---|---|
| `/login` | `GET` | `[AllowAnonymous]` | `LoginViewModel` (`Email`, `Password`, `RememberMe`, `ReturnUrl`) | Renders sign-in form; redirects authenticated users to role dashboard or validated local `returnUrl`. |
| `/login` | `POST` | `[AllowAnonymous]`, `[ValidateAntiForgeryToken]` | `LoginViewModel` | Calls `POST /api/auth/login`; maps `400` field errors and `401`/`403`/`423`/`429` `ProblemDetails` to `ModelState`; signs in cookie ticket on success. |
| `/logout` | `POST` | `[AllowAnonymous]`, `[ValidateAntiForgeryToken]` | — | Reads `access_token` from the protected `MDMS.Auth` ticket server-side and forwards it only as the backend Authorization header; anonymous/expired sessions continue without it. Signs out the local cookie even if the backend call fails, clears the culture cookie and redirects to `/login`. |
| `/forgot-password` | `GET` / `POST` | `[AllowAnonymous]` | `ForgotPasswordViewModel` (`Email`) | Validates email; actual email dispatch awaits **M08**. |
| `/check-email` | `GET` | `[AllowAnonymous]` | `CheckEmailViewModel` (`Email`) | Renders confirmation notice. |
| `/reset-password/{token?}` | `GET` / `POST` | `[AllowAnonymous]` | `ResetPasswordViewModel` (`Token`, `NewPassword`, `ConfirmPassword`) | Validates password confirmation; actual token verification & reset await **M08**. |
| `/password-updated` | `GET` | `[AllowAnonymous]` | — | Renders password updated confirmation. |
| `/access-denied` | `GET` | `[AllowAnonymous]` | `UtilityPageViewModel` | Renders `403` Access Denied view without signing the user out. |

### Current-User Access & Controller Authorization
- **`ICurrentUserAccessor` (`Services/Auth/ICurrentUserAccessor.cs`):** Exposes `IsAuthenticated`, `UserId`, `FullName`, `Email`, `Role`, `ZoneId`, `ZoneName`, `Status`, `GetCurrentUser()`, and `ToUserApiResponse()`.
- **Policies (`MdmsPolicies`):** Global `FallbackPolicy` requires an authenticated user with a valid MDMS role (`EnterpriseAdmin`, `ZoneAdmin`, `Consumer`). Controllers apply `[Authorize(Policy = MdmsPolicies.EnterpriseAdminOnly)]` (`EnterpriseController`), `MdmsPolicies.ZoneAdminOnly` (`ZoneController`), `MdmsPolicies.ConsumerOnly` (`EndUserController`), or `MdmsPolicies.AuthenticatedUser` (`ProfileController`).

### Shared Authenticated `HttpClient` & Error Handling
- **`MdmsBearerTokenHandler`:** Attached to `IMdmsApiClient` (`MdmsApiClient`). Reads `access_token` from the `MDMS.Auth` ticket, verifies `expires_at > UtcNow` and that the request URI matches `ApiSettings:BaseUrl`, attaches `Authorization: Bearer <accessToken>`, and signs out the local cookie on `401 Unauthorized`. `IAuthApiClient` (`AuthApiClient`) uses a separate `HttpClient` without `MdmsBearerTokenHandler` to prevent recursive auth calls; only `LogoutAsync` accepts an explicit server-side ticket token and attaches it to that single request.
- **`ApiReadResult<T>` & `ApiErrorParser`:** All client methods return `ApiReadResult<T>` carrying `Value`, `ErrorMessage`, `StatusCode`, `ErrorCode`, `ValidationErrors`, and helpers (`IsUnauthorized`, `IsForbidden`, `IsNotFound`, `IsLocked`, `IsRateLimited`) parsed from backend `ProblemDetails`/`ValidationProblemDetails` (`400`, `401`, `403`, `404`, `409`, `423`, `429`, `5xx`).
- **Remaining M08 / Feature Migration Dependencies:** Forgot-password, reset-password, and secure single-use account-setup endpoints await **M08**. Unmigrated feature actions in `EnterpriseController` and `ZoneController` still retain Phase 1 `?userId=` route parameters in secondary links for Aroma (`A01`–`A07`), while `LoadIdentityAsync` and `EndUserController`/`ProfileController` now resolve identity exclusively from `ICurrentUserAccessor`.

---

## 8. Phase 2 G3 Management & Account Provisioning Contracts (M07–M09 — Implemented & Verified)

### M07 | Audit & Shared Mutation Conventions
- **Audit persistence (`IAuditWriter`):** Successful mutations stage `AuditLog` entries in the same `MdmsDbContext` transaction; rejected mutations, auth failures, and SMTP failures persist via an independent scope. `Details` never stores passwords, JWTs, or raw setup/reset tokens.
- **Audit filtering (`GET /api/auditlogs/paged`):** `EnterpriseAdminOnly`. Supports `userId`, `action`, `resource` (case-insensitive substring), `status` (`Success`, `Rejected`, `Failed`, `Ignored`), `from`, `to`, `search`, `sortBy`, `sortDir`, `page`, `pageSize`.
- **Standard error responses:**
  - `400 Bad Request`: `ValidationProblemDetails` (with `errors` dictionary and `errorCode`).
  - `403 Forbidden`: `ProblemDetails` (`errorCode: "forbidden"` or `"enterprise_cannot_create_customer"`).
  - `404 Not Found`: `ProblemDetails` (`errorCode: "not_found"`).
  - `409 Conflict`: `ProblemDetails` (`duplicate_email`, `duplicate_zone_name`, `duplicate_meter_number`, `concurrency_conflict`, `last_enterprise_admin`, `cannot_deactivate_self`, `zone_inactive`, `owner_inactive`, `password_setup_required`, `setup_already_completed`, `admin_inactive`).

### M08 | Account Setup & Password Reset Endpoints (`AuthController`)
| Method & Path | Access | Request DTO | Response DTO | Notes |
|---|---|---|---|---|
| `POST /api/auth/forgot-password` | `[AllowAnonymous]` (rate-limited) | `ForgotPasswordRequest` (`email`, `clientApp?`: `"react"` \| `"razor"`) | `ForgotPasswordResponse` (`message`) | Always returns `200 OK` with generic message to prevent email enumeration. |
| `POST /api/auth/setup-password` | `[AllowAnonymous]` (rate-limited) | `ResetPasswordRequest` (`token`, `newPassword`) | `PasswordActionResponse` (`message`) | Purpose-bound `"AccountSetup"` token; activates `Pending` user, rotates `SecurityStamp`, updates `UserStatusHistories`. Replay returns `400 invalid_or_expired_token`. |
| `POST /api/auth/reset-password` | `[AllowAnonymous]` (rate-limited) | `ResetPasswordRequest` (`token`, `newPassword`) | `PasswordActionResponse` (`message`) | Purpose-bound `"ResetPassword"` token for `Active` users; rotates `SecurityStamp`. Replay returns `400 invalid_or_expired_token`. |

### M09 | Zones Write Endpoints (`ZonesController`) — `EnterpriseAdminOnly`
- `POST /api/zones` → `201 Created` (`ZoneMutationResponse`). Request: `CreateZoneRequest` (`zoneName`, `location?`, `pincode?`, `description?`, `latitude?`, `longitude?`, `adminUserId?`, `newAdmin?`: `{ fullName, email, phone?, clientApp? }`). Cannot pass both `adminUserId` and `newAdmin`.
- `PUT /api/zones/{id}` → `200 OK` (`ZoneMutationResponse`). Request: `UpdateZoneRequest` (`zoneName`, `location?`, `pincode?`, `description?`, `latitude?`, `longitude?`, `adminUserId?`).
- `GET /api/zones/{id}/deactivation-impact` → `200 OK` (`ZoneDeactivationImpactDto`: `zoneId`, `zoneName`, `currentStatus`, `totalMeters`, `activeMeters`, `pendingMeters`, `deactivatedMeters`, `activeUsers`, `activeConsumers`).
- `PATCH /api/zones/{id}/status` → `200 OK` (`ZoneMutationResponse` with `affectedMeterCount`). Request: `UpdateZoneStatusRequest` (`status`: `"Active"` \| `"Deactivated"`, `reason?`). Deactivating a zone soft-deactivates all non-deactivated meters in that zone while preserving historical readings, bills, and alerts.

### M09 | Users & Customers Write Endpoints (`UsersController`) — `AdminOrZoneAdmin`
- `POST /api/users` → `201 Created` (`UserMutationResponse` with `emailDeliveryStatus`: `"Sent"` \| `"SimulatedInDevelopment"` \| `"Failed"`). Request: `CreateUserRequest` (`fullName`, `email`, `phone?`, `role`, `zoneId?`, `clientApp?`).
  - `EnterpriseAdmin`: creates `ZoneAdmin` (with `zoneId`) or `EnterpriseAdmin` (`zoneId: null`); **forbidden (`403`)** for `Consumer`.
  - `ZoneAdmin`: creates `Consumer` in own assigned zone only; **forbidden (`403`)** for other roles or cross-zone `zoneId`.
- `PUT /api/users/{id}` → `200 OK` (`UserMutationResponse`). Request: `UpdateUserRequest` (`fullName`, `phone?`, `role?`, `zoneId?`, `expectedUpdatedAt?`). Protects last active `EnterpriseAdmin` (`409 last_enterprise_admin`).
- `PATCH /api/users/{id}/status` → `200 OK` (`UserMutationResponse` with `affectedMeterCount`). Request: `UpdateUserStatusRequest` (`status`: `"Active"` \| `"Deactivated"`, `reason?`). Updates `UserStatusHistories`, prevents self-deactivation and last-Enterprise-Admin deactivation, and soft-deactivates owned meters when deactivating a user.
- `POST /api/users/{id}/resend-setup` → `200 OK` (`UserMutationResponse`). Request: `ResendSetupRequest?` (`clientApp?`). Safely retries setup email for `Pending` users without creating duplicate accounts.

### M09 | Meters Write Endpoints (`MetersController`)
- `POST /api/meters` (`AdminOrZoneAdmin`, enforced `ZoneAdmin` only in service — `EnterpriseAdmin` receives `403`) → `201 Created` (`MeterDto`). Request: `CreateMeterRequest` (`meterNumber`, `ownerUserId`, `zoneId?`, `address?`, `installedDate?`, `tariffCategory?`, `status?`, `lastReading?`). Validates unique `meterNumber`, active zone, `Consumer` owner in the same zone.
- `PUT /api/meters/{id}` (`AdminOrZoneAdmin`; `ZoneAdmin` own zone only) → `200 OK` (`MeterDto`). Request: `UpdateMeterRequest` (`meterNumber`, `ownerUserId`, `zoneId`, `address?`, `installedDate?`, `tariffCategory?`, `lastReading?`).
- `PATCH /api/meters/{id}/status` (`AdminOrZoneAdmin`; `ZoneAdmin` own zone only) → `200 OK` (`MeterDto`). Request: `UpdateMeterStatusRequest` (`status`: `"Active"` \| `"Deactivated"`, `reason?`). Prevents activating a meter whose zone or owner is `Deactivated`.

---

## 9. Phase 2 G4 Shared Operational Contracts (M10 — Implemented & Verified)

### M10 | Profile & Password Change (`ProfileController` / `AuthController`) — `AuthenticatedUser`
| Method & Path | Access | Request DTO | Response DTO | Notes |
|---|---|---|---|---|
| `GET /api/profile` | `AuthenticatedUser` | — | `UserProfileDto` (`userId`, `fullName`, `email`, `phone`, `role`, `zoneId`, `zoneName`, `status`, `createdAt`, `updatedAt`) | Resolves authenticated `UserId` from JWT `sub`. |
| `PUT /api/profile` | `AuthenticatedUser` | `UpdateProfileRequest` (`fullName`, `email`, `phone?`) | `UserProfileDto` (`200 OK`) | Updates own name, email, and phone only; ignores/prevents role, zone, or status changes. Synchronizes domain `Email` and Identity `Email`/`NormalizedEmail`/`UserName` atomically; returns `409 duplicate_email` on conflict. |
| `POST /api/profile/change-password` | `AuthenticatedUser` | `ChangePasswordRequest` (`currentPassword`, `newPassword`, `confirmPassword?`) | `ChangePasswordResponse` (`message`, `accessToken`, `tokenType`, `expiresAtUtc`, `expiresInSeconds`, `user`) | Verifies current password (`400 invalid_current_password`), enforces Identity password policy (`400 password_policy_violation`), rotates `SecurityStamp` (immediately invalidating all previously issued JWTs with `401`), and returns a fresh token. |
| `POST /api/auth/change-password` | `AuthenticatedUser` | `ChangePasswordRequest` | `ChangePasswordResponse` | Alias of `/api/profile/change-password`. |
| `POST /api/auth/activity` | `AuthenticatedUser` | — | `SessionActivityResponse` (`lastActivityAtUtc`, `autoLogoutMinutes`) | Records explicit user activity (`Users.LastActivityAtUtc`) for backend inactivity-timeout enforcement (`session_expired` 401 when exceeded). |
| `GET /api/auth/context` | `AuthenticatedUser` | — | `ClientConfigurationDto` (`autoLogoutMinutes`, `timeZone`, `currency`, `dateFormat`, `defaultLanguage`) | Safe live enterprise display/session configuration; does not record activity. Defaults: 15 minutes, `Asia/Kolkata`, `INR`, `dd/MM/yyyy`, `English`. |
| `GET /api/profile/preferences` | `AuthenticatedUser` | — | `UserUiPreferencesDto` (`userId`, `preferredTheme`, `preferredLanguage`, `effectiveLanguage`, `enterpriseDefaultLanguage`, `autoLogoutMinutes`, `updatedAt`) | Returns current user's persisted UI preferences (`light`/`dark`, `EN`/`HI`/`KN`) with Enterprise default fallback. |
| `PUT /api/profile/preferences` | `AuthenticatedUser` | `UpdateUserUiPreferencesRequest` (`preferredTheme?`, `preferredLanguage?`) | `UserUiPreferencesDto` (`200 OK`) | Validates and persists theme (`light`/`dark`) and/or language (`EN`/`HI`/`KN`) for the authenticated user without overwriting email/SMS notification settings. |

### M10 | Settings (`ZoneSettingsController` & `EnterpriseSettingsController`)
- **`PUT /api/zonesettings/zone/{zoneId}`** (`AdminOrZoneAdmin`; `ZoneAdmin` own zone only, cross-zone → `403 Forbidden`) → `200 OK` (`ZoneSettingDto`).
  - Request (`UpdateZoneSettingRequest`): `highConsumptionThreshold?` (`0.01..1000000`), `lowConsumptionThreshold?` (`0..1000000`, must be `< highConsumptionThreshold`), `abnormalReadingFrequency?` (`1..1440`), `inactiveMeterDuration?` (`1..3650`), `emailNotifications?`, `smsNotifications?`.
  - Audited via `ZoneSetting.Update`.
- **`GET /api/enterprisesettings/current`** (`EnterpriseAdminOnly`) → `200 OK` (`EnterpriseSettingDto`) or `404`.
- **`PUT /api/enterprisesettings`** and **`PUT /api/enterprisesettings/{id}`** (`EnterpriseAdminOnly`) → `200 OK` (`EnterpriseSettingDto`).
  - Request (`UpdateEnterpriseSettingRequest`): `dataRetentionPeriod?` (`1..3650`), `autoLogoutTimer?` (`5..1440` minutes, stored value only), `auditLogRetention?` (`1..3650`), `timeZone?` (validated system/IANA ID), `defaultLanguage?`, `currency?` (normalized uppercase, min 3 chars), `emailNotifications?`, `smsNotifications?`.
  - Audited via `EnterpriseSetting.Update`.

### M10 | Notifications & Preferences (`NotificationsController` & `UsersController`) — `AuthenticatedUser`
| Method & Path | Access | Request DTO | Response DTO | Notes |
|---|---|---|---|---|
| `GET /api/notifications/latest?limit=10` | `AuthenticatedUser` | Query: `limit` (`1..50`, default `10`) | `IReadOnlyList<NotificationDto>` | Returns latest notifications for the authenticated recipient only. |
| `GET /api/notifications/unread-count` | `AuthenticatedUser` | — | `UnreadCountDto` (`unreadCount`) | Returns unread count for the authenticated recipient only. |
| `PATCH /api/notifications/{id}/read` | `AuthenticatedUser` | — | `NotificationActionResponse` (`notification`, `unreadCount`) | Marks single notification read (`403` if owned by another user; `404` if missing). |
| `PATCH /api/notifications/read-all` | `AuthenticatedUser` | — | `MarkAllNotificationsReadResponse` (`markedCount`, `unreadCount`) | Marks all unread notifications for the authenticated recipient only (`unreadCount: 0`). |
| `GET /api/notifications/preferences` | `AuthenticatedUser` | — | `UserNotificationPreferenceDto` | Returns own persisted email/SMS preferences (defaults `emailNotifications: true`, `smsNotifications: false`). |
| `PUT /api/notifications/preferences` | `AuthenticatedUser` | `UpdateNotificationPreferenceRequest` (`emailNotifications`, `smsNotifications`) | `UserNotificationPreferenceDto` | Persists own email/SMS preferences and audits `NotificationPreference.Update`. |
| `PUT /api/users/{userId}/notification-preferences` | `AuthenticatedUser` (self or `EnterpriseAdmin`; others → `403`) | `UpdateNotificationPreferenceRequest` | `UserNotificationPreferenceDto` | Persists preferences for `userId`. |

### A01 | Automated alerts (`AlertsController`)
- `GET /api/alerts/paged` supports `zoneId`, `meterId`, `severity` (`Critical` \| `Warning` \| `Info`), `ruleType` (`HighConsumption` \| `LowConsumption` \| `AbnormalFrequency` \| `InactiveMeter` \| `Manual`), `status` (`Open` \| `Acknowledged` \| `Resolved`), `from`, `to`, `search`, `sortBy`, `sortDir`; Consumers see only alerts for their own meters. `ruleType` is optional and is applied within the authenticated user's existing resource scope before result counts and pagination.
- `AlertDto` and `AlertListItemDto` expose `ruleType`, `observedValue`, `thresholdValue`, evaluation window, and acknowledgement/resolution metadata.
- Alert creation persists a same-transaction `AlertCreated` business event; lifecycle transitions persist an `AlertLifecycleChanged` event and audit record.
- High consumption is strictly above the configured threshold for the current business day. Low consumption is strictly below threshold on a completed business day and requires at least 80% of expected samples spanning at least 21.6 hours with readings within 10 minutes of both day boundaries. Frequency is strictly above configured cadence multiplier in a rolling hour. Inactivity is strictly longer than its configured number of days; a missing installation date and missing readings are insufficient evidence for inactivity.

### Alert lifecycle (`AlertsController`) — `AdminOrZoneAdmin` (`ZoneAdmin` own zone only)
- `PATCH /api/alerts/{id}/acknowledge` (`UpdateAlertStatusRequest?` optional `notes`) → `200 OK` (`AlertDto`). Transitions `Open` → `Acknowledged`.
- `PATCH /api/alerts/{id}/resolve` (`UpdateAlertStatusRequest?` optional `notes`) → `200 OK` (`AlertDto`). Transitions `Open` \| `Acknowledged` → `Resolved`.
- `PATCH /api/alerts/{id}/status` (`UpdateAlertStatusRequest`: `status`: `"Acknowledged"` \| `"Resolved"`, `notes?`) → `200 OK` (`AlertDto`).
- Invalid transitions (e.g., `Resolved` → `Acknowledged`) return `409 Conflict` (`errorCode: "invalid_alert_transition"`). All transitions are audited (`Alert.StatusChange`) and remain distinct from user notification `IsRead` state.

---

## 10. Phase 2 G5 CSV Import/Export & Bulk Operations Contracts (M11 — Implemented & Verified)

### M11 | CSV Templates & Imports (`ImportsController` — `/api/imports`)
- **Authorization:** `AdminOrZoneAdmin` at controller level; import previews and confirmations enforce **`ZoneAdmin` only** (`EnterpriseAdmin` receives `403 Forbidden`, `Consumer` receives `403 Forbidden`).
- **Upload limits:** Max `2 MB` (`2,097,152` bytes), `.csv` extension required, max `1,000` data rows per batch. Multipart form field name: `file`.

| Method & Path | Purpose | Exact CSV Headers / Request | Response / Download Contract |
|---|---|---|---|
| `GET /api/imports/customers/template` | Download customer CSV template | — | `200 OK`, `text/csv; charset=utf-8`, `customer-import-template.csv` (`FullName,Email,Phone`) |
| `GET /api/imports/meters/template` | Download meter CSV template | — | `200 OK`, `text/csv; charset=utf-8`, `meter-import-template.csv` (`MeterNumber,OwnerEmail,Address,InstalledDate,TariffCategory,Status,LastReading`) |
| `POST /api/imports/customers/preview` | Validate & preview customers (no DB writes) | `multipart/form-data` (`file`) | `200 OK` `CustomerImportPreviewResponse` (`totalRows`, `validCount`, `errorCount`, `canConfirm`, `zoneId`, `rows[]`, `errors[]`) |
| `POST /api/imports/customers/confirm` | All-or-nothing transactional customer import | `ConfirmCustomerImportRequest` (`rows[]`, `clientApp?`) | `200 OK` `ConfirmCustomerImportResponse` (`importedCount`, `customers[]`, `emailFailureCount`) |
| `POST /api/imports/meters/preview` | Validate & preview meters (no DB writes) | `multipart/form-data` (`file`) | `200 OK` `MeterImportPreviewResponse` (`totalRows`, `validCount`, `errorCount`, `canConfirm`, `zoneId`, `rows[]`, `errors[]`) |
| `POST /api/imports/meters/confirm` | All-or-nothing transactional meter import | `ConfirmMeterImportRequest` (`rows[]`) | `200 OK` `ConfirmMeterImportResponse` (`importedCount`, `meters[]`) |

- **All-or-nothing confirmation policy:**
  - Confirmation revalidates all rows server-side and never trusts preview flags.
  - Validation or uniqueness failures (including duplicates introduced between preview and confirmation) roll back the entire transaction (`409 Conflict`, `import_validation_failed` or `import_aborted_conflict`), write a `Rejected` audit entry, and **never send setup emails for rolled-back accounts**.
  - Customer setup emails are dispatched only **after** the database transaction commits.

### M11 | Filtered Meter CSV Export (`MetersController`)
- `GET /api/meters/export` (`AuthenticatedUser`, scoped identically to `GET /api/meters/paged`: `EnterpriseAdmin` all, `ZoneAdmin` own zone, `Consumer` own meters).
- Accepts `MeterPagedQuery` (`zoneId`, `userId`, `status`, `tariffCategory`, `search`, `sortBy`, `sortDir`); ignores `page`/`pageSize` and exports **all** matching rows.
- Response: `200 OK`, `text/csv; charset=utf-8`, `Content-Disposition: attachment; filename="meters-export.csv"`.
- Headers: `MeterId,MeterNumber,OwnerUserId,OwnerName,ZoneId,ZoneName,Address,Status,InstalledDate,TariffCategory,LastReading`.
- Escapes commas/quotes/newlines per RFC 4180 and neutralizes spreadsheet formula injection (`=`, `+`, `-`, `@`, `\t`, `\r` prefixed with `'`).

### M11 | Bulk Meter Deactivation (`MetersController`)
- `POST /api/meters/bulk-deactivate` (`AdminOrZoneAdmin`).
- Request: `BulkDeactivateMetersRequest` (`meterIds`: `int[]` `1..500`, `reason?`).
- **Partial-success behavior:** Evaluates each explicitly selected `meterId` independently (`Deactivated`, `Skipped` if already `Deactivated`, `Forbidden` if `ZoneAdmin` targets another zone, `NotFound` if missing, `Rejected` if `<= 0`), persists only valid own-scope deactivations in a transaction with per-meter and summary audit entries, and returns `200 OK` `BulkMeterDeactivationResponse` (`requestedCount`, `succeededCount`, `skippedCount`, `failedCount`, `outcomes[]`). Individual `PATCH /api/meters/{id}/status` remains unchanged.

---

## 11. Phase 2 G6 Analytics, Map Summary, Reports & Document Export Contracts (M12–M13 — Implemented & Verified)

### M12 | Consumption Analytics (`AnalyticsController` — `GET /api/analytics/consumption`)
- **Authorization:** `AuthenticatedUser`, scoped by `scope`:
  - `user` (alias `end-user`): `Consumer` own `userId` only (`403` on foreign `userId`); `ZoneAdmin` consumers in own zone (`404` if not found/outside zone); `EnterpriseAdmin` any consumer.
  - `zone`: `EnterpriseAdmin` any zone; `ZoneAdmin` own zone only (`403` on foreign `zoneId`); `Consumer` → `403`.
  - `meter`: `EnterpriseAdmin` any meter; `ZoneAdmin` own-zone meter; `Consumer` own meter.
  - `enterprise`: `EnterpriseAdminOnly` (`403` for `ZoneAdmin`/`Consumer`).
- **Default Granularity & Bucket Definitions (IST / `Asia/Kolkata`, UTC+05:30):**
  - `Day` → `hourly`: **24 hourly buckets** (`00:00`..`23:00`).
  - `Week` → `daily`: **7 daily buckets** (`anchorDate - 6`..`anchorDate`).
  - `Month` → `weekly`: **weeks 1–5** (`Week 1`..`Week N`, 7-day slices from day 1 of month).
  - `Year` → `monthly`: **12 monthly buckets** (11 months prior through anchor month).
  - Explicit `granularity` (`hourly`, `daily`, `weekly`, `monthly`) overrides the default when provided.
- **Missing-Data & Deduplication Semantics:**
  - Empty buckets are always returned in chronological order with `currentKwh = 0`, `previousKwh = 0`, and `hasData = false` (no fabricated/interpolated readings).
  - `changePercent` is `null` when `totalPreviousKwh <= 0`; `peakLabel`/`peakKwh` are `null` when `!hasData`.
  - **Hourly/Daily Deduplication:** If a meter has both hourly/sub-daily readings and a daily rollup (`23:59 UTC` or `Notes` containing `"daily rollup"`) on the same UTC or IST calendar day, the daily rollup is excluded to prevent double counting.

### M12 | Meter Lifecycle Analytics (`AnalyticsController` — `GET /api/analytics/meter-status`)
- **Authorization:** `AdminOrZoneAdmin` (`EnterpriseAdmin` all zones or optional `zoneId`; `ZoneAdmin` own zone only, `403` on foreign `zoneId`; `Consumer` → `403`).
- **Query:** `year?` (`2000..2100`, defaults to current IST year), `zoneId?` (`>= 1`).
- **Response (`200 OK` `MeterLifecycleAnalyticsDto`):** `year`, `zoneId`, `totalMeters`, `activeMeters`, `deactivatedMeters`, `pendingMeters`, `hasData`, `availableYears[]`, `breakdown[]` (`status`, `count`, `percentage`), `semanticsNote`.

### Extra | Enterprise Consumption Heatmap (`AnalyticsController` — `GET /api/analytics/enterprise/heatmap`)
- **Authorization:** `EnterpriseAdminOnly` (`ZoneAdmin` / `Consumer` → `403`).
- **Query:** `period?` (`Month` or `Year`, defaults to `Month`).
- **Response (`200 OK` `EnterpriseHeatmapDto`):** `period`, `year`, `month`, `periodLabel`, `asOfDate`, `unit` (`kWh`), `minConsumptionKwh`, `maxConsumptionKwh`, `hasData`, `columns[]` (`key`, `label`, `fullLabel`, `isFuture`), `rows[]` (`zoneId`, `zoneName`, `status`, `totalConsumptionKwh`, `cells[]` with `columnKey`, `consumptionKwh`, `state`: `data | zero | missing | future`).
- **Snapshot & Schema Limitation Semantics:**
  - Evaluates meters with `InstalledDate <= Dec 31, year` (or `Owner.CreatedAt` when `InstalledDate` is null).
  - Reconstructs status as of `Dec 31` (IST) from successful `AuditLogs` (`Meter.Create`, `Meter.Activate`, `Meter.Deactivate`), handling deactivation and subsequent reactivation across years.
  - **Schema Limitation:** `Meters` does not have a dedicated `MeterStatusHistories` table; meters with no recorded lifecycle audit events fall back to `Meter.Status`.

### M12 | Enterprise Zone Map Summary (`DashboardsController` — `GET /api/dashboards/enterprise/map`)
- **Authorization:** `EnterpriseAdminOnly` (`403` for `ZoneAdmin`/`Consumer`).
- **Response (`200 OK` `EnterpriseMapSummaryDto`):** `asOfDate`, `currentPeriodLabel`, `unit` (`"kWh"`), `zones[]` (`EnterpriseZoneMapItemDto`: `zoneId`, `zoneName`, `location`, `status`, `latitude`, `longitude`, `userCount`, `customerCount`, `meterCount`, `activeMeterCount`, `currentMonthConsumptionKwh`, `criticalAlertCount`, `hasConsumptionData`).
- **Semantics:** `userCount` = all users assigned to zone; `customerCount` = `Consumer` users in zone; `currentMonthConsumptionKwh` = deduplicated consumption for current IST month anchored to latest persisted reading; `criticalAlertCount` = unresolved critical alerts (`Severity == "Critical"` and `Status != "Resolved"`).

### M13 | Reports & Export Downloads (`ReportsController` — `/api/reports`)
| Method & Path | Authorization | Parameters | Response / Download Contract |
|---|---|---|---|
| `GET /api/reports/zone-usage/export` | `AdminOrZoneAdmin` (`ZoneAdmin` own zone only) | `zoneId` (req), `from?`, `to?`, `meterId?`, `userId?`, `sortBy?`, `sortDir?`, `search?`, `format?` (`csv\|pdf`, default `csv`) | `200 OK` `text/csv; charset=utf-8` (`zone-usage-zone-{zoneId}-{from}-to-{to}.csv`) or `application/pdf` (`.pdf`); exports all matching meter rows |
| `GET /api/reports/meter-usage` | `AuthenticatedUser` (`EnterpriseAdmin` all; `ZoneAdmin` own zone; `Consumer` own meters) | `meterId` (req), `from?`, `to?`, `PagedQuery` (`page`, `pageSize`, `sortBy`, `sortDir`, `search`) | `200 OK` `MeterUsageReportDto` (metadata, totals, `trendSeries[]`, paged `readings`) |
| `GET /api/reports/meter-usage/export` | `AuthenticatedUser` (same as `meter-usage`) | `meterId` (req), `from?`, `to?`, `sortBy?`, `sortDir?`, `search?`, `format?` (`csv\|pdf`) | `200 OK` `text/csv; charset=utf-8` or `application/pdf` (`meter-usage-{meterNumber}-{from}-to-{to}.{csv\|pdf}`); exports all readings in period |
| `GET /api/reports/zone-comparison/export` | `EnterpriseAdminOnly` | `timeRange?` (`Week\|Month\|Year`), `from?`, `to?`, `zoneId?` (positive integer), `format?` (`csv\|pdf`) | `200 OK` `text/csv; charset=utf-8` or `application/pdf` (`zone-comparison-{range}-{from}-to-{to}.{csv\|pdf}`); when `zoneId` is supplied, exports only that zone and recomputes summary totals from its data; `400` for nonpositive IDs |

### M13 | Bill PDF Download (`BillsController` — `GET /api/bills/{id}/pdf`)
- **Authorization:** `AuthenticatedUser` (scoped identically to `GET /api/bills/{id}/details`: `EnterpriseAdmin` all, `ZoneAdmin` own zone, `Consumer` own bills; `403` on cross-scope access, `404` if missing).
- **Parameters:** `id` (route), `userId?`, `zoneId?`.
- **Response:** `200 OK`, `application/pdf`, `Content-Disposition: attachment; filename="bill-{billId}-{yyyy-MM}.pdf"`. Renders persisted bill metadata, customer/meter context, totals, and multipage `BillDays` table without tariff recalculation.

### M13 | Enterprise Audit Log Exports (`AuditLogsController` — `GET /api/auditlogs/export`)
- **Authorization:** `EnterpriseAdminOnly` (`403` for `ZoneAdmin`/`Consumer`).
- **Parameters:** `AuditLogPagedQuery` (`userId?`, `action?`, `resource?`, `status?`, `from?`, `to?`, `search?`, `sortBy?`, `sortDir?`) + `format?` (`csv\|pdf`, default `csv`). Ignores `page`/`pageSize` and exports **all** matching records.
- **Response:** `200 OK`, `text/csv; charset=utf-8` (`audit-logs-export.csv`) or `application/pdf` (`audit-logs-export.pdf`).
- **Security:** Exports safe metadata (`LogId, TimestampUtc, ActorUserId, ActorName, ActorEmail, ActorRole, Action, Resource, Outcome`), omits `Details`/raw payloads/credentials, and neutralizes CSV formula injection (`=`, `+`, `-`, `@`, `\t`, `\r` prefixed with `'`).

### G6 | Download Error & Validation Semantics
- Invalid `format`, `from > to`, mismatched `from`/`to`, invalid `sortBy`, or non-positive IDs return `400 Bad Request` (`ValidationProblemDetails`).
- Missing target resources return `404 Not Found`; cross-zone or cross-user requests return `403 Forbidden`.

---

## Phase 3 Planned Endpoints (Contract Handoff — Not Yet Implemented in M02)

> **Status:** **Planned (Approved Contracts in `MDMS.Application`, Controllers Not Yet Implemented).** Do not treat these routes as active runtime endpoints until their respective implementation tasks (`M04`–`M10`, `A01`–`A02`, `S01`–`S02`) land.

- **Billing (`M06`):** `POST /api/billing/generate` (`EnterpriseOnly`), `GET /api/bills/{id}/details` (extended with `Phase3BillDetailDto` fields).
- **Payments (`M07.1`–`M07.3`, `S02` complete; Webhook Deferred to `M14`–`M15`):** `POST /api/bills/{id}/payments/order`, `POST /api/bills/{id}/payments/mock`, `POST /api/payments/razorpay/verify`, `GET /api/payments/paged`, `GET /api/payments/{id}/receipt/metadata`, `GET /api/payments/{id}/receipt` (`application/pdf`); `POST /api/payments/razorpay/webhook` (`[AllowAnonymous]`, HMAC-SHA256; deferred to `M14`–`M15`).
- **Alerts & Deliveries (`A01`, `S01`):** `GET /api/alerts/paged` (extended with `ruleType`, `observedValue`, `thresholdValue`, ack/resolve metadata); `GET /api/notifications/deliveries/paged` (**Implemented in `S01`** — scoped `PagedResult<NotificationDeliveryDto>` with `userId?`, `notificationType?`, `channel?`, `status?`, `search?`, `sortBy?`, `sortDir?`; `EnterpriseAdmin` global, `ZoneAdmin`/`Consumer` own records only, `403` on foreign `userId`).
- **Enterprise Policies & Retention (`M10`, `A02`):** `GET /api/EnterpriseSettings/current`, `PUT /api/EnterpriseSettings`, `PUT /api/EnterpriseSettings/current`, and `PUT /api/EnterpriseSettings/{id}` (**Implemented in `M10.1`** — `EnterpriseOnly`, extended with `tariffMode` (`Slab|Fixed`), `fixedTariffRate` (`0.01..1000.00`), `dateFormat` (`dd/MM/yyyy|MM/dd/yyyy|yyyy-MM-dd`), `lastRetentionRunAtUtc`, and `lastRetentionSummary`; invalid updates reject atomically with `400 ValidationProblemDetails` without partial persistence); `GET/PUT /api/EnterpriseSettings/permissions` (**Implemented in `M10.2`** — see Role-Permissions Matrix section below); `POST /api/EnterpriseSettings/retention/run` (**Implemented in `A02`**, `EnterpriseAdmin` + `retention.execute`, request `{ dryRun: true|false }` → `RetentionRunResultDto`; dry-run is read-only, live run deletes in configured batches, overlapping execution returns `409 ProblemDetails`).
- **SignalR & Internal Bridge (`M09`):** Hub `/hubs/mdms` (`M09.1`) and internal Worker-to-API endpoint `POST /internal/realtime/invalidate` (`X-MDMS-Internal-Key`, `M09.2`) implemented (see section below); frontend SignalR clients reserved for `M09.3`.

See [PHASE_3_FOUNDATION_DESIGN.md](PHASE_3_FOUNDATION_DESIGN.md) §7 for full DTOs, validation rules, and representative payloads.

---

## Bulk Meter Commands API (`M04` — Implemented)

All endpoints below require `MdmsPolicies.AdminOrZoneAdmin` (`EnterpriseAdmin` or `ZoneAdmin`). `Consumer` requests receive `403 Forbidden`. Zone Admins are strictly scoped to their assigned `ZoneId` and receive `403 Forbidden` on cross-zone submissions or `404 Not Found` on foreign-zone batch lookups.

| Method & Route | Purpose | Request / Query | Response |
|---|---|---|---|
| `POST /api/meter-commands/bulk` | Submit asynchronous bulk meter command | `{ commandType, meterIds, idempotencyKey? }` | `202 Accepted` (`BulkCommandSubmissionResponse`) |
| `GET /api/meter-commands/paged` | Paged bulk command batch history | `BulkCommandPagedQuery` (`commandType`, `status`, `zoneId`, `search`, `sortBy`, `sortDir`, `page`, `pageSize`) | `200 OK` (`PagedResult<BulkCommandRequestDto>`) |
| `GET /api/meter-commands/{requestId}` | Batch summary + per-status counts | `requestId` (`long`) | `200 OK` (`BulkCommandSummaryDto`) |
| `GET /api/meter-commands/{requestId}/commands` | Paged individual meter command results | `MeterCommandPagedQuery` (`status`, `search`, `sortBy`, `sortDir`, `page`, `pageSize`) | `200 OK` (`PagedResult<MeterCommandDto>`) |

- **Supported `commandType` values:** `PingMeter`, `RequestLatestReading`.
- **Validation (`400 ValidationProblemDetails`):** Empty `meterIds`, non-positive IDs, duplicate `meterIds`, batch size exceeding `BulkCommands:MaxBatchSize` (default `200`), missing meters, or non-`Active` meters (`Deactivated`/`Pending`).
- **Idempotency:** Optional `idempotencyKey` (max 100 chars, unique per `(RequestedByUserId, IdempotencyKey)`). Replaying the same key with matching `commandType` and `meterIds` returns the existing `BulkCommandSubmissionResponse` (`202 Accepted`); reusing a key with a different payload returns `409 Conflict` (`idempotency_key_conflict`).
- **Batch `status` values:** `Pending`, `InProgress`, `Completed`, `CompletedWithErrors`, `Failed`.
- **Individual `MeterCommand` `status` values:** `Pending`, `Queued`, `Processing`, `Succeeded`, `Failed`.
- **Result Payloads (`ResultPayloadJson`):**
  - `PingMeter` (success): `{ "meterId": 1, "meterNumber": "KA-MNG-0001", "commandType": "PingMeter", "reachable": true, "latencyMs": 16, "gatewayStatus": "Online", "executedAtUtc": "...", "failureReason": null }`
  - `RequestLatestReading` (success): `{ "meterId": 1, "meterNumber": "KA-MNG-0001", "commandType": "RequestLatestReading", "hasReading": true, "readingId": 123, "readingTimeUtc": "...", "readingValue": 1452.300000, "consumption": 12.450000, "source": "SmartMeter", "executedAtUtc": "..." }`
  - `RequestLatestReading` (no readings): Command transitions to `Failed` with `errorMessage: "No readings available for this meter."` and `{ ..., "hasReading": false, "failureReason": "..." }`.

---

## Reading Ingestion, Simulator & Last-Sync Semantics (`M05` — Implemented)

- **`EnterpriseDashboardDto` (`GET /api/dashboards/enterprise`):** Includes `lastSyncedAtUtc` (`DateTime?`, UTC `MAX(MeterReadings.ReadingTime)` across the enterprise, `null` when no readings exist) alongside `asOfDate` and deduplicated `zoneConsumptionAverages`.
- **`ZoneDashboardDto` (`GET /api/dashboards/zone`):** Exposes `latestReadingAt` (`DateTime?`, UTC `MAX(MeterReadings.ReadingTime)` in the authorized zone) and deduplicated daily/monthly series.
- **`EndUserDashboardDto` (`GET /api/dashboards/end-user`) & `MeterDetailDto` (`GET /api/meters/{id}/details`):** Expose `lastSyncedAt` (`DateTime?`, UTC `MAX(MeterReadings.ReadingTime)` within the consumer's/meter's authorized scope).
- **Polling Guidance (Pre-M09):** Until SignalR (`M09`) is active, frontends may refresh dashboard/reading queries on bounded polling intervals or manual refresh; PostgreSQL remains authoritative and `lastSyncedAt` / `lastSyncedAtUtc` reflects the latest committed reading timestamp (never server request time).

---

## Payments API (`M07` + `S02` Implemented; Webhooks Deferred to `M14`–`M15`)

Checkout/verification mutations (`POST /api/bills/{id}/payments/order`, `POST /api/bills/{id}/payments/mock`, `POST /api/payments/razorpay/verify`) require `MdmsPolicies.ConsumerOnly` and enforce strict bill ownership (`Bill.UserId == actorUserId`; `EnterpriseAdmin` and `ZoneAdmin` receive `403 Forbidden`). History and receipt endpoints (`GET /api/payments/paged`, `GET /api/payments/{id}/receipt/metadata`, `GET /api/payments/{id}/receipt`) require `MdmsPolicies.AuthenticatedUser` and enforce role/zone/owner scope (`EnterpriseAdmin` global, `ZoneAdmin` assigned zone meters, `Consumer` own payments only).

| Method & Route | Purpose | Request | Response |
|---|---|---|---|
| `POST /api/bills/{id}/payments/order` | Create/reserve a Mock or Razorpay Test Mode order for an unpaid bill | `CreatePaymentOrderRequest` (`{ provider, paymentMethod, idempotencyKey }`) | `200 OK` (`PaymentOrderResponseDto`) |
| `POST /api/bills/{id}/payments/mock` | Execute a simulated mock payment against an active reservation | `ExecuteMockPaymentRequest` (`{ paymentTransactionId, paymentMethod, simulateOutcome? }`) | `200 OK` (`PaymentResultDto`) |
| `POST /api/payments/razorpay/verify` | Verify Razorpay Test Mode checkout signature & authoritative capture status | `VerifyRazorpayPaymentRequest` (`{ paymentTransactionId, razorpayOrderId, razorpayPaymentId, razorpaySignature }`) | `200 OK` (`PaymentResultDto`) |
| `GET /api/payments/paged` | Server-side filtered, sorted, and paginated payment transaction history | `PaymentPagedQuery` (`userId?`, `zoneId?`, `billId?`, `status?`, `provider?`, `from?`, `to?`, `search?`, `page`, `pageSize`, `sortBy?`, `sortDir?`) | `200 OK` (`PagedResult<PaymentTransactionDto>`) |
| `GET /api/payments/{id}/receipt/metadata` | Get stored receipt metadata for a `Succeeded` payment | Path: `id` (`PaymentTransactionId`) | `200 OK` (`PaymentReceiptMetadataDto`) / `409 Conflict` if not `Succeeded` |
| `GET /api/payments/{id}/receipt` | Download formatted QuestPDF receipt for a `Succeeded` payment | Path: `id` (`PaymentTransactionId`) | `200 OK` (`application/pdf`) / `409 Conflict` if not `Succeeded` |

- **Supported `provider` values:** `Mock`, `Razorpay` (gated by `Payments:EnableMockProvider`, `Payments:AllowMockInProduction`, and `Payments:EnableRazorpay`; Razorpay strictly requires Test Mode `rzp_test_*` keys and never falls back to `Mock`).
- **Checkout initialization (`POST /api/bills/{id}/payments/order`):** Returns `razorpayKeyId` (`rzp_test_*`) and `gatewayOrderId` (`order_*`) for `Razorpay` orders (never `KeySecret`), or `razorpayKeyId: null` and `MOCK-ORD-*` for `Mock` orders.
- **Verification semantics (`POST /api/payments/razorpay/verify`):**
  - Verifies HMAC-SHA256 (`"{gatewayOrderId}|{gatewayPaymentId}"` with `KeySecret`) in constant time, then retrieves authoritative payment details from Razorpay (`GET /v1/payments/{id}`), validating `id`, `order_id`, `amount`, `currency`, and `status == "captured" && captured == true`.
  - `Succeeded`: Captured and atomically applied to `Bill` (`Paid`, `ReceiptNumber`, `AuditLog`, `PaymentCompleted`). Repeated verify calls return `Succeeded` idempotently.
  - `PendingVerification`: Authorized-but-uncaptured payment or transient upstream Razorpay verification failure (bill remains unpaid).
  - `CapturedUnapplied`: Verified external Razorpay capture that cannot be applied because the bill is already `Paid` or its `TotalAmount` changed (e.g., late fee); capture evidence is preserved for `M07.3` reconciliation.
  - `Failed`: Gateway-reported payment failure (`409` on order/amount/currency mismatch; `400` on invalid signature without mutating the bill).
- **Receipt rules (`S02`):** Generated exclusively from persisted `Succeeded` `PaymentTransactions` and their `Bill` snapshot (`409 payment_receipt_unavailable` for `Created`, `PendingVerification`, `CapturedUnapplied`, `Failed`, `Cancelled`, or `Expired`; `403` for foreign user/zone access; `404` when missing). Contains no card numbers or gateway secrets.
- **Deferred:** `POST /api/payments/razorpay/webhook` (`M14`–`M15` deployment) and frontend checkout/history/receipt UI (`S03`/`S04`).

---

## SignalR Real-Time Invalidation Hub (`M09` — Implemented across `M09.1`–`M09.3`)

- **Hub Route:** `/hubs/mdms` (configured via `SignalR:HubPath`, default `"/hubs/mdms"`).
- **Authentication & Authorization:**
  - Requires an authenticated active MDMS user (`MdmsPolicies.AuthenticatedUser`: `EnterpriseAdmin`, `ZoneAdmin`, or `Consumer`).
  - Browser transports may pass the JWT via `?access_token=<jwt>` on `/hubs/mdms` (strictly restricted to the hub path; rejected on REST endpoints).
  - Connection handshake validates signature, issuer, audience, expiry, `SecurityStamp` fingerprint, active DB status, single role, zone assignment (for `ZoneAdmin`), and `AutoLogoutTimer` via `CurrentUserService`. Connections close on JWT expiration (`CloseOnAuthenticationExpiration = true`).
  - Authenticated clients invoke the hub method `ValidateSession` every 30 seconds. It rereads current account/security/activity state without updating `LastActivityAtUtc`; expired or unauthorized connections are aborted. Reconnects revalidate at the handshake. Client inactivity timers remain a user-experience aid; API and hub checks enforce policy server-side.
- **Server-Assigned Groups (no client-callable join/leave methods):**
  - `role:EnterpriseAdmin`
  - `zone:{zoneId}`
  - `user:{userId}`
- **Client Invalidation Method & Payload (`Invalidate`):**
  ```json
  {
    "eventType": "BillGenerated",
    "scopeType": "User",
    "scopeId": 42,
    "entityId": 108,
    "occurredAtUtc": "2026-12-09T10:15:00Z"
  }
  ```
  - Never includes full entities, financial amounts, readings, or PII; clients must refetch authoritative REST endpoints upon invalidation.
- **Supported Event Types (`RealtimeConstants.EventTypes`):** `ReadingIngested`, `AlertCreated`, `AlertLifecycleChanged`, `CommandStatusChanged`, `BillGenerated`, `BillOverdue`, `PaymentCompleted`, `PaymentFailed`, `NotificationCreated`, `NotificationUpdated`, `PermissionsChanged`.
- **Audience Routing:**
  - `ScopeType = "Enterprise"` -> `role:EnterpriseAdmin`
  - `ScopeType = "Zone"` or `"Meter"` (`ScopeId = zoneId`) -> `role:EnterpriseAdmin`, `zone:{zoneId}`
  - `ScopeType = "User"` (`ScopeId = userId`) -> `user:{userId}` (for `Notification*` and `ReadingIngested`), or `role:EnterpriseAdmin`, `user:{userId}` (for `Bill*`/`Payment*`). `MeterReadingIngestor` emits both `ScopeType = "Meter"` (`ScopeId = zoneId`) and paired `ScopeType = "User"` (`ScopeId = ownerUserId`) reading invalidations.
  - `PermissionsChanged` is sent to authenticated SignalR connections as an invalidation-only event with no grant details; each client refetches its own effective permission data.
- **Integration Notes (`M09.2` / `M09.3`):**
  - **Worker-to-API Bridge (`POST /internal/realtime/invalidate`, `M09.2` — Implemented):**
    - Accepts `RealtimeInvalidationEvent` (`eventType`, `scopeType`, `scopeId`, `entityId`, `occurredAtUtc`, `correlationId`).
    - Authenticated exclusively via `X-MDMS-Internal-Key` (timing-safe comparison against `InternalRealtime:InternalApiKey`; ordinary JWT Bearer tokens are not accepted).
    - Returns `202 Accepted` on valid forward, `400 ValidationProblemDetails` on unsupported/inconsistent event/scope/identifier values, and `401 Unauthorized` (`internal_unauthorized`) on missing, empty, invalid, or unconfigured internal keys.
  - **Frontend Clients (`M09.3` — Implemented):** React (`RealtimeProvider` + `useRealtimeInvalidation`) and Razor (`GET /realtime/access-token` + `mdms-signalr.js`) connect to `/hubs/mdms` using the configured `AllowedOrigins`, handle `"Invalidate"`, and maintain bounded polling fallback (`SignalR:PollingFallbackIntervalSeconds`, default `10`s) while disconnected.

---

## Editable Role-Permissions Matrix (`M10.2` — Implemented)

- **Catalog & Defaults (`RolePermissionCatalog`):**
  - Supported roles: `EnterpriseAdmin`, `ZoneAdmin`, `Consumer`.
  - **EnterpriseAdmin:** `policies.manage` (`true`, **protected**), `permissions.manage` (`true`, **protected**), `billing.generate` (`true`), `billing.tariff.manage` (`true`), `commands.bulk.submit` (`true`), `alerts.acknowledge` (`true`), `alerts.resolve` (`true`), `retention.execute` (`true`), `reports.export` (`true`).
  - **ZoneAdmin (zone-scoped):** `commands.bulk.submit` (`true`), `alerts.acknowledge` (`true`), `alerts.resolve` (`true`), `reports.export` (`true`); `billing.generate`, `billing.tariff.manage`, `policies.manage`, `permissions.manage`, `retention.execute` (`false`, **protected** — cannot be granted).
  - **Consumer (owner-scoped):** `payments.pay` (`true`), `payments.history.view` (`true`), `payments.receipt.download` (`true`), `reports.export` (`true`).
  - Unknown roles, unknown keys, unsupported role-key pairs, duplicate items in a request, and changes to protected rules are rejected with `400 ValidationProblemDetails`.
- **Management Endpoints (`EnterpriseOnly` + `permissions.manage`):**
  - `GET /api/EnterpriseSettings/permissions` → `200 OK` (`RolePermissionMatrixDto`: `roles`, `catalog`, `permissions` with `isGranted`, `defaultGranted`, `isEditable`, `protectionReason`, `updatedByUserId`, `updatedAtUtc`).
  - `PUT /api/EnterpriseSettings/permissions` (`UpdateRolePermissionsRequest`: `{ permissions: [{ roleName, permissionKey, isGranted }] }`) → validates all items before persistence, upserts atomically, preserves unrelated entries, writes `RolePermissions.Update` audit log via `IAuditWriter` (actor, UTC timestamp, `Role:Key(old->new)`), and returns `200 OK` (`RolePermissionMatrixDto`).
- Enterprise and zone policy updates write `EnterpriseSetting.Update` / `ZoneSetting.Update` audit entries in the same persistence unit as successful updates. Zone entries include changed field old/new values; enterprise entries include the effective policy values. Invalid requests do not create success audits. Audit reads remain EnterpriseAdmin-only, filtered/paged through `GET /api/auditlogs/paged`, and can be exported via the Enterprise-scoped report contract.
- **Retention (`A02`):** `POST /api/EnterpriseSettings/retention/run` accepts `{ "dryRun": true }` for a strictly read-only count preview or `{ "dryRun": false }` for actual cleanup. The response reports meter-reading and audit-log counts, preserved old readings, UTC cutoffs, configured day periods, actor, and execution time. `retention.execute` is required. Actual cleanup hard-deletes only meter readings older than the configured cutoff that are outside the active billing month, belong to an already-billed business month, are not the latest reading for their meter, and are not a referenced alert-evaluation reading; all audit-log categories use the configured cutoff with no exemptions. Bills, bill days, payments, and other financial records are never deleted. Successful live runs, including zero-delete runs, update retention metadata and record `Retention.Execute` with aggregate counts only. PostgreSQL transaction-scoped advisory locking prevents concurrent manual/Worker runs; contention returns `409` for manual calls and skips the Worker cycle. Scheduled cleanup defaults off and additionally requires `RetentionScheduler:DestructiveCleanupApproved=true` after M10 sign-off.
- **Effective Permissions & Immediate Propagation:**
  - `GET /api/auth/me`, `POST /api/auth/login` (`AuthUserDto.effectivePermissions`), and `GET /api/profile` (`UserProfileDto.effectivePermissions`) return the current database-backed `Dictionary<string, bool>` for the user's role.
  - `IRolePermissionEvaluator` queries `RolePermissions` per request (no cross-request stale cache or JWT permission claims), so matrix updates take effect on the very next HTTP request. Existing JWTs cannot preserve a revoked grant.
  - A successful matrix update publishes the `PermissionsChanged` SignalR invalidation event without permission values. Authenticated clients refetch `/api/auth/me`; React also refreshes on focus and every 30 seconds, and Razor uses `/permissions/current` on focus and every 15 seconds. Missed events and disconnected clients therefore recover within the bounded polling interval. SignalR delivery is a UI refresh aid; backend checks do not depend on it.
- **Backend Enforcement & Exclusions:**
  - Enforced alongside `[Authorize]` + zone/owner scope in `BillingController` (`billing.generate`), `SettingsWriteService` (`policies.manage`, `billing.tariff.manage`), `MeterCommandService` (`commands.bulk.submit`), `AlertWriteService` (`alerts.acknowledge`, `alerts.resolve`), `PaymentsController` (`payments.pay`), `PaymentReadService` (`payments.history.view`, `payments.receipt.download`), `DocumentExportService` (`reports.export` for reports/audit exports), and `EnterpriseSettingsController` (`permissions.manage`).
  - **Excluded:** `POST /api/payments/razorpay/webhook` (`[AllowAnonymous]` HMAC-authenticated callback) and Worker system jobs (e.g., `MonthlyBillingHostedService` with `actorUserId = null`). Receipt downloads require `payments.receipt.download` plus payment ownership/scope; bill/report exports require `reports.export` plus the existing resource scope. The `retention.execute` permission gates the `A02` manual retention endpoint.
- **Frontend Integration (`M11` / `M12`):**
  - Read `effectivePermissions` from `/api/auth/me` (or `/api/profile`) to gate UI affordances; treat `403 Forbidden` from backend endpoints as authoritative. Permission denial is fail-closed while loading or when a key is absent. React `PermissionButton` and Razor `data-mdms-permission` controls keep actions visible but disabled with the localized permission-denied tooltip; routes and resource scopes remain protected by role/scope authorization.
  - Render the Enterprise Permissions Matrix from `GET /api/EnterpriseSettings/permissions` using `isEditable` and `protectionReason` to disable locked toggles, and submit changes to `PUT /api/EnterpriseSettings/permissions`.

### Permission-to-operation coverage

| Permission key | Protected backend operation | React surface | Razor surface |
|---|---|---|---|
| `billing.generate` | `POST /api/billing/generate` (`BillingController`) | Enterprise Billing generate/preview/detail actions | Enterprise Billing generate/preview controls |
| `billing.tariff.manage` | Enterprise settings tariff writes (`SettingsWriteService`) | Enterprise Settings tariff save | Enterprise Settings tariff save |
| `commands.bulk.submit` | Bulk command submission (`MeterCommandService`) | Enterprise and Zone Meters command actions | Enterprise and Zone Meters command actions |
| `alerts.acknowledge` | Alert acknowledge mutation (`AlertWriteService`) | Enterprise and Zone alert row/modal actions | Enterprise and Zone alert row/modal actions |
| `alerts.resolve` | Alert resolve mutation (`AlertWriteService`) | Enterprise and Zone alert row/modal actions | Enterprise and Zone alert row/modal actions |
| `policies.manage` | Enterprise/zone policy writes (`SettingsWriteService`) | Enterprise Settings policy save | Enterprise Settings policy save |
| `permissions.manage` | `GET/PUT /api/EnterpriseSettings/permissions` (`RolePermissionService`) | Enterprise Settings permission matrix | Enterprise Settings permission matrix |
| `retention.execute` | `POST /api/EnterpriseSettings/retention/run` (`EnterpriseSettingsController`) | Enterprise Settings preview/run actions | Retention operation UI is not implemented in this frontend; the protected endpoint remains server-enforced |
| `reports.export` | Report/audit export operations (`DocumentExportService`) | Enterprise and Zone report/audit exports; bill PDF export | Enterprise and Zone report/audit exports; bill PDF export |
| `payments.pay` | Payment order, mock payment, and Razorpay verification (`PaymentsController`) | Bill payment and checkout submission | Bill payment and checkout submission |
| `payments.history.view` | `GET /api/payments/paged` (`PaymentReadService`) for Consumers | Bills payment-history tab | Bills payment-history section |
| `payments.receipt.download` | Receipt metadata and PDF (`PaymentReadService`) | Receipt view/download controls | Receipt view/download controls, including async-loaded rows |

The capability catalog still determines applicable roles and immutable grants. Actions outside a role's matrix scope are not exposed as permission-grantable capabilities. Permission UI updates are static/build checked; the revocation/restoration backend workflow and existing-token request behavior are exercised by M10 and S02 integration tests. Razor auth-ticket permission claims are covered by a focused unit test.
