# MDMS — Phase 3 Readiness Audit & Baseline (M01)

**Audit Date:** 2026-12-08  
**Branch / Commit Audited:** `feat/phase3-foundation` @ `8274c55` (`fix: fix minor phase 2 bugs and improve enterprise map (#71)`)  
**Audit Scope:** Read-only implementation audit establishing the technical baseline for Phase 3 (`docs/requirements/MDMS_PHASE_3_EXECUTION_PLAN.md`).

> **Evidence Key:** Findings are marked as **Verified** (confirmed via direct file inspection or command execution), **Documented only** (stated in existing docs without independent runtime verification), **Inferred** (concluded from verified code/schema), or **Not verified** (outside read-only audit / awaiting external setup).

---

## 1. Executive Summary

- **Current Implementation Status (Verified):** Phase 2 is functionally complete across `backend/` (`.NET 10`, Clean Architecture, ASP.NET Core Identity + JWT, 18 API controllers, QuestPDF exports, SMTP email, PostgreSQL + EF Core), `frontend-react/` (React 19 + TypeScript + Vite 8), and `frontend-razor/` (`MDMS.Web`, ASP.NET Core MVC + Razor Cookie Auth + typed `HttpClient`). All five requested Phase 2 UX fixes were implemented in commit `8274c55` (with one minor React ESLint regression and a scope nuance on user vs. meter/zone location pickers).
- **Overall Phase 3 Readiness:** **Medium-High (Strong Foundation, Clear Schema/Test Gaps).** The existing Clean Architecture, database-backed authorization (`ICurrentUserService` / `CurrentUserService`), `IAuditWriter`, QuestPDF (`DocumentExportService`), `IEmailService`, `EnterpriseSetting`/`ZoneSetting` tables, and shared frontend `DataTable`/chart/notification infrastructure are directly reusable. However, **Phase 3 cannot start feature integration until M02 resolves key schema gaps** (most notably `Bills` being keyed by `UserId` instead of `MeterId`, and missing `PaymentTransactions`, `BulkCommandRequests`/`MeterCommands`, alert rule/lifecycle metadata, and notification delivery tracking).
- **Most Important Reusable Foundations:**
  - **Auth & Security:** ASP.NET Core Identity (`User : IdentityUser<int>`), `JwtTokenService`, `CurrentUserService` (database-backed per-request validation + `AutoLogoutTimer` enforcement via `LastActivityAtUtc`), `MdmsPolicies`, `AuthorizationScopeHelper`, React `apiClient` (`src/services/http.ts`), and Razor `MdmsBearerTokenHandler` + `MdmsAuthTicketHelper`.
  - **Domain & Reporting:** Cumulative `MeterReading.ReadingValue` + interval `MeterReading.Consumption` with `UQ_MeterReadings_Time` deduplication; `DashboardReadService`, `AnalyticsReadService`, `ReportReadService`, and `DocumentExportService` (QuestPDF + RFC 4180 CSV).
  - **Settings & Audit:** `EnterpriseSetting` (retention, `AutoLogoutTimer`, `TimeZone`, `Currency`, channel toggles), `ZoneSetting` (4 alert thresholds + channel toggles), and `AuditWriter` (transactional + independent failure-safe `WriteIndependentAsync`).
- **Significant Gaps & Blockers:**
  1. **React ESLint & Test Baseline (Verified):** `npm run lint` in `frontend-react` currently fails with **3 ESLint errors** (in `EnterpriseZoneMap.tsx` and `LocationPickerMap.tsx` from commit `8274c55`), and `frontend-react/package.json` has **no test runner or automated UI tests** yet.
  2. **Backend Seed Repeatability Test Failure (Verified):** `MDMS.Tests.M02IdentitySchemaTests.Seed_IsRepeatable_AndDoesNotResetPasswordsOrDuplicateData` failed during `dotnet test` (`Assert.False()` expected `false`, got `true`).
  3. **Schema Mismatches for Phase 3 (Verified):** `Bills` has `UQ_Bills_User_Month` (`UserId`, `BillingMonth`) with **no `MeterId`**, no tariff breakdown columns (`EnergyCharge`, `FixedCharge`, `TaxAmount`, `LateFee`, `TariffMode`), and seeded due dates use the **15th** instead of the official **12th** of the following month. No `PaymentTransactions`, `BulkCommandRequests`, or `MeterCommands` tables exist.
  4. **Missing Infrastructure Projects (Verified):** No `MDMS.Worker`, no RabbitMQ client/broker configuration, no SignalR hub/client, and no `Dockerfile` / `docker-compose.yml` exist yet.
  5. **External Onboarding (Not verified / Pending):** Razorpay Test Mode credentials and SMS provider (India DLT/template approval) are not configured.
- **Recommended Immediate Next Steps:**
  1. Fix the 3 React ESLint errors and the `M02IdentitySchemaTests` seed-repeatability regression before tagging the clean Phase 2 baseline (`G0`).
  2. Execute **M02** to publish the EF Core migration(s) and shared DTO/event contracts (`Bills` meter-level extension, `PaymentTransactions`, `BulkCommandRequests`/`MeterCommands`, `Alert` rule/lifecycle fields, `Notification` delivery tracking, `ISmsSender`, `IMeterReadingIngestor`, SignalR invalidation payloads) to unblock Aroma (`A01`–`A03`) and Sai Varsha (`S01`–`S02`).

---

## 2. Current Architecture

### 2.1 Solution & Project Structure (Verified)
There is no `.sln` / `.slnx` file at the repository root; projects are built individually or via project references:

| Project / Path | Target / Stack | Role & Dependency Boundaries |
|---|---|---|
| `backend/MDMS.Domain/MDMS.Domain.csproj` | `net10.0` | Entities (`Entities/`), constants (`MdmsRoles`). References `Microsoft.Extensions.Identity.Stores` (`10.0.0`). |
| `backend/MDMS.Application/MDMS.Application.csproj` | `net10.0` | `DTOs/`, `Interfaces/`, `Exceptions/`, `Configuration/` (`MdmsPolicies`, `JwtOptions`, `SmtpOptions`, `CorsOptions`, `FrontendUrlOptions`). References `MDMS.Domain` only. |
| `backend/MDMS.Infrastructure/MDMS.Infrastructure.csproj` | `net10.0` | `Persistence/` (`MdmsDbContext`, `MdmsDbSeeder`, `MdmsSeedValidator`), `Migrations/`, `Identity/`, `Services/`. References `MDMS.Application`, `MDMS.Domain`, `Microsoft.AspNetCore.App`, `Npgsql.EntityFrameworkCore.PostgreSQL` (`10.0.0`), `Microsoft.AspNetCore.Identity.EntityFrameworkCore` (`10.0.0`), `Microsoft.AspNetCore.Authentication.JwtBearer` (`10.0.0`), `QuestPDF` (`2026.9.2`). |
| `backend/MDMS.API/MDMS.API.csproj` | `net10.0` (Web) | `Program.cs`, 18 `Controllers/`, `Middleware/` (`ExceptionHandlingMiddleware`), `OpenApi/`. References `MDMS.Application`, `MDMS.Infrastructure`, `Microsoft.AspNetCore.OpenApi`, `Swashbuckle.AspNetCore.SwaggerUI`. |
| `backend/MDMS.Tests/MDMS.Tests.csproj` | `net10.0` | xUnit (`2.9.3`) + `Microsoft.AspNetCore.Mvc.Testing` (`10.0.0`). References `MDMS.API`, `MDMS.Application`. |
| `frontend-razor/MDMS.Web/MDMS.Web.csproj` | `net10.0` (Web MVC) | MVC `Controllers/` (8), `Services/ApiClient/`, `Services/Auth/`, `Services/Navigation/`, `ViewModels/`, `Views/`, `Resources/`. No direct DB or `MDMS.*` backend project references. |
| `frontend-react/` | React `19.3.1`, TS `~6.0.3`, Vite `8.3.6` | Feature-sliced (`auth`, `end-user`, `zone`, `enterprise-admin`), Axios `1.21.1`, Recharts `3.11.3`, Tailwind v4, i18next. |

### 2.2 DI, Configuration & Runtime Patterns (Verified)
- **DI Registration:** `backend/MDMS.Infrastructure/DependencyInjection.cs` (`AddInfrastructure`) registers `MdmsDbContext` (Npgsql), ASP.NET Core Identity (`AddIdentityCore<User>`), `TimeProvider.System`, `IAuditWriter`, identity services, and all read/write/export services as `Scoped`.
- **Configuration Validation:** `backend/MDMS.API/Program.cs` uses `.AddOptions<T>().Bind(...).Validate(...).ValidateOnStart()` for `CorsOptions`, `JwtOptions`, `SmtpOptions`, and `FrontendUrlOptions`. `ConnectionStrings:DefaultConnection` is required at startup (`DependencyInjection.cs`).
- **CLI Operational Modes:** `Program.cs` supports `--seed`, `--refresh-seed-readings`, and `--verify-seed` CLI flags (with Production environment guards on seed mutation).
- **Hosted Services / Background Jobs / External Integrations:**
  - **None** exist in `MDMS.API` or `MDMS.Infrastructure` (`IHostedService` / `BackgroundService` is unused).
  - **SmtpEmailService** (`System.Net.Mail.SmtpClient`) is the only external transport; in `Development`, unconfigured SMTP returns `EmailDeliveryStatuses.SimulatedInDevelopment`.
  - **Docker / RabbitMQ / SignalR:** No `Dockerfile`, `docker-compose.yml`, RabbitMQ packages, or SignalR hubs exist in the repository.
- **Integration Fit for Phase 3:**
  - `MDMS.Worker` can reference `MDMS.Application` and `MDMS.Infrastructure` directly (reusing `AddInfrastructure` or a shared persistence/domain registration) without restructuring `MDMS.Domain`/`MDMS.Application`.
  - SignalR Hub belongs in `MDMS.API` (sharing `JwtBearer` + `CurrentUserService` auth); `MDMS.Worker` must notify `MDMS.API` over an authenticated internal HTTP endpoint or persisted/brokered event because it runs out-of-process.

---

## 3. Database Baseline

Inspected in `backend/MDMS.Domain/Entities/` and `backend/MDMS.Infrastructure/Persistence/MdmsDbContext.cs` (5 applied migrations through `20261208072303_AddMeterCoordinates`).

### 3.1 Existing Entities Relevant to Phase 3 (Verified)

| Entity (`Table`) | Key Fields & Types | Keys, FKs & Unique Indexes | Status / Lifecycle & Business Invariants | Phase 3 Limitations & Disposition |
|---|---|---|---|---|
| `User` (`Users`) | `Id` (`UserId`, `int`), `ZoneId` (`int?`), `FullName`, `Email`, `PhoneNumber` (`Phone`, `varchar(15)`), `Status`, `LastActivityAtUtc` | PK `UserId`; `UQ_Users_UserId_ZoneId`; unique `Email` & `NormalizedEmail`; `UQ_AspNetUserRoles_UserId` (single role invariant) | `Status IN ('Active','Deactivated','Pending')`; `ZoneAdmin` requires `ZoneId` | **Reuse.** `Phone` max length is 15 (`varchar(15)`); sufficient for `+91XXXXXXXXXX` (13 chars) if formatted cleanly. |
| `Zone` (`Zones`) | `ZoneId` (`int`), `ZoneName`, `Location`, `Pincode`, `Latitude`/`Longitude` (`decimal(9,6)`), `Status`, `AdminUserId` | PK `ZoneId`; FK `AdminUserId -> Users` | `Status IN ('Active','Deactivated')` | **Reuse.** Note: `ZoneWriteService.CreateAsync` does not auto-create `ZoneSetting` (verified via `--verify-seed`: 5 Zones vs 4 ZoneSettings). |
| `Meter` (`Meters`) | `MeterId` (`int`), `OwnerUserId`, `ZoneId`, `MeterNumber` (`varchar(50)`), `Latitude`/`Longitude` (`decimal(9,6)`), `Status`, `TariffCategory`, `LastReading` (`decimal(12,2)`) | PK `MeterId`; unique `MeterNumber`; FK `OwnerUserId -> Users` | `Status IN ('Active','Deactivated','Pending')`; composite owner-zone integrity enforced in services; customers can own **multiple meters** (12 multi-meter customers in seed) | **Reuse.** Add index on `(ZoneId, Status)` if needed for bulk/simulator queries. |
| `MeterReading` (`MeterReadings`) | `ReadingId` (`long`), `MeterId` (`int`), `ReadingTime` (`DateTime` UTC), `ReadingValue` (`decimal(12,2)`), `Consumption` (`decimal(12,2)?`), `Source` (`varchar(50)`), `Notes` | PK `ReadingId`; `UQ_MeterReadings_Time (MeterId, ReadingTime)`; FK `MeterId -> Meters` | **Cumulative + Interval hybrid:** `ReadingValue` is cumulative kWh; `Consumption` is interval kWh delta; `Source` in `SmartMeter`, `Manual`, `Estimated` | **Reuse.** Needs descending/range index on `(MeterId, ReadingTime DESC)` for fast latest-reading & retention queries. |
| `Bill` (`Bills`) | `BillId` (`int`), `UserId` (`int`), `BillingMonth` (`DateOnly`), `TotalAmount` (`decimal(12,2)`), `DueDate` (`DateOnly`), `Status`, `PaidOn` (`DateOnly?`), `CreatedAt` | PK `BillId`; **`UQ_Bills_User_Month (UserId, BillingMonth)`**; FK `UserId -> Users` | `Status IN ('Paid','Pending','Overdue')` | **Extend (Breaking Gap).** Keyed by `UserId` instead of `MeterId`; lacks `MeterId`, `EnergyCharge`, `FixedCharge`, `TaxAmount`, `LateFee`, `TariffMode`, `TariffSnapshotJson`, `Currency`, `GeneratedAtUtc`. Seeded `DueDate` is 15th (not 12th). |
| `BillDay` (`BillDays`) | `BillDayId` (`int`), `BillId` (`int`), `ReadingDate` (`DateOnly`), `MeterReading` (`decimal(12,2)`), `Consumption` (`decimal(12,2)`), `Cost` (`decimal(12,2)`) | PK `BillDayId`; `UQ_BillDays_Date (BillId, ReadingDate)`; FK `BillId -> Bills` | Daily costs sum to `Bill.TotalAmount` (within `0.01` in seed) | **Reuse / Extend.** Needs clear allocation of fixed charge/tax/rounding remainder so daily sum reconciles with slab `Bill.TotalAmount`. |
| `Alert` (`Alerts`) | `AlertId` (`int`), `ZoneId` (`int`), `MeterId` (`int?`), `Title`, `Description`, `Severity`, `Status`, `CreatedAt` | PK `AlertId`; FKs `ZoneId -> Zones`, `MeterId -> Meters` | `Severity IN ('Critical','Warning','Info')`; `Status IN ('Open','Acknowledged','Resolved')` | **Extend.** Missing `RuleType`, `ObservedValue`, `ThresholdValue`, `AcknowledgedByUserId`/`At`, `ResolvedByUserId`/`At`, `ResolutionNote`, and partial unique index for one unresolved alert per `(MeterId, RuleType)`. |
| `ZoneSetting` (`ZoneSettings`) | `SettingId`, `ZoneId`, `HighConsumptionThreshold` (`decimal(12,2)`), `LowConsumptionThreshold` (`decimal(12,2)`), `AbnormalReadingFrequency` (`int?`), `InactiveMeterDuration` (`int?`), `EmailNotifications`, `Smsnotifications` | PK `SettingId`; unique `ZoneId` | Seeded defaults: High `25.00`, Low `2.00`, AbnormalFreq `3`, InactiveDays `30` | **Reuse.** Clarify units/window semantics (e.g., daily vs. reading interval for `25.00` kWh, `3` readings/day or gap). |
| `Notification` (`Notifications`) | `NotificationId` (`int`), `UserId` (`int`), `Title`, `Message`, `Type` (`varchar(50)`), `IsRead` (`bool`), `CreatedAt` | PK `NotificationId`; FK `UserId -> Users` | Types in seed: `Billing`, `Payment`, `HighConsumption`, `Maintenance` | **Reuse + Add Delivery Entity.** Lacks event/idempotency key (`EventId`) and per-channel delivery tracking (`NotificationDeliveries` for InApp/Email/SMS status, provider message ID, retry count). |
| `UserNotificationPreference` | `PreferenceId`, `UserId`, `EmailNotifications` (`true`), `Smsnotifications` (`false`), `PreferredTheme`, `PreferredLanguage`, `UpdatedAt` | PK `PreferenceId`; unique `UserId` | Auto-created on demand in `NotificationOperationsService` | **Reuse.** |
| `EnterpriseSetting` (`EnterpriseSettings`) | `SettingId`, `DataRetentionPeriod` (`365`), `AutoLogoutTimer` (`15`), `AuditLogRetention` (`180`), `TimeZone` (`Asia/Kolkata`), `DefaultLanguage`, `Currency` (`INR`), `EmailNotifications`, `Smsnotifications` | PK `SettingId` | Single global configuration row | **Extend** if storing enterprise-wide `TariffMode` (`Slab`/`Fixed`), `FixedTariffRate`, or `PermissionMatrix` settings. |
| `AuditLog` (`AuditLogs`) | `LogId` (`long`), `UserId` (`int?`), `Action` (`150`), `Resource` (`150`), `Status` (`30`), `Details` (`500`), `Timestamp` | PK `LogId`; FK `UserId -> Users` | Supports system/anonymous (`UserId == null`) and actor entries | **Reuse.** |

### 3.2 Missing Phase 3 Entities (Verified)
- **Payments:** No `PaymentTransaction` or `PaymentAttempt` table exists.
- **Bulk Meter Commands:** No `BulkCommandRequest` or `MeterCommand` table exists.
- **Permissions Matrix (Extra):** No `RolePermission` / policy-override table exists.

### 3.3 Reading, Consumption & Retention Semantics (Verified)
- **Seeded Data Volume (Verified via `--verify-seed`):** `Zones=5`, `ZoneAdmins=5`, `Consumers=52`, `EnterpriseAdmins=1`, `Meters=61`, `Bills=576`, `BillDays=17520`, `MeterReadings=56700`, `Alerts=24`, `Notifications=24`, `AuditLogs=87`.
- **Hourly vs. Daily Rollups:** `MdmsDbSeeder` seeds daily readings (`23:59 UTC`) for all meters and 24-hour readings (`00:00`–`23:00 UTC`) for 12 demo meters over 120 days. `ReportingTimeHelper.DeduplicateHourlyAndDailyRollups` prevents double-counting when both exist for the same meter/day.
- **Retention Dependencies:** `Bill` (`UserId`) and `BillDay` (`BillId`) have `DeleteBehavior.ClientSetNull` FKs; `MeterReadings` has `DeleteBehavior.ClientSetNull` to `Meters`. Deleting `MeterReadings` does not cascade-delete `Bills`/`BillDays`, but `AuditLog` / `MeterReading` retention must preserve boundary readings needed for active billing periods and financial snapshots.

---

## 4. Backend Implementation and API Baseline

### 4.1 Module Readiness Summary (Verified)

| Module | Responsible Classes & Key Routes | Current State | Phase 3 Gaps & Extension Points |
|---|---|---|---|
| **Meter Readings & Analytics** | `MeterReadingsController` (`/api/meterreadings`, `/paged`, `/{id}`, `/meter/{meterId}`), `AnalyticsController`, `DashboardsController`, `AnalyticsReadService`, `DashboardReadService`, `ReportingTimeHelper` | **Complete for Reads** | No reading ingestion write service (`IMeterReadingIngestor`); `ReportingTimeHelper` & `DashboardReadService` hardcode `Asia/Kolkata` instead of reading `EnterpriseSetting.TimeZone`. |
| **Billing & Tariff** | `BillsController` (`/api/bills`, `/paged`, `/{id}`, `/{id}/details`, `/{id}/pdf`, `/user/{userId}`), `BillDaysController`, `BillingReadingReadServices`, `DocumentExportService` | **Read + PDF Only** | No `ITariffCalculator`, no `POST /api/billing/generate`, no overdue/late-fee job, no `Bill` PDF breakdown for separate fixed/tax/late-fee lines. `DashboardReadService` reads `Bills` for End-user only (not Zone/Enterprise totals). |
| **Payments** | None | **Missing** | Need `IPaymentGateway` (Mock + Razorpay Test Mode), `PaymentsController` (create order, mock pay, verify checkout, webhook, history, receipt PDF via `DocumentExportService`). |
| **Alerts & Thresholds** | `AlertsController` (`/api/alerts`, `/paged`, `/{id}`, `/zone/{zoneId}`, `/{id}/acknowledge`, `/{id}/resolve`, `/{id}/status`), `ZoneSettingsController`, `AlertWriteService`, `SettingsWriteService` | **Partial (Read + Manual Lifecycle)** | Manual `Open -> Acknowledged -> Resolved` transitions and audit logging exist in `AlertWriteService`. Missing automated 4-rule evaluation engine (`A01`), inactivity scan job, and unresolved deduplication. |
| **Notifications & Email** | `NotificationsController` (`/api/notifications`, `/paged`, `/latest`, `/unread-count`, `/{id}/read`, `/read-all`, `/preferences`), `NotificationOperationsService`, `SmtpEmailService` | **Partial (In-App Read/Prefs + Account Email)** | `SmtpEmailService` only has `SendAccountSetupEmailAsync` & `SendPasswordResetEmailAsync`. Missing generic/templated email dispatch, automated event-driven notification service (`S01`), and `ISmsSender` (`M08`). |
| **Meters & Bulk Ops** | `MetersController` (`/api/meters`, `/paged`, `/export`, `/bulk-deactivate`, `/{id}/details`), `MeterWriteService`, `MeterExportAndBulkService` | **Complete for CRUD + Sync Deactivate** | `BulkDeactivateAsync` provides a reusable batch-validation & `IAuditWriter` pattern, but executes synchronously. Missing async `BulkCommandRequests` + RabbitMQ publisher + `MDMS.Worker`. |
| **Enterprise Settings & Audit** | `EnterpriseSettingsController` (`/current`, `PUT`), `AuditLogsController` (`/paged`, `/export` CSV/PDF), `AuditWriter`, `SettingsWriteService` | **Partial (CRUD + Export)** | Settings are stored and validated, and `AutoLogoutTimer` is enforced in `CurrentUserService`. Missing automated retention cleanup job (`A02`), localization enforcement across services, and permissions matrix (`M10`). |
| **Auth & Security** | `AuthController` (`/login`, `/me`, `/logout`, `/activity`, `/forgot-password`, `/reset-password`, `/setup-password`), `CurrentUserService`, `JwtTokenService`, `AccountProvisioningService` | **Complete** | Reusable as-is. `POST /api/auth/activity` updates `LastActivityAtUtc`. |

### 4.2 Security Considerations for Phase 3 (Verified / Inferred)
- **SignalR Auth (`M09`):** `Program.cs` uses `JwtBearerDefaults.AuthenticationScheme` with `CurrentUserService.ResolveAndCacheAsync` in `OnTokenValidated`. SignalR browser clients cannot send `Authorization` headers on WebSocket upgrades and require `OnMessageReceived` handling for `?access_token=` on the hub path **without logging query strings**.
- **Worker Context (`M03`/`M04`):** `ICurrentUserService.GetRequiredUser()` throws `UnauthorizedAccessException` when no HTTP user exists. Background jobs and Worker services must **not** call request-scoped user-bound write services without either a dedicated system/worker service boundary or explicit actor-less `IAuditWriter` (`ActorUserId = null`).
- **Razorpay Webhooks (`M07`):** `FallbackPolicy` in `Program.cs` requires an authenticated JWT user on all endpoints by default. Any Razorpay webhook endpoint must use `[AllowAnonymous]` and authenticate strictly via HMAC-SHA256 signature verification against the raw request body.

---

## 5. Frontend Functional Inventory and Parity

### 5.1 Enterprise Admin Inventory (Verified)

| Feature | React (`frontend-react/`) | Razor (`frontend-razor/MDMS.Web/`) | Parity & Phase 3 Readiness |
|---|---|---|---|
| **Dashboard & Analytics** | **Backend-integrated** (`EnterpriseDashboard.tsx`, `EnterpriseConsumptionHeatmap.tsx`) | **Backend-integrated** (`Enterprise/Dashboard.cshtml`) | **Parity.** Needs live updates (SignalR) and real billing/financial totals (`M11`). |
| **Geographical Zone Map** | **Backend-integrated** (`EnterpriseZoneMap.tsx` + meter drill-down) | **Backend-integrated** (`enterprise-zone-map.js` + meter drill-down) | **Parity.** Uses `customerCount`; needs live critical alert rollups (`M11`). |
| **Zones & Users CRUD** | **Backend-integrated** (`EnterpriseZones.tsx`, `EnterpriseUsers.tsx`) | **Backend-integrated** (`Enterprise/Zones.cshtml`, `Users.cshtml`) | **Parity.** Both support inline Create Zone Admin + `LocationPickerMap`. |
| **Meters & Bulk Ops** | **Backend-integrated** (`EnterpriseMeters.tsx` + bulk deactivate) | **Backend-integrated** (`Enterprise/Meters.cshtml` + bulk deactivate) | **Parity.** Needs bulk command submission/tracking UI (`M11`). |
| **Alerts** | **Backend-integrated** (`EnterpriseAlerts.tsx`: list + ack/resolve) | **Backend-integrated** (`Enterprise/Alerts.cshtml`: list + ack/resolve) | **Parity.** Needs rule/severity context & live updates (`M11`). |
| **Enterprise Settings / Policies** | **Backend-integrated** (`EnterpriseSettings.tsx`: retention, timeout, tz, lang, currency, channels) | **Backend-integrated** (`Enterprise/Settings.cshtml`) | **Parity.** Needs billing/tariff config, retention dry-run/run trigger, and permissions matrix (`M12`). |
| **Billing Management** | **Missing** (No Enterprise billing/generate page) | **Missing** (No Enterprise billing/generate page) | **Missing in both.** Needs `M12` Enterprise billing generation & tariff UI. |
| **Audit Logs & Reports** | **Backend-integrated** (`EnterpriseAuditLogs.tsx`, `EnterpriseReports.tsx`, CSV/PDF) | **Backend-integrated** (`Enterprise/AuditLogs.cshtml`, `Reports.cshtml`, CSV/PDF) | **Parity.** Ready for Phase 3 audit events. |

### 5.2 Zone Admin Inventory (Verified)

| Feature | React (`frontend-react/`) | Razor (`frontend-razor/MDMS.Web/`) | Parity & Phase 3 Readiness |
|---|---|---|---|
| **Zone Dashboard & Meter Details** | **Backend-integrated** (`ZoneDashboardPage.tsx`, `ZoneMeterDetailsPage.tsx`) | **Backend-integrated** (`Zone/Dashboard.cshtml`, `MeterDetails.cshtml`) | **Parity.** Needs live updates and real Zone bill totals (`A04`). |
| **Meters & Bulk Selection** | **Backend-integrated** (`ZoneMetersPage.tsx`: multi-select + bulk deactivate + CSV) | **Backend-integrated** (`Zone/Meters.cshtml`: multi-select + bulk deactivate + CSV) | **Parity.** Multi-select table ready to wire `Ping` / `Latest Reading` bulk commands (`A05`). |
| **Alerts & Threshold Settings** | **Backend-integrated** (`ZoneAlertsPage.tsx`, `ZoneSettingsPage.tsx`) | **Backend-integrated** (`Zone/Alerts.cshtml`, `Zone/Settings.cshtml`) | **Parity.** Needs rule-specific context, live rollups, and auto-generated alerts (`A04`). |
| **Zone Reports** | **Backend-integrated** (`ZoneReportsPage.tsx`, CSV/PDF) | **Backend-integrated** (`Zone/Reports.cshtml`, CSV/PDF) | **Parity.** |
| **Zone Billing View** | **Missing** | **Missing** | **Missing in both** (optional/scoped Zone billing view per `A04`/`M06`). |

### 5.3 End-User / Consumer Inventory (Verified)

| Feature | React (`frontend-react/`) | Razor (`frontend-razor/MDMS.Web/`) | Parity & Phase 3 Readiness |
|---|---|---|---|
| **Dashboard & Meter Data** | **Backend-integrated** (`Dashboard.tsx`, `MeterDataPage.tsx`) | **Backend-integrated** (`EndUser/Dashboard.cshtml`, `MeterData.cshtml`) | **Parity.** Needs live updates (`S03`). |
| **Bills & Bill Details** | **Backend-integrated** (`BillsPage.tsx`, `BillDetailsPage.tsx`, Bill PDF download) | **Backend-integrated** (`EndUser/Bills.cshtml`, `BillDetails.cshtml`, Bill PDF download) | **Parity.** Needs charge breakdown (energy/fixed/tax/late fee) (`S03`). |
| **Payments & Payment History** | **Placeholder only** (`Pay Now` button is `disabled` with `paymentFutureRelease` tooltip; no history page) | **Placeholder only** (`Pay Now` button is `disabled` with `EndUser_PaymentFutureRelease` tooltip; no history page) | **Missing in both.** Needs `S04` Checkout + Mock mode + Payment History + Receipt PDF. |
| **Alerts & Notifications** | **Backend-integrated** (`AlertsPage.tsx` handles notifications + prefs; header bell) | **Backend-integrated** (`Notifications/Index.cshtml`, `EndUser/Alerts.cshtml`; header bell) | **Parity.** Needs live unread count refresh (`S01`/`M09`) and consumer meter-alert visibility (`S03`). |
| **Profile & Notification Prefs** | **Backend-integrated** (`ProfilePage.tsx`) | **Backend-integrated** (`Profile/Index.cshtml`) | **Parity.** |

---

## 6. Reusable Infrastructure and Shared Components

- **Backend:**
  - `CurrentUserService` / `ICurrentUserService` & `AuthorizationScopeHelper` (role, zone, and owner scoping).
  - `IAuditWriter` / `AuditWriter` (both transactional `Add` and failure-isolated `WriteIndependentAsync`).
  - `DocumentExportService` (`QuestPDF` Community license already configured; reusable for payment receipt PDFs in `S02`).
  - `PagedQuery` / `PagedResult<T>` & `ControllerMutationExtensions` (`ToActionResult`, `ToCreatedResult`).
  - `SmtpEmailService` (`IEmailService` + `SmtpOptions` validation).
- **React (`frontend-react/`):**
  - `apiClient` (`src/services/http.ts`) with single-flight `401` handling, `ApiError` normalization, and `AuthProvider` (`AutoLogoutTimer` activity tracking + `/api/auth/activity` heartbeat).
  - Shared UI (`src/shared/components/`): `DataTable`, `ChartCard`, `ConfirmDialog`, `Modal`, `StatusBadge`, `StatCard`, `PageHeader`, `TimeRangeToggle`, `EmptyState`, `Loader`, `LocationPickerMap`, `src/shared/utils/chartContext.ts`, and `sonner` toasts.
- **Razor (`frontend-razor/MDMS.Web/`):**
  - `IMdmsApiClient` / `MdmsApiClient` + `MdmsBearerTokenHandler` + `MdmsAuthTicketHelper` (`OnValidatePrincipal` syncs role/zone/status/inactivity with `/api/auth/me`).
  - `wwwroot/js/mdms-data-table.js` + `Components/_AsyncTableRegion` (`X-MDMS-Table-Partial: 1` async table contract).
  - `wwwroot/js/mdms-charts.js`, `Helpers/ChartContextHelper.cs`, `wwwroot/js/enterprise-zone-map.js`, `wwwroot/js/location-picker-map.js`, `RoleNavigationNotificationFilter` (server-side unread badge).

---

## 7. Existing Functionality Fixes

All five Phase 2 fixes were targeted in commit `8274c55`. Verification status:

1. **Map location selection & location search + zone-to-meter drill-down:**
   - **Status:** **Partially Verified (Scope Nuance + Lint Error).**
   - **Evidence:** `LocationPickerMap.tsx` (React) and `location-picker-map.js` (Razor) implement Nominatim search + click-to-pick coordinates on **Zones** (`EnterpriseZones.tsx`, `Zones.cshtml`) and **Meters** (`MeterFormModal.tsx`, `Zone/Meters.cshtml`), backed by `20261208072303_AddMeterCoordinates.cs`. Both `EnterpriseZoneMap.tsx` and `enterprise-zone-map.js` implement zone-to-meter drill-down.
   - **Gap:** `EnterpriseUsers` / `CustomerFormModal` does not have a location picker (Users have no `Latitude`/`Longitude` columns in PostgreSQL; coordinates live on `Zones` and `Meters`). Also `LocationPickerMap.tsx` has 2 ESLint errors (`react-hooks/refs`, `react-hooks/set-state-in-effect`) and `EnterpriseZoneMap.tsx` has 1 ESLint error (`react-hooks/set-state-in-effect`). **Non-blocking for M02, must be fixed before G0/M13.**
2. **Improved chart UX (date ranges, aggregation periods, units, comparison context):**
   - **Status:** **Verified Complete.**
   - **Evidence:** `frontend-react/src/shared/utils/chartContext.ts` and `frontend-razor/MDMS.Web/Helpers/ChartContextHelper.cs` render explicit date ranges, granularity, `kWh` units, and previous-period comparison summaries across dashboards and reports.
3. **Automatic filter application and report refresh:**
   - **Status:** **Verified Complete.**
   - **Evidence:** `ZoneReportsPage.tsx`, `EnterpriseReports.tsx`, `MeterDataPage.tsx`, `mdms-data-table.js`, `Zone/Reports.cshtml`, and `Zone/Meters.cshtml` auto-apply filters and refresh without manual Apply clicks.
4. **Removal of redundant generic user count from zone map tooltips:**
   - **Status:** **Verified Complete.**
   - **Evidence:** `EnterpriseZoneMap.tsx:226` and `enterprise-zone-map.js:52` display `zone.customerCount` (consumers) only, not generic `userCount`.
5. **Razor Add Zone workflow parity with React (including Create Zone Admin form):**
   - **Status:** **Verified Complete.**
   - **Evidence:** `EnterpriseController.cs:364` and `Views/Enterprise/Zones.cshtml` support inline `ZoneAdminInlineApiRequest` creation alongside `LocationPickerMap`.

---

## 8. Phase 3 Readiness and Execution Plan Mapping

| Task ID / Module | Existing foundation | Required changes | Dependencies / blockers | Readiness |
|---|---|---|---|---|
| **M01** (Baseline) | Phase 2 codebase + `8274c55` | Fix 3 React ESLint errors & `M02IdentitySchemaTests` seed test; tag baseline | None | **Near Ready** |
| **M02** (Schema & Contracts) | `MdmsDbContext`, 5 migrations, DTOs | Add `Bill.MeterId` + charge/tariff fields, `PaymentTransactions`, `BulkCommandRequests`/`MeterCommands`, `Alert` rule/lifecycle fields, `NotificationDelivery`, contracts | M01 | **Ready to Start** |
| **M03** (RabbitMQ & Worker) | `DependencyInjection.cs` | Create `backend/MDMS.Worker`, RabbitMQ producer/consumer, scheduler hosting | M02 | **Not Started** |
| **M04** (Bulk Commands) | `MetersController`, `MeterExportAndBulkService` pattern | Persist batches/commands, publish to RabbitMQ, Worker Ping/LatestReading handlers, status APIs | M02, M03 | **Not Started** |
| **M05** (Simulator & Ingestion) | `MeterReadings` (cumulative + interval), `AnalyticsReadService` | Simulator job/script, `IMeterReadingIngestor`, reading-committed event, last-sync/windowed queries | M02, M03 | **Not Started** |
| **M06** (Tariff & Billing) | `Bills`, `BillDays`, `BillsController`, `DocumentExportService` | Pure `ITariffCalculator` (slab + fixed), `POST /api/billing/generate`, monthly + overdue jobs, `Bill` schema migration | M02, M05 (readings) | **Blocked on M02** |
| **M07** (Payments & Razorpay) | None | `IPaymentGateway` (Mock + Razorpay Test Mode), order/verify/webhook, `PaymentTransactions` | M02, M06, Razorpay keys | **Blocked on M02 + Keys** |
| **M08** (SMS Transport) | `User.PhoneNumber` (`varchar(15)`), `SmtpEmailService` pattern | `ISmsSender`, simulated adapter, real provider adapter | M02, SMS/DLT approval | **Blocked on Provider** |
| **M09** (SignalR Live) | `JwtBearer` + `CurrentUserService` | `MdmsHub`, Worker-to-API bridge, React/Razor SignalR clients + polling fallback | M02, M04/M05 | **Not Started** |
| **M10** (Policies & Audit) | `AuditWriter`, `EnterpriseSetting`, `AutoLogoutTimer` enforcement | Audit hooks for new flows, dynamic `TimeZone`/`Currency` formatting, permissions matrix | M02, M06/M07 | **Partial** |
| **A01** (Alert Engine) | `Alerts`, `ZoneSettings`, `AlertWriteService` | 4-rule evaluator on committed readings + inactivity job, unresolved dedup, rollups; fix missing `ZoneSetting` on new zones | M02, M05 | **Ready for Design** |
| **A02** (Retention) | `EnterpriseSetting` retention fields | Scheduled/manual cleanup job with dry-run & financial/audit preservation | M02, M10 | **Not Started** |
| **A03** (Docker & Compose) | `MDMS.API`, `MDMS.Web`, `frontend-react` | Dockerfiles (`Web`, `API`, `Worker`, `React`) + `docker-compose.yml` (5 services + React) | M01 paths, M03 | **Ready for Skeleton** |
| **S01** (Notifications) | `Notifications`, `UserNotificationPreferences`, `SmtpEmailService` | Event-driven orchestrator, `NotificationDeliveries`, email templates, due reminders | M02, M08 (for real SMS) | **Ready for Design** |
| **S02** (Receipts & History) | `DocumentExportService` (QuestPDF) | Scoped payment history query + receipt PDF endpoint | M02, M07 | **Ready for Contract** |
| **M11–M12, A04–A05, S03–S04** (UIs) | Existing React & Razor pages, `DataTable`, charts | Wire billing, checkout/mock pay, bulk commands, live alerts, policies, SignalR | Respective backend gates | **Blocked on G1–G6** |
| **M13–M15, A06, S05** (QA & Deploy) | `MDMS.Tests`, `npm run build` | Add React Vitest suite (>=10 tests), Compose e2e, Neon migration, cloud deploy | G2–G7 | **Not Started** |

---

## 9. Blockers, Risks and Decisions Requiring Review

- **Critical Blocker — `Bills` Schema & Seeder Mismatch (`M02`/`M06`):** `Bills` is currently unique per `(UserId, BillingMonth)` with no `MeterId`, whereas multi-meter customers exist (12 in seed) and Phase 3 (`M02`/`M06`) requires **one bill per meter per period** plus charge breakdown columns and **12th-of-month** due dates (seeded bills use 15th). Migration must reconcile or preserve historical seeded bills safely.
- **Critical Blocker — External Provider Approvals (`M07`/`M08`):** Razorpay Test Mode account/keys and SMS provider (India DLT registration/template approval) are external dependencies not yet verified.
- **Non-Blocking Gap — Baseline Test & Lint Regressions (`M01`):**
  - `frontend-react`: `npm run lint` fails with 3 hook/ref errors in `EnterpriseZoneMap.tsx` and `LocationPickerMap.tsx`; no unit test runner (`vitest`) is installed yet.
  - `backend/MDMS.Tests`: `M02IdentitySchemaTests.Seed_IsRepeatable_AndDoesNotResetPasswordsOrDuplicateData` fails.
  - `ZoneWriteService.CreateAsync` does not auto-seed a `ZoneSetting` row for newly created zones (`--verify-seed` reported 5 Zones vs. 4 ZoneSettings).
- **Non-Blocking Gap — Hardcoded `Asia/Kolkata` in Analytics/Dashboards (`M10`):** `DashboardReadService` and `ReportingTimeHelper` hardcode IST instead of reading `EnterpriseSetting.TimeZone`.
- **Decision Required — `AutoLogoutTimer` Sliding vs. Absolute Activity:** React updates `/api/auth/activity` every 30s on user interaction; Razor validates `/api/auth/me` on cookie requests (`OnValidatePrincipal`), which should be confirmed for consistent idle-timeout behavior across both clients.
- **Documentation Discrepancy:** `docs/requirements/MDMS_Phase_2_Execution_Plan.md` shows as deleted (`D`) in `git status`, and `MDMS_PHASE_3_EXECUTION_PLAN.md` §6 lists tentative routes (`/api/billdays`, `/api/enterprisesettings`, `/api/auditlogs`) whereas actual backend routes are `/api/BillDays`, `/api/EnterpriseSettings`, `/api/AuditLogs` (case-insensitive in ASP.NET Core, but canonicalized in OpenAPI).

---

## 10. Verification Results

| Check | Exact Command | Result | Notes / Warnings |
|---|---|---|---|
| **Razor Build** | `dotnet build frontend-razor/MDMS.Web/MDMS.Web.csproj --no-restore` | **PASS** | `0 Warning(s)`, `0 Error(s)` |
| **Razor i18n** | `node frontend-razor/scripts/check-i18n.mjs` | **PASS** | `876` keys across `en`/`kn`/`hi`; 0 missing/mismatches |
| **React Build** | `npm run build` (`tsc -b && vite build` in `frontend-react`) | **PASS** | `dist/` built; Vite chunk size warning on `index` (`795.74 kB`) |
| **React Lint** | `npm run lint` (`eslint .` in `frontend-react`) | **FAIL** | **3 errors** (`EnterpriseZoneMap.tsx:527`, `LocationPickerMap.tsx:135,275`), 29 warnings |
| **React i18n** | `npm run check:i18n` (in `frontend-react`) | **PASS** | `1099` keys across `en`/`kn`/`hi`; 0 errors |
| **React Tests** | N/A | **Not Run** | No `test` script or Vitest/Jest configured in `package.json` |
| **EF Migrations** | `dotnet ef migrations list --project backend/MDMS.Infrastructure --startup-project backend/MDMS.API --no-build` | **PASS** | All 5 migrations applied on local PostgreSQL; 0 pending |
| **Seed Verify** | `dotnet run --project backend/MDMS.API --no-build -- --verify-seed` | **FAIL (Exit 1)** | DB reachable & bill sums match (`0` mismatches); fails on `ZoneSettings (4) != Zones (5)` and `< 12 consumers` in 5th manual zone |
| **Backend Tests** | `dotnet test backend/MDMS.Tests/MDMS.Tests.csproj --verbosity minimal` | **Partial / Timed Out** | `M02IdentitySchemaTests.Seed_IsRepeatable_AndDoesNotResetPasswordsOrDuplicateData` **FAILED** (`Assert.False()` got `True`); full suite still running at >2m35s due to per-fixture DB creation + full seeding |

---

## 11. Recommended Foundation Implementation Sequence

1. **Close M01 / G0 Baseline:**
   - Fix the 3 React ESLint errors (`EnterpriseZoneMap.tsx`, `LocationPickerMap.tsx`), fix `M02IdentitySchemaTests` seed repeatability, ensure `ZoneWriteService.CreateAsync` provisions a default `ZoneSetting`, and tag the clean Phase 2 baseline.
   - Update root `AGENTS.md` and `frontend-react/AGENTS.md` to reflect Phase 3 active scope (outside this read-only audit).
2. **Execute M02 / G1 (Schema & Shared Contracts — Unblocks Everyone):**
   - **Schema Migration:** Add `MeterId` + tariff/charge/late-fee columns to `Bill` (migrating/preserving existing seeded bills), add `PaymentTransactions`, `BulkCommandRequests`, `MeterCommands`, `NotificationDeliveries`, `Alert` rule/lifecycle columns + partial unique index, and `(MeterId, ReadingTime DESC)` index on `MeterReadings`.
   - **Contracts & Interfaces:** Publish DTOs and interfaces in `MDMS.Application` for `ITariffCalculator`, `IPaymentGateway`, `ISmsSender`, `IMeterReadingIngestor`, `IAlertEvaluator`, `INotificationDispatcher`, bulk command lifecycle, SignalR invalidation payloads, and `BackgroundJob` scheduling options.
   - **Immediate Unblocks:** Once G1 contracts are published, Aroma can start **A01** (alert rules/tests) and **A03** (Dockerfiles/Compose skeleton), and Sai Varsha can start **S01** (notification orchestrator/templates) and **S02** (QuestPDF receipt fixture) in parallel while Manan builds **M03** (`MDMS.Worker` + RabbitMQ) and **M04** (bulk commands).
