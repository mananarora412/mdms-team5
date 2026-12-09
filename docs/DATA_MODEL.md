# MDMS PostgreSQL Data Model (Phase 3 Foundation — M02)

> **Authoritative Schema:** `backend/MDMS.Domain/Entities/` + `backend/MDMS.Infrastructure/Persistence/MdmsDbContext.cs` + `backend/MDMS.Infrastructure/Migrations/` (latest: `20261208111346_AddPhase3FoundationSchema`).

## Phase 3 Schema Summary (Implemented in M02)

### Core & Phase 3 Entities
| Table | PK | Key Columns, Precision & Constraints |
|---|---|---|
| `Users` (`User : IdentityUser<int>`) | `UserId` (`int`) | `ZoneId` (`int?`), `Phone` (`varchar(15)`), `Status` (`Active\|Deactivated\|Pending`), `LastActivityAtUtc`, `UQ_AspNetUserRoles_UserId` |
| `Zones` / `ZoneSettings` | `ZoneId` / `SettingId` | `Latitude`/`Longitude` (`decimal(9,6)`), `ZoneSettings` 1:1 with `Zones` (`High=25.00`, `Low=2.00`, `AbnormalFreq=3`, `InactiveDays=30`) |
| `Meters` | `MeterId` (`int`) | `OwnerUserId`, `ZoneId`, `LastReading` (`decimal(16,6)`), `ExpectedReportingIntervalSeconds` (`int?`), `LastAlertEvaluatedReadingId` (`bigint?`), `IX_Meters_ZoneId_Status` |
| `MeterReadings` | `ReadingId` (`bigint`) | `ReadingValue` (`decimal(16,6)`), `Consumption` (`decimal(16,6)?`), `ReadingTime` (UTC), `UQ_MeterReadings_Time (MeterId, ReadingTime)` |
| `Bills` | `BillId` (`int`) | `MeterId` (`int NOT NULL`, `Restrict`), `UserId` (`int`, `Restrict`), `BillingMonth`, `BillingPeriodStart`/`End`, `TotalConsumption` (`decimal(16,6)`), `TariffMode` (`Slab\|Fixed`), `TariffSnapshotJson` (`jsonb`), `EnergyCharge`, `FixedCharge`, `TaxAmount`, `LateFee`, `TotalAmount` (`decimal(12,2)`), `Currency` (`INR`), `DueDate` (12th), `ConcurrencyStamp`, `UQ_Bills_Meter_Month`, `IX_Bills_Status_DueDate` |
| `BillDays` | `BillDayId` (`int`) | `MeterReading` (`decimal(16,6)`), `Consumption` (`decimal(16,6)`), `Cost` (`decimal(12,2)`), `UQ_BillDays_Date (BillId, ReadingDate)` |
| `PaymentTransactions` | `PaymentTransactionId` (`bigint`) | `BillId`, `UserId`, `Provider` (`Mock\|Razorpay`), `Amount`/`ReservedAmount` (`decimal(12,2)`), `AmountMinorUnits` (`bigint`), `Status` (`Created\|PendingVerification\|CapturedUnapplied\|Succeeded\|Failed\|Cancelled\|Expired`), `ConcurrencyStamp`, `UQ_PaymentTransactions_SucceededBill`, `UQ_PaymentTransactions_ActiveOrder`, `UQ_PaymentTransactions_GatewayPaymentId`, `UQ_PaymentTransactions_GatewayOrderId`, `UQ_PaymentTransactions_IdempotencyKey` |
| `BulkCommandRequests` | `RequestId` (`bigint`) | `CorrelationId` (`uuid`), `IdempotencyKey`, `CommandType` (`PingMeter\|RequestLatestReading`), `Status` (`Pending\|InProgress\|Completed\|CompletedWithErrors\|Failed`) |
| `MeterCommands` | `CommandId` (`bigint`) | `RequestId`, `MeterId` (`Restrict`), `Status` (`Pending\|Queued\|Processing\|Succeeded\|Failed`), `AttemptCount`, `MessageId`, `ResultSummary`, `ResultPayloadJson` (`jsonb`), `ClaimedAtUtc`, `LeaseExpiresAtUtc`, `UQ_MeterCommands_Request_Meter` |
| `Alerts` | `AlertId` (`int`) | `RuleType` (`HighConsumption\|LowConsumption\|AbnormalFrequency\|InactiveMeter\|Manual`), `ObservedValue`/`ThresholdValue` (`decimal(16,6)?`), `EvaluationWindowStartUtc`/`EndUtc`, `AcknowledgedByUserId`/`AtUtc`, `ResolvedByUserId`/`AtUtc`, `ResolutionNote`, `UQ_Alerts_Unresolved_Meter_Rule` (`Open\|Acknowledged`), `IX_Alerts_ZoneId_Status_Severity` |
| `Notifications` | `NotificationId` (`int`) | `EventId`, `RelatedEntityType`, `RelatedEntityId`, `UQ_Notifications_Event_User` |
| `NotificationDeliveries` | `DeliveryId` (`bigint`) | `EventId`, `RecipientUserId`, `Channel` (`InApp\|Email\|Sms`), `Status` (`Pending\|Processing\|ProviderAccepted\|ConfirmedDelivered\|RetryableFailed\|TerminalFailed\|Simulated\|SuppressedByPreference`), `ProviderAcceptedAtUtc`, `ConfirmedDeliveredAtUtc`, `UQ_NotificationDeliveries_Event_User_Channel` |
| `BusinessEvents` | `EventId` (`varchar(100)`) | `EventType`, `SchemaVersion`, `PayloadJson` (`jsonb`), `CorrelationId`, `Status` (`Pending\|Processing\|Completed\|Failed`), `AttemptCount`, `NextAttemptAtUtc`, `ClaimedAtUtc`, `LeaseExpiresAtUtc` |
| `EnterpriseSettings` | `SettingId` (`int`) | Adds `TariffMode` (`Slab\|Fixed`), `FixedTariffRate` (`decimal(10,2)` default `5.00`), `DateFormat` (`dd/MM/yyyy`), `LastRetentionRunAtUtc`, `LastRetentionSummary` |
| `RolePermissions` | `PermissionId` (`int`) | `RoleName`, `PermissionKey`, `IsGranted`, `UQ_RolePermissions_Role_Key` |

`Users.LastActivityAtUtc` and the single `EnterpriseSettings.AutoLogoutTimer` setting implement inactivity timeout state. Activity timestamps are UTC. Enterprise changes are read dynamically by API authentication and apply to existing sessions at the next protected request; JWT `exp` and Razor cookie expiry remain independent absolute limits.

### Migration & Seed Transition Notes
- `20261208111346_AddPhase3FoundationSchema` clears obsolete Phase 2 synthetic user-level `BillDays`/`Bills` and deduplicates unresolved `Alerts` before enforcing `FK_Bills_Meters` and `UQ_Alerts_Unresolved_Meter_Rule`.
- `MdmsDbSeeder` regenerates meter-level `Bills` (with `Slab` and `Fixed` examples, 12th-of-month due dates), reconciled `BillDays`, `Mock` `PaymentTransactions`, `Simulated` `NotificationDeliveries`, and default `RolePermissions`, while preserving `Users`, passwords, `Zones`, `ZoneSettings`, `Meters`, and `MeterReadings`. In `M06.1`, `MdmsDbSeeder` was updated to reuse `TariffCalculator` (`MidpointRounding.AwayFromZero`), `TariffSnapshotDocument` (`version: 1`), `BillingPeriodHelper`, and `DailyCostAllocator` so `SUM(BillDays.Cost) == TotalAmount - LateFee`.

---

# Historical Phase 1 JSON Mock Data Model

> This is a historical reference for the retired Phase 1 JSON Server dataset. A08 removed `db.json`, its generator/validator, and the JSON Server dependency from the active React application. Do not use this document to seed or run the Phase 2 PostgreSQL database; use the backend migrations and seeder instead.

## 1. Former Generation & Validation

The generator, validator, and JSON Server described in the original Phase 1 material have been retired from the active application. The sections below document the former mock data shape for historical context only.

## 2. Date Coverage & Aggregation Methodology

- **Reference cut-off:** `2026-11-28T12:00:00` (`REFERENCE_DATE = 2026-11-28`, `REFERENCE_HOUR = 12`). No future readings exist past this timestamp.
- **Daily meter history (`meterDailyReadings`):** `2025-11-01` through `2026-11-28` (393 days) for all 60 meters.
- **Hourly telemetry (`meterReadings`):** Last 7 days (`2026-11-22` through `2026-11-28T12:00:00`) for all Active meters. For each day in this window, `meterDailyReadings.consumption` equals the exact sum of that meter's hourly `meterReadings.consumption` (partial day on `2026-11-28` marked `isPartial: true`).
- **Billing history (`bills` & `billDays`):** 12 completed billing months (`2025-11-01` through `2026-10-01`) per consumer, generated on the 1st of the following month.
  - `billDays` has one row per `(billId, meterId, readingDate)` derived directly from `meterDailyReadings`.
  - `bill.totalConsumption === sum(billDays.consumption)`
  - `bill.energyCharge === sum(billDays.cost)` (Domestic: `6.5` INR/kWh, Commercial: `8.5` INR/kWh)
  - `bill.fixedCharge = 75.00 * meterCount`, `bill.taxAmount = round2((energyCharge + fixedCharge) * 0.05)`
  - `bill.totalAmount === round2(energyCharge + fixedCharge + taxAmount)`
- **Pre-aggregated chart series (`consumptionSeries`):** Derived strictly from `meterReadings` (Day) and `meterDailyReadings` (Week, Month, Year) across `meter`, `user`, `zone`, and `enterprise` scopes, with `currentKwh`, `previousKwh`, and `isPartial`.

## 3. Collections & Relationships

| Collection | Count | Primary Keys | Foreign Keys & Relationships |
|---|---|---|---|
| `zones` | 4 | `id`, `zoneId` | `adminUserId -> users.userId` |
| `users` | 53 | `id`, `userId` | `zoneId -> zones.zoneId` (`null` for `EnterpriseAdmin`) |
| `meters` | 60 | `id`, `meterId` | `ownerUserId -> users.userId`, `zoneId -> zones.zoneId` (1 owner, 1 zone) |
| `bills` | 576 | `id`, `billId` | `userId -> users.userId`, `zoneId -> zones.zoneId`, `meterIds[]` |
| `billDays` | 21,900 | `id`, `billDayId` | `billId -> bills.billId`, `meterId -> meters.meterId`, `userId`, `zoneId` |
| `meterDailyReadings` | 23,580 | `id`, `dailyReadingId` | `meterId -> meters.meterId`, `userId`, `zoneId` |
| `meterReadings` | 8,164 | `id`, `readingId` | `meterId -> meters.meterId`, `userId`, `zoneId` |
| `consumptionSeries` | 5,424 | `id`, `seriesId` | `scope` (`meter`/`user`/`zone`/`enterprise`), `scopeId`, `meterId`, `userId`, `zoneId` |
| `alerts` | 36 | `id`, `alertId` | `zoneId -> zones.zoneId`, `meterId -> meters.meterId`, `userId -> users.userId` |
| `notifications` | 120 | `id`, `notificationId` | `userId -> users.userId`, `zoneId -> zones.zoneId`, `meterId` |
| `auditLogs` | 60 | `id`, `logId` | `userId -> users.userId`, `zoneId` |
| `zoneSettings` | 4 | `id`, `settingId` | `zoneId -> zones.zoneId` |
| `enterpriseSettings` | 1 | `id`, `settingId` | Organization-wide settings |

> Note: String `id` is included alongside numeric domain keys (`zoneId`, `userId`, etc.) so both `GET /resource/:id` and `GET /resource?domainId=...` work in `json-server@1.0.0-beta.15`.

## 4. Enums

- **User `role`:** `Consumer` | `ZoneAdmin` | `EnterpriseAdmin`
- **User / Zone / Meter `status`:** `Active` | `Deactivated`
- **Meter `tariffCategory`:** `Domestic` | `Commercial`
- **Bill `status`:** `Paid` | `Pending` | `Overdue`
- **Alert `severity`:** `Critical` | `High` | `Medium` | `Low`
- **Alert `status`:** `Open` | `Acknowledged` | `Resolved`
- **Notification `type`:** `Billing` | `Payment` | `HighConsumption` | `Maintenance`
- **AuditLog `status`:** `Success` | `Failed` | `Denied` | `Warning`
- **ConsumptionSeries `timeRange`:** `Day` | `Week` | `Month` | `Year`

## 5. Demo Identifiers

| Role | Name | Email | `userId` | `zoneId` | Notes |
|---|---|---|---|---|---|
| Enterprise Admin | Enterprise Admin | `mdms.demo.enterprise@example.com` | `53` | `null` | All zones |
| Zone Admin (Mangalore) | Mangalore Zone Admin | `mdms.demo.admin.mangalore@example.com` | `1` | `1` | 12 consumers, 15 meters |
| Zone Admin (Udupi) | Udupi Zone Admin | `mdms.demo.admin.udupi@example.com` | `14` | `2` | 12 consumers, 15 meters |
| Zone Admin (Surathkal) | Surathkal Zone Admin | `mdms.demo.admin.surathkal@example.com` | `27` | `3` | 12 consumers, 15 meters |
| Zone Admin (Mulki) | Mulki Zone Admin | `mdms.demo.admin.mulki@example.com` | `40` | `4` | 12 consumers, 15 meters |
| End-user (Default Demo) | Mangalore Customer 01 | `mdms.demo.mangalore01@example.com` | `2` | `1` | Owns 2 meters (`meterId` 1, 2) |

## 6. Supported JSON Server v1.0.0-beta.15 Query Examples

JSON Server `1.0.0-beta.15` uses `:gte`, `:lte`, `:contains`, `_sort`, `_page`, and `_per_page` (paginated responses return `{ data, items, pages, first, prev, next, last }`):

```text
GET /zones/1
GET /meters?zoneId=1&_page=1&_per_page=10
GET /meters?ownerUserId=2
GET /bills?userId=2&_sort=-billingMonth&_page=1&_per_page=6
GET /billDays?billId=1&meterId=1&_sort=readingDate
GET /meterDailyReadings?meterId=1&readingDate:gte=2026-11-01&readingDate:lte=2026-11-28&_sort=readingDate
GET /meterReadings?meterId=1&readingDate=2026-11-28&_sort=hour
GET /consumptionSeries?scope=user&scopeId=2&timeRange=Week&_sort=bucketIndex
GET /alerts?zoneId=3&severity=Critical
GET /notifications?userId=2&isRead=false&_sort=-createdAt
GET /auditLogs?status=Failed&_sort=-timestamp
GET /zoneSettings?zoneId=1
GET /enterpriseSettings/1
```

## 7. Additive Schema Changes

- Added `id` (string) to all collection items for `/:name/:id` route compatibility in `json-server@1.0.0-beta.15`.
- Added `meterDailyReadings` and `consumptionSeries` collections.
- Added `emailNotifications`, `smsNotifications`, `lastSynced` to `users`.
- Added `lastSynced`, `dataSource` to `meters`.
- Added `zoneId`, `meterIds`, `meterCount`, `totalConsumption`, `energyCharge`, `fixedCharge`, `taxAmount` to `bills`; added `userId`, `zoneId`, `meterId`, `meterNumber` to `billDays`.
- Added `userId`, `zoneId`, `readingDate`, `hour`, `readingDifference`, `notes` to `meterReadings`.
- Added `meterNumber`, `userId` to `alerts`; `zoneId`, `meterId` to `notifications`; `userName`, `userRole`, `zoneId` to `auditLogs`; `updatedAt` to `zoneSettings` and `enterpriseSettings`.
