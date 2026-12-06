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
