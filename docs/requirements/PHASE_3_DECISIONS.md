# MDMS — Phase 3 Project Decisions & Conflict Resolutions

**Document Status:** Active Governance Reference  
**Phase:** Phase 3 (Depth & Integration)  
**Baseline Reference:** [PHASE_3_BASELINE.md](../PHASE_3_BASELINE.md) (`M01`)  
**Execution Plan:** [MDMS_PHASE_3_EXECUTION_PLAN.md](MDMS_PHASE_3_EXECUTION_PLAN.md)

This document is the authoritative project-level reference for agreed Phase 3 decisions, requirement conflict resolutions between the React and .NET Phase 3 briefs, and technical constraints. It preserves the original requirement documents ([PHASE_3_REQUIREMENTS.md](react/PHASE_3_REQUIREMENTS.md) and [MDMS_DOTNET_PHASE_3_REQUIREMENTS.md](dotnet/MDMS_DOTNET_PHASE_3_REQUIREMENTS.md)) unchanged and clearly separates **Confirmed Decisions** from **Proposed Technical Decisions Awaiting Review**, **Deferred Decisions**, and **External Dependencies**.

---

## 1. Confirmed Project Decisions

### A. Unified Product Scope
- `frontend-react/` (React + TypeScript + Vite) and `frontend-razor/MDMS.Web/` (ASP.NET Core MVC + Razor) are two frontends of the **same MDMS product**.
- Both frontends consume the **same shared ASP.NET Core Web API** (`backend/MDMS.API`) and PostgreSQL database. Neither frontend accesses PostgreSQL or RabbitMQ directly.
- Both frontends must maintain **functional parity** for all applicable Phase 3 workflows.
- All business rules, role/zone/owner authorization, persistence, tariff arithmetic, payment verification, and alert evaluation remain **centralized in the shared backend**.
- The combined Phase 3 scope includes all required and optional (`Core` + `Extra` / `Required` + `Capstone`) features reconciled in [MDMS_PHASE_3_EXECUTION_PLAN.md](MDMS_PHASE_3_EXECUTION_PLAN.md).
- Separate business rules or divergent calculations based on which frontend initiates a request are **prohibited**.

### B. Billing and Tariff Conflict Resolution
*Conflict:* The React Phase 3 brief specifies an official 3-slab tariff with fixed charge, 5% electricity tax, 12th-of-month due date, and INR 25 flat late fee, whereas the .NET Phase 3 brief describes a simple fixed per-unit tariff.

*Agreed Resolution:*
- Use the **official React Phase 3 slab tariff** (`PHASE_3_REQUIREMENTS.md` §4) as the **default billing model**:
  - **Slab 1 (0–100 units):** INR 3.50 / kWh
  - **Slab 2 (101–200 units):** INR 4.80 / kWh
  - **Slab 3 (> 200 units):** INR 6.00 / kWh
  - **Fixed charge:** INR 50.00 / month
  - **Electricity tax:** 5% of `(energy charge + fixed charge)`
  - **Due date:** 12th of the month following the bill date
  - **Late fee:** Flat INR 25.00 applied once if unpaid after the due date
  - **Rounding:** Round bill total once to 2 decimal places (`256 units => 1,276.80`; `1,301.80` if overdue).
- Support a **configurable fixed-rate tariff** (`Fixed`, e.g., INR 5.00 / kWh) as a simple per-unit alternative billing mode **without** slab charges, fixed monthly charges, or electricity tax.
- Apply the common bill lifecycle (`Pending`, `Overdue`, `Paid`), due date (12th of following month), and late-fee policy consistently.
- Every bill belongs to a **valid, required `MeterId`** and retains consumer ownership (`UserId` snapshot at generation time). Do not introduce `IsLegacyUserLevel`, `Legacy` tariff mode, or nullable `MeterId` compatibility branches.
- Tariff configuration is **centralized in the backend** (`EnterpriseSettings`), and both frontends use the same active tariff configuration. Changing active tariff settings never recalculates previously generated bills.
- Support both **automatic monthly** (1st of month for completed period) and **manual** (chosen month) bill generation.
- Prevent duplicate bills for the same `(MeterId, BillingMonth)`.
- Support daily consumption and cost breakdowns (`BillDays`) that reconcile with the bill total.
- Persist the actual bill `Currency` (e.g., `INR`); changing enterprise currency preferences never retroactively alters or relabels existing financial amounts without conversion.
- Prevent deletion of meters or entities where deletion would invalidate financial records (support deactivation/retirement instead).

### C. Payment Conflict Resolution
*Conflict:* The React Phase 3 brief allows a test-mode gateway or mock service, whereas the .NET Phase 3 brief restricts the MVP to an internal mock payment service.

*Agreed Resolution:*
- Implement **Razorpay Test Mode** as the external payment gateway.
- Retain an **internal mock payment provider** (`Mock`) for local development, automated testing, Razor assessment compatibility, and fallback demonstrations.
- **No real-money transactions** or live payment keys are permitted.
- Both frontends use the same backend payment subsystem (`PaymentsController` / `IPaymentService` / `IPaymentGateway`).
- Payable amounts (including any applicable late fee) and currency must be calculated and validated by the backend—never accepted from the client.
- Verify Razorpay checkout signatures, order associations, amounts, currencies, and captured status server-side; authenticate webhooks using raw-body HMAC-SHA256 verification.
- Handle success, failure, cancellation, and safe retries cleanly; prevent duplicate successful payments on the same bill.
- Persist all payment attempts and transaction history (`PaymentTransactions`), enforcing at most **one succeeded payment applied per bill** and at most **one active checkout order per bill** under normal operation (reusing valid active orders on retry).
- Do not hold database transactions open during external gateway calls; use durable reservation/expiry and reconciliation for unexpected external captures (distinguishing external capture state from bill-applied payment state).
- Mock payment provider availability is controlled by backend configuration (`PaymentOptions`), not solely by a client-supplied provider value.
- Generate downloadable **PDF payment receipts** from persisted successful payments (reuse QuestPDF).
- Payment gateway secrets and webhook secrets must remain strictly server-side.
- Notification delivery failures must never roll back or invalidate a successful payment.

### D. Meter Simulation, Precision, Ingestion, and Live Data
- Implement bounded, configurable continuous meter reading simulation (`SimulatorOptions`: `IntervalSeconds = 20`, `MaxMetersPerCycle = 10`, `MeterSelectionStrategy = RoundRobin`, `EnableSpikes = true`, `EnableGaps = true`, active meters only). Distinguish global simulator cycle interval from each meter's effective reporting cadence.
- Use `decimal(16,6)` precision for `MeterReading.ReadingValue`, `MeterReading.Consumption`, `Meter.LastReading`, `Bill.TotalConsumption`, `BillDay.MeterReading`, and `BillDay.Consumption` to preserve sub-minute interval consumption without premature rounding or artificial `0.01 kWh` inflation; keep monetary amounts at `decimal(12,2)`.
- Simulator-generated readings and any newly obtained readings must use a common backend ingestion boundary (`IMeterReadingIngestor`) with per-meter transactional serialization (row lock or PostgreSQL advisory lock), UTC timestamps, duplicate protection, gap/reset handling, and atomic `Meter.LastReading` updates.
- `Request Latest Reading` bulk commands retrieve the latest stored reading as specified in the .NET brief (and if obtaining a new simulated reading, route it through `IMeterReadingIngestor`).
- Support **SignalR-based live updates** in both frontends (`MdmsHub` on `MDMS.API`), publishing minimal scoped invalidation events via an authenticated internal HTTP bridge (`POST /internal/realtime/invalidate` with `X-MDMS-Internal-Key`). Groups are assigned server-side from authenticated identity; Razor preserves protected server-side JWT storage.
- Retain bounded **polling / normal API refresh as a fallback** when SignalR is disconnected. PostgreSQL remains the authoritative source of persisted data.

### E. Bulk Meter Commands
- Implement **Ping Meter** and **Request Latest Reading** bulk commands.
- Support asynchronous bulk command submission, batch summary tracking, and paged individual command results.
- Use **RabbitMQ** for command message transport and a separate **`.NET` Worker Service (`MDMS.Worker`)** for command processing.
- Persist batch requests (`BulkCommandRequests`) and individual meter commands (`MeterCommands`) with their statuses (`Pending`, `Queued`, `Processing`, `Succeeded`, `Failed`) and results in PostgreSQL.
- Implement bounded retries, explicit message acknowledgments (only after durable persistence), stale-claim recovery, and duplicate-processing protection (idempotent handling). Persisted `Pending` commands serve as the RabbitMQ publication recovery source (no separate command outbox table). Restrictive deletion preserves command history.
- Expose applicable bulk command submission and tracking workflows in both frontends.

### F. Automated Alerts
- Support all **four alert rules** specified in the React requirements with finalized evaluation semantics:
  1. **High consumption (`kWh/day`):** Current business-day cumulative consumption strictly exceeds `ZoneSetting.HighConsumptionThreshold` (default `25.00`).
  2. **Low consumption (`kWh/day`):** Completed business-day consumption falls strictly below `ZoneSetting.LowConsumptionThreshold` (default `2.00`), subject to sufficient valid reading coverage (never evaluate an incomplete day or inactive/missing-data meter as low consumption).
  3. **Abnormal reading frequency (multiplier):** Observed reading frequency in a 1-hour rolling window exceeds `ZoneSetting.AbnormalReadingFrequency` (default `3`x) relative to the meter's effective reporting cadence (never alert solely because continuous simulation exceeds 3 readings/hour).
  4. **Inactive meter (days):** Elapsed time since last valid reading exceeds `ZoneSetting.InactiveMeterDuration` (default `30` days), with defined handling for newly commissioned meters without readings.
- Reuse existing `ZoneSettings` threshold configuration and configured `EnterpriseSettings.TimeZone` for business-day boundaries (all timestamps stored in UTC).
- A completed-day low-consumption alert requires at least 80% of the expected samples, readings spanning at least 21.6 hours, readings within `max(10 minutes, 2 × expected cadence)` of both day boundaries, and a recent current reading (within `max(5 minutes, 3 × expected cadence)`). Missing `ExpectedReportingIntervalSeconds`, incomplete coverage, or stale current data means “insufficient evidence,” not zero consumption.
- Frequency alerts use the strict `observed rolling-hour count > (3600 / expected cadence seconds) × configured multiplier` boundary. Create an incident only on a transition from at-or-below to above that boundary; this avoids repeated alerts during one sustained episode and avoids false alarms from normal simulator cadence.
- A meter with no readings is considered inactive only when it has an installation date and that date is older than the configured inactivity duration; otherwise there is insufficient evidence.
- Automatically evaluate committed readings via a recoverable reading-evaluation watermark/cursor contract (without persisting a `BusinessEvents` row for every high-frequency simulator reading) and scheduled inactivity scans.
- Prevent duplicate unresolved (`Open` or `Acknowledged`) alerts for the same `(MeterId, RuleType)` via partial unique index.
- Support `Open`, `Acknowledged`, and `Resolved` lifecycle states with persisted actor, timestamp, and resolution note metadata.
- Integrate `IAuditWriter`, durable `BusinessEvents` (for alert creation), automated notifications (`S01`), and SignalR live updates (`M09`).

### G. Notifications, Durable Business Events, and SMS
- Introduce a PostgreSQL-backed `BusinessEvents` table so important business mutations (bill generated, bill overdue, payment completed, payment failed, alert created) and their pending event records persist atomically in the same transaction, with atomic claiming, bounded retries, and per-handler completion tracking.
- Support automated **in-app**, **email**, and **actual SMS** notifications.
- Reuse existing `Notifications`, `UserNotificationPreferences`, and `SmtpEmailService` infrastructure.
- Enforce strict preference precedence: `EnterpriseSetting` > `ZoneSetting` > `UserNotificationPreference` (lower-level preferences never override a higher-level channel prohibition).
- Implement reusable SMS delivery infrastructure behind a provider-independent `ISmsSender` interface, with a **simulated SMS adapter** for local development and automated testing.
- Track per-channel notification delivery status (`NotificationDeliveries`), distinguishing `Pending`, `Processing`, `ProviderAccepted` (`ProviderAcceptedAtUtc`), `ConfirmedDelivered` (`ConfirmedDeliveredAtUtc`), `RetryableFailed`, `TerminalFailed`, `Simulated`, and `SuppressedByPreference`—never representing provider acceptance as confirmed recipient delivery.
- Prevent duplicate deliveries for the same `(EventId, RecipientUserId, Channel)` and ensure retries never intentionally repeat already-successful deliveries.

### H. Enterprise Policies and Audit
- Extend existing `EnterpriseSettings` rather than introducing a duplicate configuration system.
- Implement actual enforcement of meter-data (`DataRetentionPeriod`) and audit-log (`AuditLogRetention`) retention with dry-run counts and preservation of financial records (`Bills`, `BillDays`, `PaymentTransactions`), unbilled consumption periods, and billing-boundary readings.
- Reuse existing `AutoLogoutTimer` enforcement (`LastActivityAtUtc` / `/api/auth/activity` / `/api/auth/me`) and verify consistent session-timeout behavior across both React and Razor frontends.
- Implement applicable `TimeZone`, `Currency`, and `DateFormat` behavior across backend reporting/formatting and frontend displays.
- Implement the editable role-permissions matrix (`RolePermissions`, `Extra`) as an additional capability restriction beneath immutable role, zone, and resource-ownership boundaries, protecting against revoking `EnterpriseSettings`/`RolePermissions` management from `EnterpriseAdmin`.
- Reuse `IAuditWriter` for all Phase 3 operations (billing, payments, bulk commands, automated alerts, retention, and policy/permission updates).
- **A02 approved retention execution policy:** hard-delete eligible meter readings and audit logs in bounded batches; do not exempt audit categories. Dry runs are read-only and return counts only. Actual runs preserve unbilled consumption periods, billing-boundary readings, and each meter's latest reading; never delete bills, bill days, payments, or financial records. Update `LastRetentionRunAtUtc` and `LastRetentionSummary` only after successful actual cleanup, including zero-deletion runs, and audit actual runs through `IAuditWriter` using aggregate counts. Manual and scheduled runs share a no-overlap gate. Scheduled destructive cleanup requires both `RetentionScheduler:Enabled=true` and the separate M10 retention-boundary approval flag; it remains disabled until that sign-off.

### I. Architecture and Infrastructure
- Preserve existing Clean Architecture boundaries: `MDMS.Domain` → `MDMS.Application` → `MDMS.Infrastructure` → `MDMS.API`.
- Continue using `.NET 10`, EF Core, Npgsql, and PostgreSQL.
- Introduce `backend/MDMS.Worker` referencing `MDMS.Application` and `MDMS.Infrastructure` without restructuring unrelated backend projects.
- Background jobs and Worker handlers must use **system-level service boundaries** rather than calling HTTP-scoped `ICurrentUserService.GetRequiredUser()`.
- SignalR hubs are hosted by `MDMS.API`; Worker-originated events require an explicit **Worker-to-API communication mechanism** to trigger live SignalR invalidations.
- Dockerize `MDMS.API`, `MDMS.Web`, `MDMS.Worker`, and `frontend-react`, and provide `docker-compose.yml` for the complete local development and evaluation environment (API, Web, Worker, PostgreSQL, RabbitMQ, React).

### J. Database and Deployment
- Continue using **local PostgreSQL** during development (and retain local PostgreSQL in `docker-compose.yml`).
- Use **Neon PostgreSQL** for the deployed cloud environment.
- Keep all database connection strings, broker URLs, JWT keys, SMTP credentials, and provider keys **environment-driven** and outside source control.
- Select the final cloud hosting platform during the deployment stage (`M14`); do not introduce hosting-provider-specific dependencies prematurely.
- Both frontends and required backend services are intended to be deployed.

### K. Task Ownership
Task ownership and dependencies in [MDMS_PHASE_3_EXECUTION_PLAN.md](MDMS_PHASE_3_EXECUTION_PLAN.md) remain authoritative:
- **Manan:** Shared architecture, database foundation and migrations (`M01`–`M02`), shared API/event/service contracts, RabbitMQ and Worker infrastructure (`M03`), bulk meter command backend/processing (`M04`), simulator and reading ingestion (`M05`), billing and tariff engine (`M06`), Razorpay backend and payment integrity (`M07`), SMS gateway integration (`M08`), SignalR infrastructure (`M09`), Enterprise policies/audit (`M10`), Enterprise Admin UI in both frontends (`M11`–`M12`), local acceptance (`M13`), Neon migration and deployment (`M14`–`M15`).
- **Aroma:** Automated alert engine (`A01`), data and audit retention services (`A02`), Dockerfiles and Docker Compose (`A03`), Zone Admin UI in both frontends (`A04`–`A05`), Zone/container acceptance (`A06`).
- **Sai Varsha:** Automated notification orchestration (`S01`), payment history and PDF receipts (`S02`), End-user UI and Razorpay Checkout in both frontends (`S03`–`S04`), End-user acceptance (`S05`).

Each developer remains responsible for testing their assigned functionality.

---

## 2. Technical Decisions Finalized in M02

All foundation design items previously awaiting review in M01 have been finalized and incorporated into Section 1 above and [PHASE_3_FOUNDATION_DESIGN.md](../PHASE_3_FOUNDATION_DESIGN.md):
- Meter-level billing schema (required `MeterId`, no `IsLegacyUserLevel` or `Legacy` mode), `decimal(16,6)` reading/consumption precision, per-meter ingestion locking, bounded `SimulatorOptions`, 4-rule alert units/windows, durable `BusinessEvents`, `PaymentTransactions` order/capture/applied separation, `NotificationDeliveries` state separation, `EnterpriseSettings`/`RolePermissions`, retention preservation, and authenticated internal HTTP SignalR bridge.

---

## 3. Deferred Decisions

- **Cloud hosting platform selection** (deferred to `M14` based on budget, persistent Worker/RabbitMQ support, WebSocket/SignalR support, and HTTPS requirements).
- **Assessment scope confirmation for Razor-excluded features** (per `MDMS_PHASE_3_EXECUTION_PLAN.md` §1, confirm with evaluators that expanded features such as slab tariff, Razorpay Test Mode, and SignalR do not conflict with Razor rubric expectations while retaining Mock/Fixed-rate modes).

---

## 4. External Dependencies

- **SMS Provider Selection & India DLT Onboarding (`M08`):** Provider selection, DLT sender ID, and template approvals are external dependencies not yet finalized. Development and automated testing will use `SimulatedSmsSender` until credentials/approvals are available.
- **Razorpay Test Mode Credentials (`M07`):** Test Mode `KeyId`, `KeySecret`, and `WebhookSecret` are pending external account configuration. Development and automated testing will use `MockPaymentGateway` until test keys are configured.

---

## 5. Documentation Consistency Notes

- Original requirement files ([PHASE_3_REQUIREMENTS.md](react/PHASE_3_REQUIREMENTS.md), [MDMS_DOTNET_PHASE_3_REQUIREMENTS.md](dotnet/MDMS_DOTNET_PHASE_3_REQUIREMENTS.md)) and [PHASE_3_BASELINE.md](../PHASE_3_BASELINE.md) are preserved unchanged.
- As noted in `PHASE_3_BASELINE.md`, `docs/requirements/MDMS_Phase_2_Execution_Plan.md` appears deleted (`D`) in the current git working tree; it has not been restored or modified here.
- Tentative lowercase routes in `MDMS_PHASE_3_EXECUTION_PLAN.md` §6 (e.g., `/api/billdays`, `/api/enterprisesettings`, `/api/auditlogs`) correspond to the existing canonical ASP.NET Core controller routes (`/api/BillDays`, `/api/EnterpriseSettings`, `/api/AuditLogs`; case-insensitive in ASP.NET Core).

## 6. Development Data and Schema Evolution

MDMS is currently a development-stage application with synthetic historical seed data. Phase 3 schema design must prioritize correctness, simplicity, data integrity, and maintainability rather than unnecessary backward compatibility with obsolete synthetic data structures.

- Regenerate or backfill affected synthetic seed records to conform to the finalized Phase 3 data model.
- Do not introduce legacy-specific entities, flags, tariff modes, nullable relationships, conditional constraints, or compatibility branches solely to preserve obsolete synthetic seed records.
- Preserve valid existing users, authentication records, zones, meters, ownership relationships, and historical readings wherever practical.
- Maintain the existing EF Core migration history and implement schema evolution through new migrations.
- Ensure fresh database initialization and migration from the existing Phase 2 development schema are both supported.
- Seed data must be deterministic, repeatable, internally consistent, and representative of supported Phase 3 workflows.
- Never fabricate successful external payment or notification delivery records; seeded transactions and deliveries must be explicitly identified as mock or simulated.
- Destructive data regeneration must be explicitly authorized and restricted to verified development or demonstration databases.
- Once genuine operational or financial records exist, historical preservation and non-destructive migration requirements apply strictly.
