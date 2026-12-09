# MDMS — Phase 3 Foundation Technical Design (M02)

> **Document Status:** **Approved Target Design (M02 Implementation In Progress)**  
> **Task:** `M02` (Schema, Migrations, and Shared API/Event/Service Contracts)  
> **Baseline Reference:** [PHASE_3_BASELINE.md](PHASE_3_BASELINE.md) (`M01`)  
> **Governance Reference:** [PHASE_3_DECISIONS.md](requirements/PHASE_3_DECISIONS.md)  
> **Execution Plan:** [MDMS_PHASE_3_EXECUTION_PLAN.md](requirements/MDMS_PHASE_3_EXECUTION_PLAN.md)
>
> **Scope Note:** This document defines the finalized target Phase 3 foundation architecture and M02 contracts. `DATA_MODEL.md` and `API_CONTRACTS.md` remain the authoritative record of currently implemented schema and endpoints.

---

## 1. Executive Summary

This document specifies the implementation-ready technical design for **M02 (Gate G1)**, establishing the database extensions, shared application service interfaces, API contracts, event/messaging contracts, and `MDMS.Worker` boundaries required for parallel Phase 3 development across Manan (`M03`–`M15`), Aroma (`A01`–`A06`), and Sai Varsha (`S01`–`S05`).

**Key Design Pillars:**
- **Clean Meter-Level Schema Evolution:** Extends `Bills`, `BillDays`, `Alerts`, `Notifications`, `EnterpriseSettings`, `MeterReadings`, and `Meters`, and adds `PaymentTransactions`, `BulkCommandRequests`, `MeterCommands`, `NotificationDeliveries`, `BusinessEvents`, and `RolePermissions`.
- **Development Data & Schema Evolution (`PHASE_3_DECISIONS.md` §6):** Regenerates synthetic Phase 2 user-level `Bills`, `BillDays`, and synthetic `Alerts`/`Notifications` to conform to the clean meter-level Phase 3 model (no `IsLegacyUserLevel`, no `Legacy` tariff mode, no nullable `MeterId`). Preserves valid users, passwords, zones, meters, coordinates, customized settings, and historical readings.
- **PostgreSQL as System of Record:** RabbitMQ transports asynchronous bulk meter commands (`M03`–`M04`); durable `BusinessEvents` in PostgreSQL support transactional business event persistence; SignalR (`MdmsHub`) broadcasts minimal scoped invalidations via an authenticated Worker-to-API internal bridge (`M09`).
- **Strict Scope & Concurrency:** Background jobs and `MDMS.Worker` operate through system-level service boundaries (`ActorUserId = null` in `AuditLogs`) rather than HTTP-scoped `ICurrentUserService`.

---

## 2. Existing Architecture and Integration Approach

- **Clean Architecture (`backend/`):**
  - `MDMS.Domain` (`net10.0`): Entities, constants (`MdmsRoles`), domain value objects/enums.
  - `MDMS.Application` (`net10.0`): DTOs, service interfaces, `MdmsPolicies`, options classes.
  - `MDMS.Infrastructure` (`net10.0`): `MdmsDbContext` (Npgsql + EF Core), migrations, Identity, QuestPDF (`DocumentExportService`), `SmtpEmailService`, `AuditWriter`, read/write services.
  - `MDMS.API` (`net10.0`): 18 controllers, `JwtBearer` + `CurrentUserService` (`LastActivityAtUtc` idle timeout), OpenAPI transformers, future `MdmsHub` (SignalR).
  - `MDMS.Worker` (`net10.0`, introduced in `M03`): References `MDMS.Application` and `MDMS.Infrastructure`, hosts RabbitMQ command consumers and scheduled background jobs (`Simulator`, `MonthlyBilling`, `OverdueCheck`, `InactivityAlertScan`, `NotificationRetry`, `RetentionCleanup`).
- **Frontends:** `frontend-react/` (Axios `apiClient`) and `frontend-razor/MDMS.Web` (Cookie Auth + `MdmsApiClient` / `MdmsBearerTokenHandler`). Both connect to `MDMS.API` over HTTP/SignalR only.

```mermaid
flowchart LR
    React["frontend-react (Axios + SignalR)"] --> API["MDMS.API (Controllers + MdmsHub)"]
    Razor["frontend-razor / MDMS.Web (HttpClient + SignalR)"] --> API
    API --> PG[(PostgreSQL)]
    API -->|Publish Commands| RMQ[(RabbitMQ)]
    RMQ -->|Consume Commands| Worker["MDMS.Worker (Consumers + Cron Jobs)"]
    Worker --> PG
    Worker -->|Internal HTTP Invalidation| API
    API -->|Test Checkout / Webhook| RZP["Razorpay Test Mode / Mock"]
    Worker -->|SMTP / SMS| Ext["SMTP / ISmsSender"]
```

---

## 3. Proposed Database Schema

> **Status:** **Proposed — Pending Review** (All new tables, columns, indexes, and constraints below).

### 3.1 `Bills` & `BillDays` (Modified — `M02`, Owner: Manan)
**Purpose:** Clean meter-level billing with tariff mode (`Slab` or `Fixed`), tariff snapshot, charge breakdown, due date, late fee, and concurrency protection.

| Column (`Bills`) | Type | Nullability / Default | Notes / Constraints |
|---|---|---|---|
| `MeterId` | `int` | `NOT NULL` | FK `FK_Bills_Meters` → `Meters(MeterId)`, `OnDelete(Restrict)` |
| `BillingPeriodStart` | `date` | `NOT NULL` | Inclusive business-timezone start date |
| `BillingPeriodEnd` | `date` | `NOT NULL` | Inclusive end date |
| `TotalConsumption` | `decimal(16, 6)` | `NOT NULL DEFAULT 0` | kWh consumed in period (matches reading precision) |
| `TariffMode` | `varchar(20)` | `NOT NULL DEFAULT 'Slab'` | `'Slab'` or `'Fixed'` |
| `TariffSnapshotJson` | `jsonb` | `NOT NULL` | Exact slab rates, fixed charge, tax %, late fee, or fixed rate used |
| `EnergyCharge` | `decimal(12, 2)` | `NOT NULL DEFAULT 0` | Slab or fixed energy charge |
| `FixedCharge` | `decimal(12, 2)` | `NOT NULL DEFAULT 0` | INR 50.00 (`Slab`) or 0.00 (`Fixed`) |
| `TaxAmount` | `decimal(12, 2)` | `NOT NULL DEFAULT 0` | 5% of `(EnergyCharge + FixedCharge)` (`Slab`) or 0.00 (`Fixed`) |
| `LateFee` | `decimal(12, 2)` | `NOT NULL DEFAULT 0` | Flat INR 25.00 applied once when overdue |
| `Currency` | `varchar(10)` | `NOT NULL DEFAULT 'INR'` | Snapshot from `EnterpriseSettings.Currency` |
| `GeneratedAtUtc` | `timestamptz` | `NOT NULL DEFAULT now()` | Timestamp of automated/manual generation |
| `LateFeeAppliedAtUtc` | `timestamptz` | `NULL` | Prevents applying late fee twice |
| `ConcurrencyStamp` | `uuid` | `NOT NULL` | Optimistic concurrency token (`IsConcurrencyToken()`) for payment/overdue updates |

- **`BillDays` Precision Update:** `MeterReading` and `Consumption` change from `decimal(12, 2)` to `decimal(16, 6)` to match `MeterReadings`; `Cost` remains `decimal(12, 2)`.
- **Constraints & Indexes on `Bills`:**
  - Drop `UQ_Bills_User_Month (UserId, BillingMonth)`.
  - Add `UQ_Bills_Meter_Month` on `(MeterId, BillingMonth)`.
  - Add `CK_Bills_TariffMode`: `"TariffMode" IN ('Slab', 'Fixed')`.
  - Add `CK_Bills_PeriodOrder`: `"BillingPeriodEnd" >= "BillingPeriodStart"`.
  - Add `CK_Bills_NonNegativeAmounts`: `"TotalConsumption" >= 0 AND "EnergyCharge" >= 0 AND "FixedCharge" >= 0 AND "TaxAmount" >= 0 AND "LateFee" >= 0 AND "TotalAmount" >= 0`.
  - Add `IX_Bills_Status_DueDate` on `(Status, DueDate)` and `IX_Bills_UserId_BillingMonth` on `(UserId, BillingMonth)`.
  - `FK_Bills_Users` uses `OnDelete(Restrict)` to prevent deleting consumers with financial records.

### 3.2 `PaymentTransactions` (New — `M02`, Owner: Manan; queried by `S02`)
**Purpose:** Persist all payment attempts (Mock and Razorpay Test Mode), gateway identifiers, verification timestamps, and receipt references.

| Column | Type | Nullability / Default | Notes / Constraints |
|---|---|---|---|
| `PaymentTransactionId` | `bigint` | PK, Identity | |
| `BillId` | `int` | `NOT NULL` | FK → `Bills(BillId)`, `ClientSetNull` |
| `UserId` | `int` | `NOT NULL` | FK → `Users(UserId)`, `ClientSetNull` |
| `Provider` | `varchar(20)` | `NOT NULL` | `'Mock'` or `'Razorpay'` |
| `PaymentMethod` | `varchar(30)` | `NULL` | `'UPI'`, `'Card'`, `'NetBanking'`, `'Simulated'` |
| `Amount` | `decimal(12, 2)` | `NOT NULL` | Server-computed payable amount (`TotalAmount` incl. `LateFee`) |
| `AmountMinorUnits` | `bigint` | `NOT NULL` | Paise (`Amount * 100`) |
| `Currency` | `varchar(10)` | `NOT NULL DEFAULT 'INR'` | |
| `Status` | `varchar(30)` | `NOT NULL` | `'Created'`, `'PendingVerification'`, `'CapturedUnapplied'`, `'Succeeded'`, `'Failed'`, `'Cancelled'`, `'Expired'` |
| `IdempotencyKey` | `varchar(100)` | `NOT NULL` | Client/server retry key |
| `ReservedAmount` | `decimal(12, 2)` | `NOT NULL` | Server-computed payable amount reserved at order creation |
| `GatewayOrderId` | `varchar(100)` | `NULL` | Razorpay `order_id` or `MOCK-ORD-...` |
| `GatewayPaymentId` | `varchar(100)` | `NULL` | Razorpay `pay_id` or `MOCK-PAY-...` |
| `GatewaySignature` | `varchar(256)` | `NULL` | Stored verification proof (never card data) |
| `ReceiptNumber` | `varchar(50)` | `NULL` | Generated on `Succeeded` (e.g., `RCP-2026-000123`) |
| `FailureCode` | `varchar(100)` | `NULL` | |
| `FailureReason` | `varchar(500)` | `NULL` | |
| `ReconciliationNote` | `varchar(500)` | `NULL` | Populated if `CapturedUnapplied` (unexpected/late duplicate capture) |
| `CreatedAtUtc` | `timestamptz` | `NOT NULL DEFAULT now()` | |
| `VerifiedAtUtc` | `timestamptz` | `NULL` | |
| `CompletedAtUtc` | `timestamptz` | `NULL` | |
| `ExpiresAtUtc` | `timestamptz` | `NULL` | Order expiry for stale pending orders |

- **Constraints & Indexes:**
  - `UQ_PaymentTransactions_IdempotencyKey` on `(BillId, IdempotencyKey)`.
  - **Conditional unique index** `UQ_PaymentTransactions_SucceededBill` on `(BillId) WHERE "Status" = 'Succeeded'` (guarantees at most ONE payment applied to a bill).
  - **Conditional unique index** `UQ_PaymentTransactions_ActiveOrder` on `(BillId) WHERE "Status" IN ('Created', 'PendingVerification')` (enforces at most one active checkout order per bill).
  - **Conditional unique index** `UQ_PaymentTransactions_GatewayPaymentId` on `(Provider, GatewayPaymentId) WHERE "GatewayPaymentId" IS NOT NULL`.
  - `UQ_PaymentTransactions_GatewayOrderId` on `(Provider, GatewayOrderId) WHERE "GatewayOrderId" IS NOT NULL`.
  - `IX_PaymentTransactions_UserId_CreatedAtUtc` on `(UserId, CreatedAtUtc DESC)` for payment history.
  - `CK_PaymentTransactions_Status` and `CK_PaymentTransactions_Provider`.
  - Note: External capture (`CapturedUnapplied`) is recorded separately from bill-applied `Succeeded` so an unexpected duplicate webhook capture never applies a second payment to a bill.

### 3.3 `BulkCommandRequests` & `MeterCommands` (New — `M02`, Owner: Manan)
**Purpose:** Persist asynchronous bulk meter command batches and per-meter execution state for RabbitMQ + `MDMS.Worker`.

**Table `BulkCommandRequests`:**

| Column | Type | Nullability / Default | Notes |
|---|---|---|---|
| `RequestId` | `bigint` | PK, Identity | |
| `CorrelationId` | `uuid` | `NOT NULL` | Propagated to RabbitMQ & logs |
| `IdempotencyKey` | `varchar(100)` | `NULL` | Optional batch-request idempotency per user |
| `RequestedByUserId` | `int` | `NOT NULL` | FK → `Users(UserId)` (`Restrict`) |
| `RequestedByRole` | `varchar(30)` | `NOT NULL` | `'EnterpriseAdmin'` or `'ZoneAdmin'` |
| `ScopeZoneId` | `int` | `NULL` | Populated for `ZoneAdmin` |
| `CommandType` | `varchar(40)` | `NOT NULL` | `'PingMeter'`, `'RequestLatestReading'` |
| `TotalCount` | `int` | `NOT NULL` | |
| `Status` | `varchar(30)` | `NOT NULL` | Aggregate: `'Pending'`, `'InProgress'`, `'Completed'`, `'CompletedWithErrors'`, `'Failed'` |
| `CreatedAtUtc` | `timestamptz` | `NOT NULL DEFAULT now()` | |
| `CompletedAtUtc` | `timestamptz` | `NULL` | |

**Table `MeterCommands`:**

| Column | Type | Nullability / Default | Notes |
|---|---|---|---|
| `CommandId` | `bigint` | PK, Identity | |
| `RequestId` | `bigint` | `NOT NULL` | FK → `BulkCommandRequests(RequestId)`, `Cascade` or `ClientSetNull` |
| `MeterId` | `int` | `NOT NULL` | FK → `Meters(MeterId)`, `ClientSetNull` |
| `CommandType` | `varchar(40)` | `NOT NULL` | `'PingMeter'`, `'RequestLatestReading'` |
| `Status` | `varchar(30)` | `NOT NULL` | `'Pending'`, `'Queued'`, `'Processing'`, `'Succeeded'`, `'Failed'` |
| `AttemptCount` | `int` | `NOT NULL DEFAULT 0` | Bounded retry counter |
| `MessageId` | `varchar(100)` | `NULL` | RabbitMQ message ID |
| `ResultSummary` | `varchar(500)` | `NULL` | e.g., `"Reachable (42 ms)"` or `"Latest: 1452.30 kWh"` |
| `ResultPayloadJson` | `jsonb` | `NULL` | Structured latency/reading result |
| `ErrorMessage` | `varchar(500)` | `NULL` | |
| `QueuedAtUtc` | `timestamptz` | `NULL` | |
| `ClaimedAtUtc` | `timestamptz` | `NULL` | Used for stale-claim recovery |
| `CompletedAtUtc` | `timestamptz` | `NULL` | |

- **Constraints & Indexes:**
  - `UQ_MeterCommands_Request_Meter` on `(RequestId, MeterId)`.
  - `UQ_BulkCommandRequests_User_IdempotencyKey` on `(RequestedByUserId, IdempotencyKey) WHERE "IdempotencyKey" IS NOT NULL`.
  - `IX_MeterCommands_Status_ClaimedAtUtc` on `(Status, ClaimedAtUtc)` for pending-publish recovery and stale processing recovery.
  - `IX_BulkCommandRequests_RequestedBy_CreatedAt` on `(RequestedByUserId, CreatedAtUtc DESC)`.
  - `FK_MeterCommands_Meters` uses `OnDelete(Restrict)` to preserve command history.
  - **Valid Transitions:** `Pending -> Queued -> Processing -> Succeeded | Failed`; `Pending -> Processing` (if Worker picks up before Queued update commits); `Processing -> Queued` (on transient retry); `Pending -> Failed` (if publish permanently fails). Terminal states (`Succeeded`, `Failed`) cannot be overwritten.
  - **Batch Aggregation Rule:** `Completed` if all `Succeeded`; `Failed` if all `Failed`; `CompletedWithErrors` if mix of `Succeeded` and `Failed`; `InProgress` if any `Queued`/`Processing` or mix of `Pending` and terminal; `Pending` if all `Pending`.

### 3.4 `MeterReadings` & `Meters` Precision & Indexes (`M02`, Owner: Manan)
- Upgrade `MeterReading.ReadingValue`, `MeterReading.Consumption`, and `Meter.LastReading` from `decimal(12, 2)` to `decimal(16, 6)` to preserve sub-minute interval consumption accurately without premature rounding or artificial `0.01 kWh` inflation.
- Existing `UQ_MeterReadings_Time (MeterId, ReadingTime)` already indexes `(MeterId, ReadingTime)` in PostgreSQL (B-tree supports backward/descending scans); no redundant descending index is added.
- Add `IX_Meters_ZoneId_Status` on `Meters(ZoneId, Status)` and `Meter.ExpectedReportingIntervalSeconds` (`int?`) for bounded simulator/alert cadence evaluation.
- Add `AlertEvaluationWatermark` (`bigint` `LastEvaluatedReadingId` / `timestamptz` `UpdatedAtUtc`) on `Meters` (`LastAlertEvaluatedReadingId`, `bigint?`) or a lightweight `MeterAlertWatermark` checkpoint for recoverable reading evaluation without creating a `BusinessEvents` row per simulator reading.

### 3.5 `Alerts` (Modified — `M02`, Owner: Manan; consumed by `A01`)
**Purpose:** Extend existing `Alerts` table with automated rule metadata, observed/threshold values, lifecycle actor timestamps, and unresolved deduplication.

| Column | Type | Nullability / Default | Notes |
|---|---|---|---|
| `RuleType` | `varchar(50)` | `NOT NULL` | `'HighConsumption'`, `'LowConsumption'`, `'AbnormalFrequency'`, `'InactiveMeter'`, `'Manual'` |
| `ObservedValue` | `decimal(16, 6)` | `NULL` | Daily/window kWh, observed multiplier, or inactive days |
| `ThresholdValue` | `decimal(16, 6)` | `NULL` | Snapshot of `ZoneSetting` threshold at trigger time |
| `EvaluationWindowStartUtc` | `timestamptz` | `NULL` | |
| `EvaluationWindowEndUtc` | `timestamptz` | `NULL` | |
| `AcknowledgedByUserId` | `int` | `NULL` | FK → `Users(UserId)` |
| `AcknowledgedAtUtc` | `timestamptz` | `NULL` | |
| `ResolvedByUserId` | `int` | `NULL` | FK → `Users(UserId)` |
| `ResolvedAtUtc` | `timestamptz` | `NULL` | |
| `ResolutionNote` | `varchar(500)` | `NULL` | |

- **Constraints & Indexes:**
  - **Conditional unique index** `UQ_Alerts_Unresolved_Meter_Rule` on `(MeterId, RuleType) WHERE "MeterId" IS NOT NULL AND "Status" IN ('Open', 'Acknowledged')`.
  - `IX_Alerts_ZoneId_Status_Severity` on `(ZoneId, Status, Severity)` for dashboard/map critical unresolved rollups.
  - `CK_Alerts_RuleType` allowing `'HighConsumption'`, `'LowConsumption'`, `'AbnormalFrequency'`, `'InactiveMeter'`, `'Manual'`.

### 3.6 `Notifications`, `NotificationDeliveries`, and `BusinessEvents` (`M02`, Owner: Manan; consumed by `S01`/`A01`)
- **`Notifications` additions:** `EventId` (`varchar(100)`, `NULL`), `RelatedEntityType` (`varchar(50)`), `RelatedEntityId` (`bigint?`), plus conditional unique index `UQ_Notifications_Event_User` on `(EventId, UserId) WHERE "EventId" IS NOT NULL`.
- **New table `NotificationDeliveries`:**

| Column | Type | Nullability / Default | Notes |
|---|---|---|---|
| `DeliveryId` | `bigint` | PK, Identity | |
| `NotificationId` | `int` | `NULL` | FK → `Notifications(NotificationId)` |
| `EventId` | `varchar(100)` | `NOT NULL` | Stable idempotency correlation key |
| `RecipientUserId` | `int` | `NOT NULL` | FK → `Users(UserId)` |
| `NotificationType` | `varchar(50)` | `NOT NULL` | e.g., `Billing`, `Payment`, `Alert`, `Maintenance` |
| `Channel` | `varchar(20)` | `NOT NULL` | `'InApp'`, `'Email'`, `'Sms'` |
| `Status` | `varchar(30)` | `NOT NULL` | `'Pending'`, `'Processing'`, `'ProviderAccepted'`, `'ConfirmedDelivered'`, `'RetryableFailed'`, `'TerminalFailed'`, `'Simulated'`, `'SuppressedByPreference'` |
| `ProviderMessageId` | `varchar(150)` | `NULL` | SMTP/SMS provider ID |
| `AttemptCount` | `int` | `NOT NULL DEFAULT 0` | Bounded retries (max 3) |
| `NextAttemptAtUtc` | `timestamptz` | `NULL` | |
| `ClaimedAtUtc` | `timestamptz` | `NULL` | Lease timestamp for worker claiming |
| `LastAttemptAtUtc` | `timestamptz` | `NULL` | |
| `ProviderAcceptedAtUtc` | `timestamptz` | `NULL` | Provider accepted request (distinct from confirmed delivery) |
| `ConfirmedDeliveredAtUtc` | `timestamptz` | `NULL` | Confirmed recipient delivery where supported |
| `ErrorMessage` | `varchar(500)` | `NULL` | |
| `CreatedAtUtc` | `timestamptz` | `NOT NULL DEFAULT now()` | |

- **Constraints:** `UQ_NotificationDeliveries_Event_User_Channel` on `(EventId, RecipientUserId, Channel)`, `IX_NotificationDeliveries_Status_NextAttemptAtUtc` on `(Status, NextAttemptAtUtc)`.
- **Preference Precedence:** `EnterpriseSetting` > `ZoneSetting` > `UserNotificationPreference` (lower-level preferences never override a higher-level channel prohibition).

- **New table `BusinessEvents` (`M02`, Owner: Manan):**

| Column | Type | Nullability / Default | Notes |
|---|---|---|---|
| `EventId` | `varchar(100)` | PK | Deterministic idempotency key (e.g., `bill-generated:{billId}`) |
| `EventType` | `varchar(80)` | `NOT NULL` | `BillGenerated`, `BillOverdue`, `PaymentCompleted`, `PaymentFailed`, `AlertCreated` |
| `SchemaVersion` | `int` | `NOT NULL DEFAULT 1` | |
| `PayloadJson` | `jsonb` | `NOT NULL` | Strongly typed event payload |
| `CorrelationId` | `uuid` | `NOT NULL` | |
| `OccurredAtUtc` | `timestamptz` | `NOT NULL` | |
| `Status` | `varchar(30)` | `NOT NULL DEFAULT 'Pending'` | `'Pending'`, `'Processing'`, `'Completed'`, `'Failed'` |
| `AttemptCount` | `int` | `NOT NULL DEFAULT 0` | |
| `NextAttemptAtUtc` | `timestamptz` | `NULL` | |
| `ClaimedAtUtc` | `timestamptz` | `NULL` | Lease expiration / claim timestamp |
| `ProcessedAtUtc` | `timestamptz` | `NULL` | |
| `LastError` | `varchar(500)` | `NULL` | |

- **Indexes:** `IX_BusinessEvents_Status_NextAttemptAtUtc` on `(Status, NextAttemptAtUtc)`. Persisted in the same PostgreSQL transaction as the originating business write (`Bills`, `PaymentTransactions`, `Alerts`). Note: per-handler completion is tracked via idempotent target writes (`UQ_NotificationDeliveries_Event_User_Channel`) or `BusinessEventDeliveries` if multiple independent handlers subscribe.

### 3.7 `EnterpriseSettings` & `RolePermissions` (Modified + New — `M02`, Owner: Manan)
- **`EnterpriseSettings` additions:**
  - `TariffMode` (`varchar(20)`, `NOT NULL DEFAULT 'Slab'`) — `'Slab'` or `'Fixed'`
  - `FixedTariffRate` (`decimal(10, 2)`, `NOT NULL DEFAULT 5.00m`)
  - `DateFormat` (`varchar(30)`, `NOT NULL DEFAULT 'dd/MM/yyyy'`) — supported formats (`dd/MM/yyyy`, `MM/dd/yyyy`, `yyyy-MM-dd`)
  - `LastRetentionRunAtUtc` (`timestamptz?`), `LastRetentionSummary` (`varchar(500)?`)
- **New table `RolePermissions` (`Extra` — `M10`):**
  - `PermissionId` (`int` PK), `RoleName` (`varchar(30)`), `PermissionKey` (`varchar(100)`), `IsGranted` (`bool`), `UpdatedByUserId` (`int?`), `UpdatedAtUtc` (`timestamptz`).
  - Unique `(RoleName, PermissionKey)`.
  - **Invariant:** `RolePermissions` can only restrict or grant UI/action capabilities *within* immutable role/zone/owner boundaries; `EnterpriseAdmin` cannot revoke its own access to `EnterpriseSettings` / `RolePermissions` (protects last admin).

---

## 4. Entity Relationships and Business Invariants

```mermaid
erDiagram
    Zones ||--|| ZoneSettings : "has default"
    Zones ||--o{ Meters : "contains"
    Users ||--o{ Meters : "owns"
    Meters ||--o{ MeterReadings : "records"
    Meters ||--o{ Bills : "billed per month"
    Users ||--o{ Bills : "legacy or owner"
    Bills ||--o{ BillDays : "daily breakdown"
    Bills ||--o{ PaymentTransactions : "paid via"
    BulkCommandRequests ||--o{ MeterCommands : "contains"
    Meters ||--o{ MeterCommands : "targeted by"
    Meters ||--o{ Alerts : "triggers"
    Notifications ||--o{ NotificationDeliveries : "dispatched via"
```

- **Owner-Zone Integrity:** `Meter.ZoneId == Meter.User.ZoneId` remains enforced.
- **Single-Role Invariant:** `UQ_AspNetUserRoles_UserId` remains enforced.
- **Bill Ownership:** New meter-level bills store both `MeterId` and `UserId` (`Meter.OwnerUserId` at generation time).

---

## 5. Development Data Evolution & Historical Bill Transition Strategy

1. **Clean Meter-Level Transition (`PHASE_3_DECISIONS.md` §6):** Synthetic Phase 2 user-level `Bills` and `BillDays` are regenerated as valid meter-level bills with required `MeterId`, `TariffMode` (`Slab` default, plus representative `Fixed` examples), `TariffSnapshotJson`, `EnergyCharge`, `FixedCharge`, `TaxAmount`, `LateFee`, `Currency = 'INR'`, and `DueDate` on the 12th of the following month.
2. **Preserved Records:** Valid `Users`, Identity credentials/passwords, `Zones`, `ZoneSettings`, `Meters`, coordinates, ownership relationships, customized settings, and historical `MeterReadings` are preserved intact.
3. **Restrictive Deletion:** `Bills` → `Meters` and `Bills` → `Users` use `Restrict` delete behavior so meters or consumers with financial records cannot be hard-deleted (use `Status = 'Deactivated'`).
4. **Ownership Changes & Daily Reconciliation:** `Bill.UserId` snapshots the consumer who owned the meter at generation time. For `BillDays` in slab mode, `FixedCharge + TaxAmount` is allocated transparently (any 1-paise rounding remainder placed on the final day) so `SUM(BillDays.Cost) == EnergyCharge + FixedCharge + TaxAmount` (`TotalAmount` before `LateFee`), with `LateFee` shown separately.

---

## 6. Reading Ingestion and Aggregation Semantics

- **Precision:** `decimal(16, 6)` for `MeterReading.ReadingValue`, `MeterReading.Consumption`, `Meter.LastReading`, `Bill.TotalConsumption`, and `BillDay.MeterReading`/`Consumption` preserves sub-minute simulator intervals accurately without premature rounding or artificial `0.01 kWh` inflation. Monetary columns retain `decimal(12, 2)`.
- **UTC & Serialization:** All `ReadingTime` values are stored in UTC (`DateTimeKind.Utc`). `IMeterReadingIngestor` acquires a per-meter transaction-scoped PostgreSQL advisory lock (`pg_advisory_xact_lock`) or row lock (`FOR UPDATE` on `Meters`) before validating monotonic cumulative values, calculating interval `Consumption`, inserting `MeterReading`, and updating `Meter.LastReading` atomically.
- **Resets & Gaps:** Negative cumulative deltas are rejected unless `AllowReset = true` (manual/admin), in which case `Consumption` is recorded without negative deltas. Missing intervals (gaps) are never fabricated.
- **Rollup Compatibility & Double-Counting:** `ReportingTimeHelper.DeduplicateHourlyAndDailyRollups` remains active for historical seeded data; live simulator readings use exact UTC timestamps and `Source = "SmartMeter"`.
- **Recoverable Alert Evaluation:** `Meters.LastAlertEvaluatedReadingId` tracks the latest reading evaluated by `A01`, allowing `MDMS.Worker` to resume alert evaluation after restarts without creating a `BusinessEvents` row for every simulator reading.
- **Last-Sync Semantics:** `LastSyncedAtUtc` is derived from `MAX(MeterReadings.ReadingTime)` within the user's authorized scope.

---

## 7. Shared API Contracts

> **Status:** **Proposed — Pending Review**. All endpoints require JWT Bearer auth (`FallbackPolicy`) unless marked `[AllowAnonymous]`, return `ProblemDetails` / `ValidationProblemDetails` on error, and reuse `PagedQuery` / `PagedResult<T>`.

| Method & Canonical Route | Policy / Scope | Purpose | Key Request / Response Fields |
|---|---|---|---|
| `POST /api/billing/generate` | `EnterpriseOnly` | Generate bills for a month (`BillingMonth` `yyyy-MM`, optional `MeterIds[]`) | Req: `{ billingMonth, meterIds?, dryRun }` → Res: `{ billingMonth, tariffMode, generatedCount, skippedCount, skippedItems[] }` |
| `GET /api/bills/{id}/details` | `AllRoles` (scoped) | Extended bill + charge breakdown + `BillDays` (`M06.2` extends `BillDetailDto` with trailing Phase 3 fields) | Adds `meterId`, `meterNumber`, `billingPeriodStart`, `billingPeriodEnd`, `tariffMode`, `tariffSnapshotJson`, `energyCharge`, `fixedCharge`, `taxAmount`, `lateFee`, `currency`, `generatedAtUtc`, `lateFeeAppliedAtUtc` |
| `POST /api/bills/{id}/payments/order` | `ConsumerOnly` (own bill) | Create Razorpay Test Mode order or Mock order | Req: `{ provider, paymentMethod, idempotencyKey }` → Res: `{ paymentTransactionId, provider, orderId, amountMinorUnits, currency, razorpayKeyId? }` |
| `POST /api/bills/{id}/payments/mock` | `ConsumerOnly` (own bill) | Execute simulated mock payment | Req: `{ paymentTransactionId, paymentMethod, simulateOutcome? }` → Res: `PaymentResultDto` |
| `POST /api/payments/razorpay/verify` | `ConsumerOnly` (own bill) | Verify Razorpay checkout signature & capture | Req: `{ paymentTransactionId, razorpayOrderId, razorpayPaymentId, razorpaySignature }` → Res: `PaymentResultDto` |
| `POST /api/payments/razorpay/webhook` | `[AllowAnonymous]` (HMAC) | Razorpay webhook (`payment.captured`, `payment.failed`) | Raw body + `X-Razorpay-Signature` → `200 OK` |
| `GET /api/payments/paged` | `AllRoles` (scoped) | Scoped payment transaction history | `PagedResult<PaymentTransactionDto>` |
| `GET /api/payments/{id}/receipt` | `AllRoles` (own/scoped) | Download QuestPDF receipt (`application/pdf`) | `Succeeded` payments only (`409` if not succeeded) |
| `POST /api/meter-commands/bulk` | `EnterpriseOrZoneAdmin` | Submit `PingMeter` or `RequestLatestReading` batch | Req: `{ commandType, meterIds[] }` → `202 Accepted` `{ requestId, correlationId, status, totalCount }` |
| `GET /api/meter-commands/paged` | `EnterpriseOrZoneAdmin` | List bulk command requests | `PagedResult<BulkCommandRequestDto>` |
| `GET /api/meter-commands/{requestId}` | `EnterpriseOrZoneAdmin` | Batch summary + aggregate counts | `{ requestId, status, totalCount, succeededCount, failedCount, pendingCount }` |
| `GET /api/meter-commands/{requestId}/commands` | `EnterpriseOrZoneAdmin` | Paged individual meter command results | `PagedResult<MeterCommandDto>` |
| `GET /api/alerts/paged` | `AllRoles` (scoped) | Extended with `ruleType` filter & metadata | Adds `ruleType`, `observedValue`, `thresholdValue`, `acknowledgedBy`, `resolvedBy`, `resolutionNote` |
| `GET /api/notifications/deliveries/paged` | `AllRoles` (scoped) | Per-channel delivery status (`S01`) | `PagedResult<NotificationDeliveryDto>` |
| `PUT /api/EnterpriseSettings/current` | `EnterpriseOnly` | Extended with `tariffMode`, `fixedTariffRate`, `dateFormat` | Validates `FixedTariffRate > 0` |
| `GET /api/EnterpriseSettings/permissions` & `PUT` | `EnterpriseOnly` | View/update editable `RolePermissions` (`Extra`) | Rejects revoking core Enterprise admin access |
| `POST /api/EnterpriseSettings/retention/run` | `EnterpriseOnly` + `retention.execute` | Preview or run retention cleanup (`A02`) | Req: `{ dryRun: true/false }` → `RetentionRunResultDto` with counts, preservation count, UTC cutoffs, configured days, summary, execution time and actor ID; concurrent run returns `409` |

**Representative JSON Payload (`POST /api/billing/generate` Response):**
```json
{
  "billingMonth": "2026-11",
  "tariffMode": "Slab",
  "generatedCount": 48,
  "skippedCount": 2,
  "skippedItems": [
    { "meterId": 12, "reason": "Bill already exists for 2026-11." }
  ]
}
```

---

## 8. Shared Service Interfaces (Implemented in `MDMS.Application/Interfaces/IPhase3Services.cs`)

| Interface | Implemented Signatures | Owner / Task |
|---|---|---|
| `IMeterReadingIngestor` | `Task<ReadingIngestionResult> IngestAsync(IngestReadingCommand command, CancellationToken ct)` | Manan (`M05`) |
| `ITariffCalculator` | `TariffCalculationResult Calculate(decimal units, TariffConfigSnapshot config)` | Manan (`M06`) |
| `IBillingService` | `Task<GenerateBillsResponse> GenerateMonthlyBillsAsync(GenerateBillsRequest request, int? actorUserId, CancellationToken ct)`; `Task<int> ProcessOverdueBillsAsync(CancellationToken ct)` | Manan (`M06`) |
| `IPaymentGateway` | `Task<GatewayOrderResult> CreateOrderAsync(...)`; `Task<GatewayVerificationResult> VerifyPaymentAsync(...)` | Manan (`M07`) |
| `IPaymentService` | `CreateOrderAsync(...)`, `ExecuteMockAsync(...)`, `VerifyRazorpayAsync(...)`, `HandleRazorpayWebhookAsync(...)` | Manan (`M07`) |
| `IBulkCommandPublisher` | `Task<bool> PublishAsync(MeterCommandMessage message, CancellationToken ct)` | Manan (`M03`/`M04`) |
| `IAlertEvaluator` | `Task<int> EvaluateBatchAsync(ReadingEvaluationBatch batch, CancellationToken ct)`; `Task<int> EvaluateInactiveMetersAsync(CancellationToken ct)` | Aroma (`A01`) |
| `INotificationDispatcher` | `Task DispatchEventAsync(string eventId, string eventType, string payloadJson, Guid correlationId, CancellationToken ct)`; `Task<int> RetryPendingDeliveriesAsync(CancellationToken ct)` | Sai Varsha (`S01`) |
| `ISmsSender` | `Task<SmsSendResult> SendAsync(string phoneNumber, string message, string? templateId, CancellationToken ct)` | Manan (`M08`) |
| `INotificationEmailSender` | `Task<EmailSendResult> SendNotificationEmailAsync(string recipientEmail, string recipientName, string subject, string htmlBody, string plainTextBody, CancellationToken ct)` | Sai Varsha (`S01`) |
| `IBusinessEventPublisher` | `void Stage<TPayload>(BusinessEventEnvelope<TPayload> envelope)` | Manan (`M02`/`M06`/`M07`/`A01`) |
| `IBusinessEventProcessor` | `Task<int> ProcessPendingAsync(int batchSize, CancellationToken ct)` | Manan / Sai Varsha (`S01`) |
| `IRetentionService` | `Task<RetentionRunResultDto> RunAsync(bool dryRun, int? actorUserId, CancellationToken ct)` | Aroma (`A02`) |
| `IRealtimeNotifier` | `Task PublishInvalidationAsync(RealtimeInvalidationEvent invalidation, CancellationToken ct)` | Manan (`M09`) |

---

## 9. Shared Event, Messaging & Configuration Contracts (Implemented in `MDMS.Application`)

1. **RabbitMQ Command Messages (`M03`–`M04`):** `MeterCommandMessage` (`MessageId`, `SchemaVersion`, `CorrelationId`, `CommandId`, `BatchRequestId`, `MeterId`, `CommandType`, `OccurredAtUtc`). Exchange: `mdms.commands`; Queue: `mdms.meter-commands`; Routing Key: `meter.command`.
2. **Durable Business Events (`BusinessEvents` + `Phase3Events.cs`):**
   - `BusinessEventEnvelope<TPayload>` (`EventId`, `EventType`, `SchemaVersion`, `OccurredAtUtc`, `CorrelationId`, `Payload`).
   - Payloads: `BillGeneratedPayload`, `BillOverduePayload`, `PaymentCompletedPayload`, `PaymentFailedPayload`, `AlertCreatedPayload`.
   - **Delivery Approach:** Staged via `IBusinessEventPublisher.Stage(...)` inside the same PostgreSQL transaction as the originating business write, then claimed and dispatched by `IBusinessEventProcessor` with bounded retries and lease expiration (`ClaimedAtUtc`, `LeaseExpiresAtUtc`).
3. **Recoverable Reading Evaluation (`A01`):** `ReadingEvaluationBatch` (`MeterId`, `ZoneId`, `OwnerUserId`, `FromExclusiveReadingId`, `ToInclusiveReadingId`, `LatestReadingTimeUtc`) paired with `Meters.LastAlertEvaluatedReadingId` avoids persisting a `BusinessEvents` row for every 10–30s simulator reading.
4. **SignalR Client Invalidation Messages (`M09`):**
   - `RealtimeInvalidationEvent` (`EventType`, `ScopeType`, `ScopeId`, `EntityId`, `OccurredAtUtc`, `CorrelationId`) posted by `MDMS.Worker` to `POST /internal/realtime/invalidate` (`X-MDMS-Internal-Key`).
   - `SignalRInvalidationMessage` (`EventType`, `ScopeType`, `ScopeId`, `EntityId`, `OccurredAtUtc`) broadcast via client method `"Invalidate"` to server-assigned groups (`role:EnterpriseAdmin`, `zone:{zoneId}`, `user:{userId}`).

### Configuration Conventions (`MDMS.Application/Configuration/Phase3Options.cs`)

| Section | Env Var Prefix | Key Properties & Defaults | Secret? | Owner |
|---|---|---|---|---|
| `ConnectionStrings` | `ConnectionStrings__DefaultConnection` | PostgreSQL / Neon connection string (required) | **Yes** | Manan / Aroma (`A03`) |
| `RabbitMq` | `RabbitMq__*` | `HostName=localhost`, `Port=5672`, `VirtualHost=/`, `UserName=guest`, `Password`, `ExchangeName=mdms.commands`, `QueueName=mdms.meter-commands`, `RoutingKey=meter.command`, `PrefetchCount=10` | `Password` **Yes** | Manan (`M03`) / Aroma (`A03`) |
| `Worker` | `Worker__*` | `MaxCommandAttempts=3`, `StaleClaimTimeoutSeconds=120`, `PendingPublishRecoveryIntervalSeconds=30` | No | Manan (`M03`) |
| `Simulator` | `Simulator__*` | `Enabled=false`, `IntervalSeconds=20`, `MaxMetersPerCycle=10`, `MeterSelectionStrategy=RoundRobin`, `BatchSize=10`, `EnableSpikes=true`, `EnableGaps=true` | No | Manan (`M05`) |
| `BillingScheduler` | `BillingScheduler__*` | `Enabled=true`, `CheckIntervalMinutes=60` | No | Manan (`M06`) |
| `BusinessEvents` | `BusinessEvents__*` | `PollIntervalSeconds=10`, `BatchSize=20`, `MaxAttempts=5`, `LeaseSeconds=60` | No | Manan / Sai Varsha |
| `Payments` | `Payments__*` | `EnableMockProvider=true`, `AllowMockInProduction=false`, `EnableRazorpay=false`, `OrderExpiryMinutes=30` | No | Manan (`M07`) |
| `Razorpay` | `Razorpay__*` | `KeyId` (`rzp_test_*`), `KeySecret`, `BaseUrl`, `RequestTimeoutSeconds=15`, `WebhookSecret` (deferred to M14–M15) | **Yes** | Manan (`M07`) |
| `PaymentReconciliation` | `PaymentReconciliation__*` | `Enabled=false`, `IntervalSeconds=120`, `BatchSize=50`, `OperationTimeoutSeconds=60`, `ProviderRetryCount=2`, `ExpiredOrderLookbackHours=48` | No | Manan (`M07.3`) |
| `Sms` | `Sms__*` | `Provider=Simulated`, `ApiKey`, `SenderId` | `ApiKey` **Yes** | Manan (`M08`) |
| `NotificationDelivery` | `NotificationDelivery__*` | `MaxAttempts=3`, `RetryIntervalSeconds=60`, `DueReminderDaysBefore=3` | No | Sai Varsha (`S01`) |
| `InternalRealtime` | `InternalRealtime__*` | `ApiBaseUrl=http://localhost:5175`, `InternalApiKey` | `InternalApiKey` **Yes** | Manan (`M09`) |
| `SignalR` | `SignalR__*` | `HubPath=/hubs/mdms`, `PollingFallbackIntervalSeconds=10` | No | Manan (`M09`) |
| `RetentionScheduler` | `RetentionScheduler__*` | `Enabled=false`, `DestructiveCleanupApproved=false`, `CheckIntervalHours=24`, `BatchSize=500` | No | Aroma (`A02`); enable approval only after M10 sign-off |

---

## 10. Worker and Scheduled-Job Boundaries

- **`MDMS.Worker` (`M03`):** Uses `IHostedService` / `BackgroundService` with `IServiceScopeFactory` creating a fresh `MdmsDbContext` per unit of work. Never calls HTTP-scoped `ICurrentUserService`.
- **Scheduled Jobs (Independently configurable via `SchedulerOptions`):**
  1. `ReadingSimulatorJob` (`M05`): Every 10–30s (configurable), active meters only.
  2. `InactiveMeterScanJob` (`A01`): Every 1 hour (or configurable), checks `InactiveMeterDuration`.
  3. `MonthlyBillingJob` (`M06`): Daily check on 1st of month in configured `EnterpriseSettings.TimeZone`.
  4. `OverdueBillJob` (`M06`): Daily check after midnight in configured `TimeZone`.
  5. `NotificationReminderAndRetryJob` (`S01`): Periodic due-soon reminders + bounded delivery retries.
  6. `RetentionCleanupHostedService` (`A02`): Configurable bounded-batch cleanup, gated by M10 approval.
- **Overlap & Restart Safety:** Each job uses an in-process `SemaphoreSlim(1, 1)` + database idempotency constraints (unique `(MeterId, BillingMonth)`, `UQ_Alerts_Unresolved_Meter_Rule`, `UQ_NotificationDeliveries_Event_User_Channel`, `UQ_MeterReadings_Time`) so restarts or concurrent runs never duplicate records.

---

## 11. Security, Concurrency and Idempotency

- **Alert Evaluation Rules (`A01` — Finalized Units & Windows):**
  - `HighConsumption`: Current business-day cumulative consumption strictly `> ZoneSetting.HighConsumptionThreshold` (default `25.00` kWh/day).
  - `LowConsumption`: Completed business-day consumption strictly `< ZoneSetting.LowConsumptionThreshold` (default `2.00` kWh/day) subject to sufficient valid reading coverage (never evaluate an incomplete day or inactive/missing-data meter).
  - `AbnormalFrequency`: Observed reading frequency in a 1-hour rolling window `> ZoneSetting.AbnormalReadingFrequency` (default `3`x) multiplier of the meter's expected reporting cadence (do not trigger merely because continuous simulation exceeds 3 readings/hour).
  - `InactiveMeter`: Elapsed time since last valid reading `> ZoneSetting.InactiveMeterDuration` days (default `30` days), with defined handling for newly commissioned meters without readings.
- **Concurrency:**
  - `Bills`: `ConcurrencyStamp` (`IsConcurrencyToken()`) + `UQ_Bills_Meter_Month`.
  - `PaymentTransactions`: `ConcurrencyStamp` (`IsConcurrencyToken()`) + `UQ_PaymentTransactions_SucceededBill` + `UQ_PaymentTransactions_ActiveOrder`.
  - `MeterCommands`: Atomic `UPDATE ... WHERE "Status" IN ('Pending','Queued')` claim before execution.
- **Webhook & SignalR Security:**
  - Webhook: `[AllowAnonymous]` with strict HMAC-SHA256 raw-body verification.
  - SignalR: `JwtBearerEvents.OnMessageReceived` reads `?access_token=` on `/hubs/mdms` without logging query strings; `CurrentUserService` validates DB status on connect.

---

## 12. Migration, Retention & Verification Sequence

1. **M02 Migration (`20261208111346_AddPhase3FoundationSchema`):**
   - Clears obsolete Phase 2 synthetic user-level `BillDays`/`Bills` and deduplicates any unresolved `Alerts` per `MeterId` before enforcing `FK_Bills_Meters` (`Restrict`), `UQ_Bills_Meter_Month`, and `UQ_Alerts_Unresolved_Meter_Rule`.
   - Upgrades `MeterReadings`, `Meters.LastReading`, and `BillDays` reading/consumption precision to `decimal(16, 6)`.
   - Creates `PaymentTransactions`, `BulkCommandRequests`, `MeterCommands`, `NotificationDeliveries`, `BusinessEvents`, and `RolePermissions`.
   - Extends `Alerts`, `Notifications`, and `EnterpriseSettings` (`TariffMode`, `FixedTariffRate`, `DateFormat`, retention metadata).
   - **Rollback Limitation:** Dropping `UQ_Bills_User_Month` and regenerating meter-level bills is not reversibly down-migrated once multiple bills exist for the same `(UserId, BillingMonth)`.
2. **Retention Preservation Contract (`M10.1` / `A02`):**
   - **Eligible for cleanup:** `MeterReadings` strictly older than `RetentionPolicyHelper.ComputeUtcCutoff(nowUtc, DataRetentionPeriod)` (default 365 days, bounds `1..3650`) and `AuditLogs` strictly older than `RetentionPolicyHelper.ComputeUtcCutoff(nowUtc, AuditLogRetention)` (default 180 days, bounds `1..3650`). If a retention period is `null` or outside `1..3650`, that category's cleanup is skipped.
   - **Preserved:** All `Bills`, `BillDays`, `PaymentTransactions`, `BulkCommandRequests`, `MeterCommands`, readings at or after `RetentionPolicyHelper.ComputeActiveBillingPeriodStartUtc(nowUtc, TimeZone)` (active business-timezone billing period), and the latest boundary reading per meter required for next-month opening-reading / cumulative-reading continuity (including `Meter.LastReading` / `Meter.LastAlertEvaluatedReadingId` references).
   - **Coexistence:** Existing hourly/daily `MeterReadings` rollups remain deduplicated via `ReportingTimeHelper.DeduplicateHourlyAndDailyRollups`; no separate aggregate table is required.
   - **Dry-Run:** `IRetentionService.RunAsync(dryRun: true, actorUserId, ct)` performs zero destructive writes, zero mutations to `MeterReadings`/`AuditLogs`, and returns `RetentionRunResultDto` (`ReadingsAffected`, `AuditLogsAffected`, `ReadingsPreservedForBilling`, `DataRetentionCutoffUtc`, `AuditLogRetentionCutoffUtc`, `DataRetentionDays`, `AuditLogRetentionDays`, `ActorUserId`).
   - **Approved cleanup semantics (A02):** Hard-delete eligible `MeterReadings` and `AuditLogs`; apply audit retention uniformly with no category exemptions. Preserve readings in unbilled consumption periods, all readings needed for billing boundaries, and the latest reading per meter for billing/simulator continuity. Never delete `Bills`, `BillDays`, `PaymentTransactions`, or other financial records.
   - **Dry-Run:** `IRetentionService.RunAsync(dryRun: true, actorUserId, ct)` is strictly read-only and returns eligible deletion counts and cutoffs. It does not write audit rows or update retention-run metadata.
   - **Live execution:** use bounded batches and a transaction-safe, rerunnable cleanup. Only after a successful live run (including a zero-deletion run), update `EnterpriseSetting.LastRetentionRunAtUtc` and `LastRetentionSummary` and write an `IAuditWriter` entry with action `Retention.Execute`, actor (`null` for Worker; Enterprise Admin ID for manual runs), outcome, and aggregate counts only.
   - **Overlap and enablement:** manual and scheduled runs share one execution gate. Scheduled destructive cleanup remains disabled unless `RetentionScheduler:Enabled=true` and `RetentionScheduler:DestructiveCleanupApproved=true`; the latter is the M10 retention-boundary sign-off gate. No unresolved retention-policy decisions remain after the A02 approval.
3. **Verification:** Verified on disposable fresh PostgreSQL (`Scenario A`) and disposable Phase 2 DB upgrade (`Scenario B`) in `M02Phase3FoundationTests`. Applying `dotnet ef database update` + `--seed` to the shared local development database requires explicit authorization because it regenerates the 576 synthetic Phase 2 user-level bills into meter-level bills.

---

## 13. Task Ownership and Parallel Development Handoffs (G1)

| Recipient | Task | Ready Now (Using Implemented M02 Types / Mocks) | Blocked Until Implementation |
|---|---|---|---|
| **Aroma** | `A01` Alert Engine | Rule evaluation logic & unit tests against `IAlertEvaluator`, `Alert`, `ZoneSetting`, `AlertRuleType`, `ReadingEvaluationBatch` | Live reading trigger requires `M05` (`IMeterReadingIngestor`); Worker scheduling requires `M03` |
| **Aroma** | `A02` Retention | Dry-run & bounded batch cleanup against `IRetentionService`, `RetentionRunResultDto`, `EnterpriseSetting` | Enablement requires `M10` retention policy sign-off |
| **Aroma** | `A03` Docker & Compose | Dockerfiles (`Web`, `API`, `React`) & `docker-compose.yml` skeleton using `Phase3Options` env vars | Full Worker/RabbitMQ container test requires `M03`/`M04` |
| **Sai Varsha** | `S01` Notifications | `INotificationDispatcher`, `IBusinessEventProcessor`, email templates (`INotificationEmailSender`), preference precedence tests with mocked `ISmsSender` | Real SMS delivery requires `M08` + DLT approval; live events require `M06`/`M07`/`A01` |
| **Sai Varsha** | `S02` Receipts & History | QuestPDF receipt layout & scoped history query against `PaymentTransaction`, `PaymentTransactionDto`, `PaymentReceiptMetadataDto` | Live payment records require `M07` (`IPaymentService`) |
| **Frontend (`M11`–`M12`, `A04`–`A05`, `S03`–`S04`)** | UI Scaffolding | Typed DTOs, status enums, and planned API routes (`§7`) | Live integration blocked on respective backend endpoints & `M09` SignalR |

---

## 14. Remaining External Dependencies & Deferred Decisions

1. **Razorpay & SMS External Onboarding:** Test Mode `KeyId`/`KeySecret`/`WebhookSecret` (`M07`) and SMS provider / India DLT approval (`M08`) remain external dependencies (`MockPaymentGateway` and `SimulatedSmsSender` unblock local dev).
2. **`AutoLogoutTimer` Consistency (`M10`):** Verify React (30s activity heartbeat) and Razor (`OnValidatePrincipal` on cookie requests) idle-timeout alignment.
3. **Cloud Hosting Platform (`M14`):** Deferred to deployment stage.

---

## 15. M02 & M03 Implementation Status

- **Implemented & Verified in M02:** EF Core entities, `MdmsDbContext` configurations, migration `20261208111346_AddPhase3FoundationSchema`, updated `MdmsDbSeeder` & `MdmsSeedValidator`, `Phase3Enums.cs`, `Phase3BillingPaymentDtos.cs`, `Phase3OperationsDtos.cs`, `Phase3Events.cs`, `IPhase3Services.cs`, `Phase3Options.cs`, and PostgreSQL constraint/upgrade tests (`M02Phase3FoundationTests`).
- **Implemented & Verified in M03:** `backend/MDMS.Worker` (`net10.0`), `RabbitMQ.Client` `7.3.0` connection/topology/publisher/consumer infrastructure (`MDMS.Infrastructure/Messaging/`), `IBulkCommandPublisher` (`RabbitMqBulkCommandPublisher`), `IMeterCommandMessageHandler` / `CommandProcessingOutcome`, `RabbitMqOptions`/`WorkerOptions` validation, production consumer safety gate (`Worker:EnableCommandConsumer = false`), and unit + live RabbitMQ integration tests (`M03RabbitMqUnitTests`, `M03RabbitMqIntegrationTests`).
- **Implemented & Verified in M04:** `MeterCommandsController` (`/api/meter-commands/*`), `MeterCommandService` (scoped submission, idempotency, history/summary/command reads), `MeterCommandMessageHandler` (atomic PostgreSQL claiming, deterministic `PingMeter`, read-only `RequestLatestReading`, concurrency-safe batch aggregation, system audit logging), `CommandRecoveryService` + `CommandRecoveryHostedService` (bounded durable recovery for `Pending`, stale `Queued`, and expired `Processing` leases), `Worker:EnableCommandConsumer = true` in `MDMS.Worker/appsettings.Development.json`, and `M04BulkCommandsTests`.
- **Implemented & Verified in M05:** `MeterReadingIngestor` (`IMeterReadingIngestor` with `SELECT ... FOR UPDATE` per-meter row locking, `decimal(16,6)` precision, UTC normalization, duplicate/conflict/out-of-order/decrease protection, and post-commit `IAlertEvaluator` / `IRealtimeNotifier` handoffs), `ReadingSimulatorService` + `ReadingSimulatorHostedService` (fair `RoundRobin` active-meter selection, category/time-of-day load curves, bounded startup/long-gap handling, configurable spikes/gaps, and dynamic `Meter.ExpectedReportingIntervalSeconds`), `ReportingTimeHelper.IsDailyRollup` live-reading safety, `DashboardReadService` rollup deduplication + `EnterpriseDashboardDto.LastSyncedAtUtc`, and `M05ReadingSimulatorAndIngestionTests`.
- **Pending in Later Tasks:** Business engines (`M06`–`M10`, `A01`–`A03`, `S01`–`S02`), and frontend integrations (`M11`–`M12`, `A04`–`A05`, `S03`–`S04`).
