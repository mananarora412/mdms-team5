# MDMS Backend Technical Reference

Authoritative technical reference for the shared MDMS backend following Tasks 1–3. For setup commands, connection-string examples, and the full route inventory, see [backend/README.md](../backend/README.md).

## 1. Overview and technology stack

- **Framework:** ASP.NET Core Web API targeting `.NET 10` (`net10.0`).
- **ORM & Database:** Entity Framework Core `10.0.0` with PostgreSQL via `Npgsql.EntityFrameworkCore.PostgreSQL` `10.0.0` (verified against PostgreSQL `18.7`).
- **OpenAPI:** `Microsoft.AspNetCore.OpenApi` `10.0.14` mapped in Development at `/openapi/v1.json`.
- **Current status:** Provides read-only HTTP `GET` endpoints backed by PostgreSQL for 11 core entities (with 13 domain entities in the schema).
- **Frontend relationship:** `frontend-razor/MDMS.Web` consumes this API via typed `HttpClient` services (`ApiSettings:BaseUrl`); `frontend-react/` continues using JSON Server until React Phase 2.

## 2. Layered architecture and dependency boundaries

```text
backend/
├── MDMS.Domain/          # Entities and core domain structures (no project/NuGet dependencies)
├── MDMS.Application/     # Read DTOs and service interfaces (references MDMS.Domain)
├── MDMS.Infrastructure/  # MdmsDbContext, Npgsql DI, Migrations/, MdmsDbSeeder, ReadServices (references Domain & Application)
└── MDMS.API/             # Thin REST controllers, ExceptionHandlingMiddleware, Program.cs, OpenAPI (references Application & Infrastructure)
```

- **Dependency direction:** Dependencies point inward (`MDMS.API` → `MDMS.Application` & `MDMS.Infrastructure` → `MDMS.Domain`).
- **Controllers:** Must remain thin and depend only on `MDMS.Application.Interfaces` (`I*ReadService`). Never reference `MdmsDbContext` or EF Core in `MDMS.API` controllers.
- **Infrastructure isolation:** Database-provider-specific configuration (`UseNpgsql`), EF Core mappings, migrations, and query implementations reside in `MDMS.Infrastructure`.
- **Async operations:** All EF Core queries and controller actions are asynchronous (`async`/`await` with `CancellationToken`) and use `.AsNoTracking()` for read queries.

## 3. Existing API implementation conventions

- **Controllers:** Attribute-routed `[Route("api/[controller]")]`, `[ApiController]` classes in `MDMS.API/Controllers/` injecting a single `I*ReadService` via primary constructor.
- **DTOs & Interfaces:** Immutable positional `record` DTOs in `MDMS.Application/DTOs/ReadDtos.cs` and interfaces in `MDMS.Application/Interfaces/`.
- **Error handling:**
  - Single-item `GET` endpoints return `404 NotFound(new { message = "<Entity> not found" })` when no record matches.
  - Unhandled exceptions are caught by `ExceptionHandlingMiddleware` (`MDMS.API/Middleware/ExceptionHandlingMiddleware.cs`), logged, and returned as `500` JSON `{ "message": "An unexpected error occurred while processing the request." }`.
- **Contract stability:** Preserve existing routes and DTO shapes unless coordinated with frontend consumers.
- **Route inventory:** Maintained in [backend/README.md](../backend/README.md#existing-read-api-coverage).
- **Shared Phase 1 API conventions & pagination:** Refer to [docs/API_CONVENTIONS.md](./API_CONVENTIONS.md) for `/paged` routes, `PagedResult<T>`, `PagedQuery`, `ToPagedResultAsync`, filtering/sorting, IST (`Asia/Kolkata`) reporting boundaries, chart granularity, validation errors, and dashboard/analytics contracts.

## 4. PostgreSQL and EF Core conventions

- **Provider & DI:** Configured in `MDMS.Infrastructure/DependencyInjection.cs` (`AddInfrastructure`) using `options.UseNpgsql(connectionString)`.
- **DbContext & Migrations:** `MdmsDbContext` lives in `MDMS.Infrastructure/Persistence/MdmsDbContext.cs`. EF Core migrations in `MDMS.Infrastructure/Migrations/` (`20261202074503_InitialCreate`, `20261202093442_CompletePhase1Schema`) are the authoritative schema mechanism.
- **Type & default mappings:**
  - `DateTime` / `DateTime?` properties map to `timestamp with time zone` (`timestamptz`) and **must use `DateTimeKind.Utc`** (e.g., `DateTime.UtcNow`) when written by C# code.
  - Server-side timestamp defaults use `HasDefaultValueSql("CURRENT_TIMESTAMP")`.
  - `DateOnly` / `DateOnly?` properties map to PostgreSQL `date`.
  - Monetary and reading values use `decimal(12, 2)` (`numeric(12,2)`).
  - Integer/bigint primary keys use `NpgsqlValueGenerationStrategy.IdentityByDefaultColumn`.
  - Domain `CHECK` constraints (`Zones`, `Users`, `UserStatusHistories`, `Meters`, `Bills`, `Alerts`) are defined via `ToTable(..., t => t.HasCheckConstraint(...))`.

### Migration safeguards

- Coordinate schema changes with the designated migration owner.
- Inspect existing migrations and `MdmsDbContextModelSnapshot.cs` before generating new migrations, and review generated `Up`/`Down` operations before applying.
- Preserve existing primary keys, foreign keys, unique constraints, check constraints, and indexes.
- Do not introduce competing schema initialization mechanisms or rewrite shared migration history without approval.
- Do not perform destructive database operations without explicit approval.

## 5. Existing owner-zone integrity constraint

`MDMS_DB` enforces that every meter's `OwnerUserId` and `ZoneId` match a valid `(UserId, ZoneId)` pair in `Users`, while allowing `EnterpriseAdmin` users to have `Users.ZoneId = NULL`.

- **Why the workaround exists:** In EF Core, configuring `HasPrincipalKey(p => new { p.UserId, p.ZoneId })` on `Meter.User` forces `User.ZoneId` to be non-nullable (`nullable: false`) in EF Core's model metadata, which breaks inserting `EnterpriseAdmin` users with `ZoneId = null`.
- **Current implementation:**
  - In `MdmsDbContext.cs`, `Meter.User` uses `.HasForeignKey(d => d.OwnerUserId)` (`FK_Meters_Users`) so `User.ZoneId` remains `int?` (`nullable: true`) in EF Core and `MdmsDbContextModelSnapshot.cs`.
  - In `20261202074503_InitialCreate.cs`, `migrationBuilder.Sql(...)` adds `UQ_Users_UserId_ZoneId_Key` (`UNIQUE ("UserId", "ZoneId")`) on `Users` and `FK_Meters_OwnerZone` (`FOREIGN KEY ("OwnerUserId", "ZoneId") REFERENCES "Users" ("UserId", "ZoneId")`) on `Meters`.
- **Rules for future changes:**
  - Because `FK_Meters_OwnerZone` and `UQ_Users_UserId_ZoneId_Key` are applied via raw SQL in the migration rather than the EF Core model, future agents modifying `User` or `Meter` mappings must inspect both `MdmsDbContext.cs` and the database constraints.
  - **Never** make `Users.ZoneId` non-nullable, and preserve `FK_Meters_OwnerZone` across any future table/FK migrations.

## 6. Database configuration and security

- **Configuration key:** `ConnectionStrings:DefaultConnection` (placeholder empty string in `appsettings.json`).
- **Validation:** `AddInfrastructure` throws `InvalidOperationException` on startup if `ConnectionStrings:DefaultConnection` is missing or whitespace, without exposing secret values.
- **Local & deployment portability:** Local development uses .NET User Secrets (`UserSecretsId` in `MDMS.API.csproj`); deployment environments use `ConnectionStrings__DefaultConnection` (supporting standard Npgsql parameters such as `SslMode=Require` for managed PostgreSQL services).
- **Security rules:** Never hardcode, log, commit, or document actual credentials or connection strings. Avoid assuming `localhost` or requiring PostgreSQL superuser privileges at runtime. Managed cloud PostgreSQL (e.g., Neon) compatibility is a design consideration; cloud deployment is not yet implemented.

## 7. Development seed mechanism

- **Implementation:** `MdmsDbSeeder.SeedAsync(MdmsDbContext, CancellationToken)` in `MDMS.Infrastructure/Persistence/MdmsDbSeeder.cs`.
- **Execution:** Invoked explicitly via `dotnet run --project backend/MDMS.API/MDMS.API.csproj -- --seed` (handled in `Program.cs` before `app.Run()`).
- **Environment guard:** Refuses to run when `app.Environment.IsProduction()`. Seeding never runs automatically on normal API startup.
- **Transaction & ordering:** Executes inside a single database transaction, inserting entities in dependency order (`Zones` → `Users` → `Zones.AdminUserId` → `Meters` → `Bills` → `BillDays` → `MeterReadings` & `Alerts` & `Notifications` & `AuditLogs` & `ZoneSettings` & `EnterpriseSettings`).
- **Coverage:** 4 zones, 1 enterprise admin, 4 zone admins, 49 consumers (including presentation consumer `mananarora1350@gmail.com`), 61 meters, 588 bills, approximately 17,885 bill days, approximately 25,929+ meter readings (393-day coverage across 61 meters plus 7-day hourly telemetry on 12 demo meters), 24 alerts, 20–24 notifications, 40 audit logs, 4 zone settings, 1 enterprise setting, 54 user notification preferences, and 62 user status history intervals.
- **Repeat-execution & validation:** `--seed` is idempotent (backfills missing datasets without overwriting existing rows, and inserts 0 rows when already complete). Use `--verify-seed` (`MdmsSeedValidator.ValidateAsync`) to verify counts, relationships, and bill-day reconciliation. See [backend/README.md](../backend/README.md) for the safe local reset procedure.

## 8. Historical database reference materials

- `backend/MDMS.Infrastructure/Database/` preserves the original SQL Server schema (`MDMS_DB.sql`), seed script (`seed_data.sql`), and setup note (`README.md`) strictly for historical reference.
- Do not modify these files directly or execute them against PostgreSQL as an active initialization mechanism. EF Core migrations and `MdmsDbSeeder` are the sole active mechanisms.

## 9. Current implementation status and known limitations

- **Implemented & verified:** Layered `.NET 10` solution, PostgreSQL/Npgsql integration, `InitialCreate` and `CompletePhase1Schema` migrations (including `UserNotificationPreferences`, `UserStatusHistories`, and `MeterReadings.Source`/`Notes`), idempotent `MdmsDbSeeder`, OpenAPI endpoint, 32 baseline `GET` endpoints, and Phase 1 read APIs for core paged/detail/preference routes (`M4 Groups 1–3`), dashboards (`M4 Group 4`), and analytics/reports (`M4 Group 5`).
- **Known limitations:** Historical `MeterReadings` cover `2025-11-01`–`2026-11-28` UTC and `UserStatusHistories` cover `2024–2026`; baseline `ZoneSettingDto`/`EnterpriseSettingDto` retain `smsnotifications` for backward compatibility while new detail/preference DTOs use `smsNotifications`.
- **Future-phase work:** CRUD persistence, real authentication/authorization, and billing/live-ingestion workflows remain out of scope for Phase 1. See `docs/requirements/dotnet/MDMS_DOTNET_PHASE_1_REQUIREMENTS.md` and `docs/requirements/MDMS_Phase_2_Execution_Plan.md` for task ownership and scope.

## 10. Backend verification expectations

For backend or database changes, verify:

1. Clean build of `backend/MDMS.API/MDMS.API.csproj` (preserving inward project references).
2. Database connectivity via `ConnectionStrings:DefaultConnection`.
3. EF Core migration application (`dotnet ef database update`) and model snapshot consistency.
4. Explicit `--seed` execution and idempotency on repeat runs, plus expected row counts and constraint integrity.
5. Runtime `GET` endpoint checks against live PostgreSQL data, `404` handling, DTO contract compatibility, and `/openapi/v1.json` accessibility.

Refer to [backend/README.md](../backend/README.md) for exact CLI commands.

---

## 11. Phase 3 Shared Foundation (M02)

- **Implemented in M02 (`MDMS.Domain`, `MDMS.Application`, `MDMS.Infrastructure`):**
  - Entities & EF Core migration `20261208111346_AddPhase3FoundationSchema`: `Bills` (meter-level, `TariffMode`, charge lines, `ConcurrencyStamp`), `PaymentTransactions`, `BulkCommandRequests`, `MeterCommands`, `NotificationDeliveries`, `BusinessEvents`, `RolePermissions`, `Alerts` rule/lifecycle fields, `EnterpriseSettings` tariff/date-format/retention fields, and `decimal(16,6)` reading/consumption precision.
  - Shared DTOs & enums: `Phase3Enums.cs`, `Phase3BillingPaymentDtos.cs`, `Phase3OperationsDtos.cs`.
  - Shared service interfaces (`IPhase3Services.cs`): `IMeterReadingIngestor`, `ITariffCalculator`, `IBillingService`, `IPaymentGateway`, `IPaymentService`, `IBulkCommandPublisher`, `IAlertEvaluator`, `INotificationDispatcher`, `ISmsSender`, `INotificationEmailSender`, `IBusinessEventPublisher`, `IBusinessEventProcessor`, `IRetentionService`, `IRealtimeNotifier`.
  - Shared event & configuration contracts: `Phase3Events.cs` (`MeterCommandMessage`, `BusinessEventEnvelope<T>`, `ReadingEvaluationBatch`, `RealtimeInvalidationEvent`, `SignalRInvalidationMessage`) and `Phase3Options.cs` (`RabbitMq`, `Worker`, `Simulator`, `BillingScheduler`, `BusinessEvents`, `Payments`, `Razorpay`, `Sms`, `NotificationDelivery`, `InternalRealtime`, `SignalR`, `RetentionScheduler`).
- **System-Level Boundaries:** Future `MDMS.Worker` (`M03`) and scheduled jobs must resolve scoped services via `IServiceScopeFactory` and pass `ActorUserId = null` to `IAuditWriter`, never calling HTTP-scoped `ICurrentUserService.GetRequiredUser()`.
- **Planned / Partial Infrastructure:** `IAlertEvaluator` (`A01`), `IRetentionService` (`A02`), `INotificationDispatcher` (`S01`), payment history/receipt PDFs (`S02`), `M08.2` real SMS gateway, and `M09.2`/`M09.3` SignalR Worker bridge & frontend clients. (`IMeterReadingIngestor` & `ReadingSimulatorHostedService` are implemented in `M05`; `IBillingService` in `M06`; `IPaymentService`/`IPaymentReconciliationService` in `M07`; `ISmsSender` foundation in `M08.1`; `MdmsHub` & `SignalRRealtimeNotifier` in `M09.1`.)

---

## 12. RabbitMQ & `.NET` Worker Foundation (`M03`)

- **Worker Project:** `backend/MDMS.Worker/MDMS.Worker.csproj` (`net10.0`, `Microsoft.NET.Sdk.Worker`). References `MDMS.Application` and `MDMS.Infrastructure` (no reference to `MDMS.API`).
- **Startup Safety:** `MDMS.Worker` calls `AddInfrastructure` and `AddMdmsWorkerServices`, binds and validates `RabbitMqOptions` and `WorkerOptions` on startup, and **never** executes EF Core migrations or `MdmsDbSeeder` on startup.
- **Extension Pattern for Future Jobs:** Register new `BackgroundService` jobs in `MDMS.Worker/Extensions/WorkerServiceCollectionExtensions.cs` using `IServiceScopeFactory` (`CreateAsyncScope()`) per unit of work and `ActorUserId = null` for system-initiated `IAuditWriter` entries.
- **RabbitMQ Client & Lifecycle (`MDMS.Infrastructure/Messaging/`):**
  - Uses `RabbitMQ.Client` `7.3.0` asynchronous APIs (`CreateConnectionAsync`, `CreateChannelAsync`, `BasicPublishAsync`, `AsyncEventingBasicConsumer`).
  - `RabbitMqConnectionManager` (Singleton) maintains a single lazy shared `IConnection` with bounded exponential backoff retries (`ConnectRetryAttempts`, `ConnectRetryBaseDelayMs`) and automatic connection/topology recovery (`AutomaticRecoveryEnabled`, `NetworkRecoveryIntervalSeconds`).
  - RabbitMQ unavailability does **not** block `MDMS.API` startup or unrelated HTTP endpoints.
- **Messaging Topology (`RabbitMqTopologyManager`):**
  - Programmatically and idempotently declares durable direct exchange `mdms.commands`, durable queue `mdms.meter-commands`, and routing key `meter.command`.
  - Detects incompatible pre-existing topology (`OperationInterruptedException`) and fails clearly without automatically deleting or recreating queues.
- **Command Publisher (`RabbitMqBulkCommandPublisher` : `IBulkCommandPublisher`):**
  - Owns a dedicated synchronized publisher channel with publisher confirmations (`publisherConfirmationsEnabled: true`, `publisherConfirmationTrackingEnabled: true`) and `BasicReturnAsync` unroutable detection (`mandatory: true`).
  - Publishes persistent JSON messages (`MeterCommandMessage`, `SchemaVersion = 1`) with `MessageId`, `CorrelationId`, `CommandId`, `BatchRequestId`, `MeterId`, `CommandType`, and `OccurredAtUtc`.
  - Returns `false` if broker confirmation fails, times out, or message is unroutable; never reports success before broker confirmation.
- **Consumer Infrastructure (`RabbitMqCommandConsumer` & `MeterCommandConsumerHostedService`):**
  - Manual acknowledgment mode (`autoAck: false`), configurable prefetch (`PrefetchCount`), `AsyncServiceScope` resolution of `IMeterCommandMessageHandler` per message, and graceful shutdown draining in-flight deliveries.
  - Validates JSON, required fields, and `SchemaVersion == 1`; malformed or unsupported messages are rejected (`requeue: false`).
  - Processes `CommandProcessingOutcome`: `Succeeded` -> `BasicAckAsync`; `TerminalFailure` -> `BasicNackAsync(requeue: false)`; `RetryableFailure` -> bounded delay + single `BasicNackAsync(requeue: true)` on first delivery, dropping on redelivery (`requeue: false`) to prevent infinite requeue loops.
  - **Production Safety:** `Worker:EnableCommandConsumer` defaults to `false` until `M04` provides the real `IMeterCommandMessageHandler`.
- **M04 Implemented (`MeterCommandService`, `MeterCommandMessageHandler`, `CommandRecoveryService`, `CommandRecoveryHostedService`, `MeterCommandsController`):**
  - **Submission & Idempotency:** `MeterCommandService.SubmitBulkAsync` validates `CommandType` (`PingMeter` or `RequestLatestReading`), non-empty distinct active `MeterIds`, batch size (`BulkCommands:MaxBatchSize = 200`), role/zone scope, and per-user `IdempotencyKey` (`UQ_BulkCommandRequests_User_IdempotencyKey`), persists `BulkCommandRequest` + `MeterCommands` + `AuditEntry` atomically before RabbitMQ publication, and conditionally transitions `Pending -> Queued` without overwriting newer Worker states (`Processing`/`Succeeded`/`Failed`).
  - **Atomic Claiming & Lease Protection:** `MeterCommandMessageHandler` claims commands atomically in PostgreSQL (`UPDATE ... WHERE "Status" IN ('Pending','Queued') OR ("Status"='Processing' AND "LeaseExpiresAtUtc" <= now) ... RETURNING "AttemptCount", "ClaimedAtUtc"`), uses `(AttemptCount, ClaimedAtUtc)` guards on result persistence so expired/superseded claims cannot overwrite newer attempts, and ignores already-terminal commands idempotently.
  - **Command Execution:** `PingMeter` uses deterministic `IMeterPingSimulator` (`SimulatedMeterPingSimulator`) without mutating `Meter.Status`. `RequestLatestReading` queries the latest `MeterReading` from PostgreSQL without fabricating readings; meters with no readings fail terminally with `hasReading: false`.
  - **Acknowledgment & Durable Recovery:** RabbitMQ messages are acknowledged only after the PostgreSQL transaction (updating `MeterCommand`, recalculating `BulkCommandRequest` status under `SELECT ... FOR UPDATE`, and staging system `AuditEntry`) commits. `CommandRecoveryHostedService` periodically recovers unpublished `Pending` commands, stale `Queued` commands, and expired `Processing` leases with bounded `MaxCommandAttempts` (`3`) exhaustion.

---

## 13. Continuous Reading Simulator, Ingestion & Analytics (`M05`)

- **Reusable Ingestion Boundary (`MeterReadingIngestor` : `IMeterReadingIngestor`):**
  - Validates `MeterId > 0`, non-empty `Source` (max 50 chars), `Notes` (max 300 chars), valid UTC-normalized `ReadingTimeUtc`, and non-negative `ReadingValue` / `IntervalConsumption` with `decimal(16,6)` precision (`Math.Round(..., 6, MidpointRounding.AwayFromZero)`).
  - Acquires a per-meter PostgreSQL row lock (`SELECT * FROM "Meters" WHERE "MeterId" = @id FOR UPDATE`) inside an explicit transaction before checking `Status == "Active"`, duplicate/conflicting timestamps (`UQ_MeterReadings_Time`), chronological ordering, and monotonic cumulative deltas.
  - **First-Reading & Reset Semantics:** First readings without a prior reading or `Meter.LastReading` baseline never treat the initial cumulative register value as interval consumption (`Consumption = IntervalConsumption ?? 0m`). Cumulative register decreases are rejected unless `AllowReset = true` (recorded without negative consumption).
  - **Atomic State Update & Post-Commit Handoff:** Inserts `MeterReading` and updates `Meter.LastReading` in the same transaction. After commit, invokes optional `IAlertEvaluator.EvaluateBatchAsync(ReadingEvaluationBatch)` (`A01`) and `IRealtimeNotifier.PublishInvalidationAsync` (`M09`) best-effort. Post-commit callbacks are an optimization only: `Meters.LastAlertEvaluatedReadingId` is **only** advanced by `A01` after successful evaluation, so `A01` can always recover and discover committed-but-unevaluated readings after Worker interruption or evaluator failure by querying `MeterReadings` where `ReadingId > COALESCE(Meter.LastAlertEvaluatedReadingId, 0)`.
- **Continuous Simulator (`ReadingSimulatorHostedService` & `ReadingSimulatorService`):**
  - Runs in `MDMS.Worker` on a configurable `10–30` second `PeriodicTimer` (`Simulator:IntervalSeconds`, default `20`), guarded by `SemaphoreSlim(1, 1)` against overlapping cycles. **Single-instance recommendation:** Run only **one** `MDMS.Worker` instance with `Simulator:Enabled = true` in the current deployment architecture (any additional Worker replicas should set `Simulator:Enabled = false`).
  - Uses a fair `RoundRobin` cursor (`SimulatorRoundRobinCursor`) over `Active` meters bounded by `MaxMetersPerCycle` / `BatchSize` (default `10`), computing and persisting `Meter.ExpectedReportingIntervalSeconds = ceil(activeCount / batchLimit) * IntervalSeconds` (e.g., `60` meters / `10` per cycle × `20s` = `120s`).
  - **Expected Reading Volume (Defaults):** At `IntervalSeconds = 20` and `MaxMetersPerCycle = 10`, the simulator executes `3` cycles/min (`4,320` cycles/day), producing up to `30` readings/min (`1,800`/hour, `43,200`/day; ~`41,040`/day with 5% deliberate gaps), or ~`720` readings/day per meter across `60` active meters.
  - Generates plausible `decimal(16,6)` energy (`PowerKw × ElapsedHours`) using `Meter.TariffCategory` (`Domestic`, `Commercial`, `Industrial`), configured `EnterpriseSettings.TimeZone` hour-of-day curves (fallback `Asia/Kolkata`), `±RandomVariationPercent`, configurable spikes (`EnableSpikes`), and deliberate reporting gaps (`EnableGaps`). When a meter resumes after a deliberate skipped interval, elapsed time is measured from its last committed reading (capped at `MaxElapsedGapSeconds`, default `300s`) so cumulative consumption continuity is preserved and a reporting gap never becomes zero electricity consumption.
- **Analytics, Rollups & `LastSyncedAtUtc`:**
  - `ReportingTimeHelper.IsDailyRollup` distinguishes historical seeded daily rollups (`23:59:00.000` UTC or `"daily rollup"` notes) from live `Simulated` sub-minute readings so live readings at `23:59` UTC are never discarded.
  - `DashboardReadService` (`Enterprise`, `Zone`, `EndUser`), `AnalyticsReadService`, and `ReportReadService` all apply `DeduplicateHourlyAndDailyRollups` and derive `LastSyncedAtUtc` / `LastSyncedAt` / `LatestReadingAt` from `MAX(MeterReadings.ReadingTime)` within the caller's authorized scope (`null` when no readings exist). Analytics/reporting queries currently standardize on `Asia/Kolkata` (`ReportingTimeHelper.IstTimeZone`); generalizing analytics day boundaries to arbitrary `EnterpriseSettings.TimeZone` values is tracked under **M10**.
- **M06 Billing Handoff:** Monthly billing (`M06`) should aggregate consumption from committed `MeterReadings` using `ReportingTimeHelper.DeduplicateHourlyAndDailyRollups` (or verified opening/closing cumulative register deltas) within the configured business-timezone billing period so historical rollups and live sub-minute intervals reconcile without double-counting.

---

## 14. Shared Tariff Engine, Billing Periods & Consumption Aggregation (`M06.1` — Foundation Only)

> **Status:** `M06.1` implements the pure calculation, snapshot, period, aggregation, and daily allocation foundation. Bill persistence, billing API endpoints, and scheduled Worker jobs (`IBillingService`) remain deferred to `M06.2` and `M06.3`.

- **Shared Tariff Calculator (`MDMS.Application/Billing/TariffCalculator.cs` : `ITariffCalculator`):**
  - **Official Slab Mode (`TariffMode.Slab`, default):** Progressive monthly slabs — first `100` kWh @ INR `3.50/kWh`, next `100` kWh (`100–200`) @ INR `4.80/kWh`, above `200` kWh @ INR `6.00/kWh`; fixed charge INR `50.00/month`; electricity tax `5%` (`0.05`) of `(EnergyCharge + FixedCharge)`. Late fee is INR `25.00` applied once when overdue (excluded from initial `TotalAmount`).
  - **Official Worked Example (`256` kWh):** Slab 1 = `350.00`, Slab 2 = `480.00`, Slab 3 = `336.00`, `EnergyCharge = 1,166.00`, `FixedCharge = 50.00`, `TaxAmount = 60.80`, `InitialTotal = 1,276.80`, `TotalWithLateFee = 1,301.80`.
  - **Fixed-Rate Mode (`TariffMode.Fixed`):** `EnergyCharge = Round2(Units * FixedTariffRatePerKwh)` (default `5.00/kWh`), `FixedCharge = 0.00`, `TaxAmount = 0.00`, `TotalAmount = EnergyCharge`, retaining the common INR `25.00` overdue late-fee policy.
  - **Precision, Rounding & Validation:** Preserves `decimal(16,6)` consumption precision (`0` to `9,999,999,999.999999`), uses `decimal` arithmetic throughout, applies `MidpointRounding.AwayFromZero` to 2 decimal places (`decimal(12,2)` max `9,999,999,999.99`) on each monetary component so `EnergyCharge + FixedCharge + TaxAmount == TotalAmount` reconciles identically, and rejects negative consumption, invalid rates (`FixedTariffRatePerKwh <= 0`, negative slabs/charges/late-fee, `TaxRate` outside `[0, 1]`), and precision overflows.
- **Tariff Configuration & Snapshot Contract (`TariffSnapshotProvider` : `ITariffSnapshotProvider`, `TariffSnapshotDocument`):**
  - Reads `EnterpriseSettings` (`TariffMode`, `FixedTariffRate`, `Currency`, `TimeZone`) without automatic currency conversion (official tariff rates remain denominated in INR).
  - Serializes/deserializes `TariffSnapshotJson` (`version: 1`, `mode`, `currency`, `slab1LimitKwh`, `slab2LimitKwh`, `slab1Rate`, `slab2Rate`, `slab3Rate`, `fixedCharge`, `taxRate`, `fixedRatePerKwh`, `lateFee`) while remaining backward-compatible with legacy seeded snapshot JSON payloads.
- **Billing-Period & Due-Date Utilities (`BillingPeriodHelper`):**
  - Converts local business-timezone calendar months (default `Asia/Kolkata`, UTC+05:30) to half-open UTC intervals `[PeriodStartUtc, PeriodEndExclusiveUtc)` (`PeriodStart <= ReadingTime < PeriodEnd`), handling 28/29/30/31-day months, leap years, and December-to-January year transitions.
  - Normal scheduled generation runs on the 1st of the following month (`ScheduledGenerationDate = BillingMonth.AddMonths(1)`) with `DueDate` on the 12th of that generation month (`BillingMonth.AddMonths(1).AddDays(11)`). Historical manual generation preserves the same `DueDate` (12th of the month following the consumption billing month).
- **Consumption Aggregation (`BillingConsumptionAggregator` : `IBillingConsumptionAggregator`):**
  - Executes meter-scoped, period-scoped PostgreSQL queries over `MeterReadings` using `PeriodStartUtc <= ReadingTime < PeriodEndExclusiveUtc`, never loading the full table into memory.
  - Sums persisted `MeterReading.Consumption` (`decimal(16,6)`) after applying `ReportingTimeHelper.DeduplicateHourlyAndDailyRollups` so historical daily rollups (`23:59:00` UTC / `"daily rollup"`) are not double-counted alongside hourly/sub-minute readings, while preserving multiple live readings within the same hour and actual persisted simulator gap/spike consumption.
  - **Boundary Attribution Convention:** Readings are attributed to the business-timezone calendar day and billing month of their `ReadingTime` UTC timestamp; intervals spanning midnight or month boundaries are not prorated.
  - **Missing-Data Semantics (`ConsumptionCoverageStatus`):** Distinguishes `Complete`, `Partial` (reporting gaps / incomplete coverage), `ValidZeroConsumption` (readings exist with `0` total kWh), `NoUsableReadings` (established meter with no usable readings in period), and `NewlyCommissionedNoReadings` (newly installed or zero-history meter with no readings), while preserving `HasUsableReadings = true` for deactivated meters with historical consumption in the period so `M06.2` can make eligibility decisions.
- **Daily Cost Allocation (`DailyCostAllocator`):**
  - Computes progressive slabs over the **entire** monthly consumption (never restarting slabs per day) and allocates `EnergyCharge` and `FixedCharge + TaxAmount` across daily rows using deterministic largest-remainder (Hamilton) paise allocation with descending `ReadingDate` tie-breaking.
  - Guarantees non-negative daily costs, `0.00` cost on zero-consumption days inside active months, even distribution of `FixedCharge + TaxAmount` across zero-consumption months, exact reconciliation `SUM(Days.Cost) == PreLateTotal` (`TotalAmount` before `LateFee`), and `SUM(Days.Cost) + LateFee == TotalWithLateFee`.
- **Reusable Contracts for `M06.2`:** `ITariffCalculator`, `TariffCalculator.CalculateBreakdown`, `ITariffSnapshotProvider`, `TariffSnapshotDocument`, `BillingPeriodHelper`, `IBillingConsumptionAggregator`, and `DailyCostAllocator` (all registered in `MDMS.Infrastructure/DependencyInjection.cs` and reused by `MdmsDbSeeder`).

---

## 15. Transactional Bill Generation & Billing APIs (`M06.2` — Worker Jobs & Overdue Deferred to `M06.3`)

> **Status:** `M06.2` implements meter-level monthly bill generation, `POST /api/billing/generate`, dry-run previews, atomic `Bill` + `BillDay` + `AuditLog` + `BusinessEvent` persistence, and read/PDF compatibility. Scheduled Worker jobs (`MonthlyBillingJob`, `OverdueBillJob`) and `ProcessOverdueBillsAsync` remain deferred to `M06.3`.

- **Bill Generation Service (`MDMS.Infrastructure/Services/BillingService.cs` : `IBillingService`):**
  - **Scope & Batching:** Supports full-month runs (`MeterIds == null`) or selected-meter runs (`MeterIds` up to `500` distinct positive IDs), processing eligible meters in bounded batches of `50` via `IBillingConsumptionAggregator.AggregateMetersMonthAsync`.
  - **Eligibility & Skip Semantics:** Validates `yyyy-MM` format and completed billing period (`BillingPeriodHelper.IsPeriodCompleted` in configured business timezone). For full runs, evaluates all `Active` meters plus any deactivated/historical meters with readings in the period. Skips missing meters, existing `(MeterId, BillingMonth)` bills, and meters with `!HasUsableReadings` (`NewlyCommissionedNoReadings` / `NoUsableReadings`), while billing `ValidZeroConsumption`, `Partial`, and deactivated meters with valid historical readings.
  - **Atomic Per-Meter Transactions & Duplicate Prevention:** Each bill is persisted in its own PostgreSQL transaction (`Bill` + `BillDays` + `BusinessEvent` `BillGenerated` via `BusinessEventPublisher` + `AuditLog` `Billing.GenerateBill` via `IAuditWriter`), followed by best-effort post-commit `IRealtimeNotifier` invalidation. Unique constraint conflicts on `UQ_Bills_Meter_Month` (`23505`) roll back cleanly and return an idempotent skip without leaving orphaned events or audit logs.
  - **Dry-Run (`dryRun = true`):** Executes identical validation, eligibility, aggregation, tariff calculation, and daily allocation without persisting `Bills`, `BillDays`, `BusinessEvents`, or `AuditLogs`.
  - **Manual Endpoint (`BillingController` — `POST /api/billing/generate`):** Restricted to `EnterpriseAdminOnly`, accepts `GenerateBillsRequest` (`billingMonth`, `meterIds?`, `dryRun`), rejects invalid/incomplete months and duplicate/empty `meterIds` with `400 Bad Request` (`ValidationProblemDetails`), and returns `GenerateBillsResponse`.
  - **Read & PDF Compatibility:** `BillReadService` and `DocumentExportService.ExportBillPdfAsync` project persisted `MeterId`, `MeterNumber`, `BillingPeriodStart`/`End`, `TariffMode`, `TariffSnapshotJson`, `EnergyCharge`, `FixedCharge`, `TaxAmount`, `LateFee`, `Currency`, and `TotalConsumption` directly from `Bills` without recalculating from current `EnterpriseSettings`.
  - **Preliminary `M07` Payment Handoff:** `M07` payment services must consume persisted `Bill.TotalAmount`, `Bill.Currency`, `Bill.Status`, `Bill.TariffSnapshotJson`, `Bill.ConcurrencyStamp`, `Bill.MeterId`, and `Bill.UserId` directly rather than recalculating tariff charges. `M06.3` adds `ProcessOverdueBillsAsync` to transition unpaid `Pending` bills past `DueDate` to `Overdue` with `LateFee`.

---

## 16. Scheduled Billing, Overdue Processing & Team Handoffs (`M06.3` — M06 Complete)

> **Status:** `M06` is complete across `M06.1`, `M06.2`, and `M06.3`.

- **Scheduled Monthly Billing (`MonthlyBillingHostedService` in `MDMS.Worker`):**
  - Controlled by `BillingScheduler:Enabled && BillingScheduler:EnableMonthlyGeneration`, guarded by `SemaphoreSlim(1, 1)` and `OperationTimeoutSeconds`, ticking on `CheckIntervalMinutes`.
  - Resolves `BillingPeriodHelper.GetDefaultPrecedingBillingMonth(utcNow, businessTimeZone)` and invokes `IBillingService.GenerateMonthlyBillsAsync(..., actorUserId: null)`.
  - **Bounded Missed-Schedule Recovery (`EnableMissedScheduleCatchUp = true`):** If the Worker was offline on the 1st of the month, startup/ticks generate **only the latest eligible completed month** (never years of historical months). Database `UQ_Bills_Meter_Month` and `BillingService` pre-checks ensure partial runs resume safely without duplicate bills or `BillGenerated` events.
- **Overdue Processing (`BillingService.ProcessOverdueBillsAsync` & `OverdueBillHostedService`):**
  - Controlled by `BillingScheduler:Enabled && BillingScheduler:EnableOverdueProcessing`, ticking on `OverdueCheckIntervalMinutes`, bounded by `OverdueBatchSize` (`100` default).
  - Selects `Pending` bills with `DueDate < currentBusinessDate` (in `EnterpriseSettings.TimeZone`; a bill due Dec 12 never becomes overdue during Dec 12) and `LateFeeAppliedAtUtc == null`.
  - Acquires `SELECT * FROM "Bills" WHERE "BillId" = @id FOR UPDATE` per bill, protects bills with `Succeeded` or `CapturedUnapplied` payments, reads `LateFee` from persisted `TariffSnapshotJson` (INR `25.00` default), updates `Status = "Overdue"`, `LateFee`, `TotalAmount`, `LateFeeAppliedAtUtc`, and rotates `ConcurrencyStamp`, while staging `BillOverdue` (`EventId = "bill-overdue:{billId}"`) and `AuditLog` (`Billing.ProcessOverdue`, `ActorUserId = null`) atomically.
- **`M07` Payment Coordination & Handoff:**
  - `M07` must read persisted `Bill.TotalAmount`, `Bill.Currency`, `Bill.Status` (`Pending` or `Overdue` eligible; `Paid` rejected), `Bill.TariffSnapshotJson`, `Bill.ConcurrencyStamp`, `Bill.MeterId`, and `Bill.UserId` without recalculating tariffs.
  - When `ProcessOverdueBillsAsync` transitions a `Pending` bill to `Overdue` and increases `TotalAmount`, any active `Created` or `PendingVerification` `PaymentTransaction` with `ReservedAmount != newTotalAmount` is atomically marked `Expired` (`FailureCode = "bill_amount_updated"`) with rotated `ConcurrencyStamp` inside the same `FOR UPDATE` transaction. This frees `UQ_PaymentTransactions_ActiveOrder` for a fresh checkout at the updated amount and prevents `M07` from verifying an underfunded order. `M07` must check `ConcurrencyStamp` / `ReservedAmount == Bill.TotalAmount` and `Bill.Status != "Paid"` before applying payment.
- **Downstream Handoffs (`S01`, `S02`, `A02`, `A03`, Frontends):**
  - **`S01`:** Consumes `BillGenerated` (`EventId = "bill-generated:{billId}"`, `BillGeneratedPayload`) and `BillOverdue` (`EventId = "bill-overdue:{billId}"`, `BillOverduePayload`) from `BusinessEvents`.
  - **`S02` & Frontends:** Consume `BillDto`, `BillListItemDto`, `BillDetailDto` (including `MeterId`, `MeterNumber`, `BillingPeriodStart`/`End`, `TariffMode`, `TariffSnapshotJson`, `EnergyCharge`, `FixedCharge`, `TaxAmount`, `LateFee`, `Currency`), `POST /api/billing/generate`, and `GET /api/bills/{id}/pdf` (polling until `M09` SignalR).
  - **`A02`:** Retention must preserve `Bills`, `BillDays`, `PaymentTransactions`, unbilled readings, and the latest boundary reading per meter prior to unbilled periods.
  - **`A03`:** Configure `BillingScheduler__*` environment variables (`Enabled`, `CheckIntervalMinutes`, `EnableMonthlyGeneration`, `EnableMissedScheduleCatchUp`, `EnableOverdueProcessing`, `OverdueCheckIntervalMinutes`, `GenerationBatchSize`, `OverdueBatchSize`, `OperationTimeoutSeconds`).

---

## 17. Payment Orders, Reservations & Mock Gateway (`M07.1` — Razorpay `M07.2` Pending)

> **Status:** `M07.1` implements the shared payment service (`PaymentService` : `IPaymentService`), `MockPaymentGateway` (`IPaymentGateway`), `CurrencyMinorUnitHelper`, `PaymentOptions` validation, `PaymentsController` (`POST /api/bills/{id}/payments/order`, `POST /api/bills/{id}/payments/mock`), and `PaymentOperationException` middleware mapping. Actual Razorpay integration (`M07.2`) and payment history/receipts (`S02`) remain pending.

- **Shared Payment Architecture:**
  - `PaymentService` (`MDMS.Infrastructure/Services/PaymentService.cs`) orchestrates eligibility, ownership, M06 overdue coordination, checkout reservation, idempotency, gateway invocation, atomic settlement, audit logging, and durable `BusinessEvents`.
  - `IPaymentGateway` (`MockPaymentGateway` for `"Mock"`) only creates gateway orders (`MOCK-ORD-{billId}-...`) and verifies gateway evidence; providers never mutate `Bills` or `PaymentTransactions` directly.
- **Eligibility, Authoritative Amount & M06 Coordination:**
  - Enforces `ConsumerOnly` and `Bill.UserId == actorUserId`. Rejects `Paid` bills (`409 bill_already_paid`) and invalid/unsupported currencies or non-positive amounts.
  - Before locking for order creation, if a `Pending` bill is past `DueDate` in `EnterpriseSettings.TimeZone` without `LateFeeAppliedAtUtc`, invokes `IBillingService.ProcessOverdueBillsAsync` so the late fee is applied before reservation.
  - Converts persisted `Bill.TotalAmount` to integer minor units via `CurrencyMinorUnitHelper.ToMinorUnits` (`INR`: `amount * 100`).
- **Two-Phase Reservation & Idempotency Boundaries:**
  - Phase 1 acquires `FOR UPDATE` on `Bills` and `PaymentTransactions`, expires stale/amount-changed reservations, enforces `UQ_PaymentTransactions_ActiveOrder`, `UQ_PaymentTransactions_IdempotencyKey`, and `UQ_PaymentTransactions_SucceededBill`, inserts/replays the `Created` reservation (`ExpiresAtUtc = utcNow + OrderExpiryMinutes`), and commits **before** calling `IPaymentGateway.CreateOrderAsync`. No DB transaction is held open across external gateway calls.
  - Phase 2 updates `GatewayOrderId` and records `Payment.CreateOrder` (`IAuditWriter`), or transitions the reservation to `Failed` + `PaymentFailed` event on gateway failure.
- **Atomic Settlement & Failure/Retry Semantics:**
  - `SettleSuccessfulPaymentInActiveTransactionAsync` locks `PaymentTransaction` and `Bill` (`FOR UPDATE`), revalidates ownership, `ReservedAmount == Bill.TotalAmount`, and `Bill.Status != "Paid"`, sets `Status = "Succeeded"`, `GatewayPaymentId = "MOCK-PAY-..."`, `ReceiptNumber = "RCP-{yyyy}-{txId:D6}"`, `VerifiedAtUtc`, `CompletedAtUtc`, transitions `Bill.Status = "Paid"` + `PaidOn` (business timezone) + rotates `ConcurrencyStamp`, writes `AuditLog` (`Payment.Settled`), and stages `PaymentCompleted` (`EventId = "payment-completed:{billId}"`) atomically.
  - Repeated `ExecuteMockAsync` on an already-`Succeeded` transaction returns the existing `PaymentResultDto` idempotently without duplicate events or audit entries.
  - `Failure` and `Cancelled` outcomes transition the transaction to `Failed`/`Cancelled` (preserving history, leaving `Bill` unpaid, staging `PaymentFailed` event and audit log) and free `UQ_PaymentTransactions_ActiveOrder` for retries with a new `IdempotencyKey`.
- **Configuration (`Payments` section in `Phase3Options.cs`):**
  - `EnableMockProvider` (default `true`), `AllowMockInProduction` (default `false`; blocks Mock in `Production` unless explicitly enabled), `EnableRazorpay` (default `false`), `OrderExpiryMinutes` (1–1440, default `30`). Validated on startup via `PaymentOptions.TryValidate`.
- **Contracts for `M07.2` & `S02`:**
  - `M07.2` will register `RazorpayPaymentGateway : IPaymentGateway` and implement `VerifyRazorpayAsync` / `HandleRazorpayWebhookAsync` reusing `SettleSuccessfulPaymentInActiveTransactionAsync`.
  - `S02` will query `PaymentTransactions` (`ReceiptNumber`, `GatewayOrderId`, `GatewayPaymentId`, `CompletedAtUtc`, `Status == "Succeeded"`) for scoped history and QuestPDF receipts.

---

## 18. Razorpay Test Mode Integration & Payment Verification (`M07.2` — Webhooks `M14`–`M15`, Reconciliation `M07.3`)

> **Status:** `M07.2` implements `RazorpayPaymentGateway` (`IPaymentGateway`), `RazorpayOptions` Test Mode startup validation, `PaymentService.VerifyRazorpayAsync`, and `POST /api/payments/razorpay/verify`. Scheduled reconciliation (`M07.3`) and webhooks (`M14`–`M15`) remain deferred.

- **Configuration & Test Mode Enforcement (`Razorpay` + `Payments` sections):**
  - `Razorpay:KeyId` (must start with `rzp_test_` when `Payments:EnableRazorpay=true`; live `rzp_live_*` keys are rejected), `Razorpay:KeySecret`, `Razorpay:BaseUrl` (default `https://api.razorpay.com/v1/`), `Razorpay:RequestTimeoutSeconds` (5–60, default `15`), `Razorpay:WebhookSecret` (optional, not required until `M14`–`M15`).
  - Credentials are validated on startup only when `Payments:EnableRazorpay == true`.
- **Typed HttpClient & Order Creation (`RazorpayPaymentGateway`):**
  - Uses `AddHttpClient<RazorpayPaymentGateway>` with HTTP Basic Auth (`KeyId:KeySecret`), `payment_capture = 1`, `<= 40`-char receipt reference, and cancellation-aware timeout handling.
  - Ambiguous provider timeouts / 5xx during `CreateOrderAsync` (`IsAmbiguous = true`) transition the reservation to `PendingVerification` (not `Failed`) with `ReconciliationNote` rather than freeing `UQ_PaymentTransactions_ActiveOrder` prematurely; local expiry preserves `GatewayOrderId`.
- **Server-Side Verification (`POST /api/payments/razorpay/verify`):**
  - Enforces `ConsumerOnly` and `Bill.UserId == actorUserId`, validates `RazorpayOrderId == tx.GatewayOrderId`, verifies HMAC-SHA256 (`"{orderId}|{paymentId}"`) in constant time, and retrieves `GET /v1/payments/{paymentId}` outside any DB transaction.
  - Only `status == "captured" && captured == true` with matching `id`, `order_id`, `amount`, and `currency` settles the bill via `SettleSuccessfulPaymentInActiveTransactionAsync` (`Succeeded`).
  - Authorized-but-uncaptured payments and transient lookup errors transition to `PendingVerification`; verified external captures that conflict with a `Paid` bill or changed `TotalAmount` are preserved as `CapturedUnapplied` (never marked `Failed`).
- **Handoffs:**
  - **`S03`/`S04` (Frontends):** `POST /api/bills/{id}/payments/order` (`provider: "Razorpay"`) returns `razorpayKeyId` + `gatewayOrderId` + `amountMinorUnits` + `currency` for Razorpay Standard Checkout; on checkout callback, call `POST /api/payments/razorpay/verify` and navigate to the MDMS success page when `status == "Succeeded"`.
  - **`S01`/`S02`:** `PaymentCompleted` / `PaymentFailed` `BusinessEvents` and `Succeeded` `PaymentTransactions` work identically across Mock and Razorpay.
  - **`M07.3` (Reconciliation):** Query `PendingVerification`, `CapturedUnapplied`, and stale `Expired` transactions with non-null `GatewayOrderId`; reuse `RazorpayPaymentGateway.FetchOrderPaymentsAsync` (`GET /v1/orders/{id}/payments`) independently of webhooks.
  - **`M14`–`M15` (Deployment Webhooks):** Implement `POST /api/payments/razorpay/webhook` (`HandleRazorpayWebhookAsync`) with raw-body `X-Razorpay-Signature` HMAC-SHA256 verification, handle `payment.captured` / `payment.failed`, register the public HTTPS webhook URL, and require `Razorpay:WebhookSecret` in deployed configuration.

---

## 19. Payment Reconciliation, Lock Ordering & Worker Integration (`M07.3` — M07 Complete)

> **Status:** `M07` is complete across `M07.1`, `M07.2`, and `M07.3` (webhooks remain deferred to `M14`–`M15`).

- **Reconciliation Service (`PaymentReconciliationService` : `IPaymentReconciliationService`):**
  - Webhook-independent bounded recovery (`PaymentReconciliation:BatchSize`, default `50`) scanning `PendingVerification`, `Created` (past expiry or past 2-minute Razorpay checkout grace window), and `Expired` Razorpay orders within `ExpiredOrderLookbackHours` (default `48`h) not yet marked `[Reconciled:*]`.
  - Queries `RazorpayPaymentGateway.FetchOrderPaymentsWithStatusAsync` (`GET /v1/orders/{id}/payments`) outside any database transaction with bounded retries (`ProviderRetryCount`, `ProviderRetryDelayMs`).
  - Recovers missed callbacks and post-expiry captures via shared `PaymentSettlementCore.SettleSuccessfulPaymentInActiveTransactionAsync`. Preserves `CapturedUnapplied` when a bill is already `Paid` or its `TotalAmount` changed; logs `Payment.DuplicateExternalCapture` if multiple external captures occur on one order.
  - Known limitation: Razorpay does not expose an atomic external order cancellation API in this workflow; if a user abandons checkout, an external payment could still complete before order expiry, which is preserved as `CapturedUnapplied` (never double-applied).
- **Consistent Lock Ordering (`M06` & `M07`):**
  - All financial transactions across `BillingService`, `PaymentService`, and `PaymentReconciliationService` acquire `FOR UPDATE` locks in strict order: **`Bills` first, then `PaymentTransactions`**.
- **Reconciliation Worker (`PaymentReconciliationHostedService` in `MDMS.Worker`):**
  - Controlled by `PaymentReconciliation` options (`Enabled`, `IntervalSeconds`, `BatchSize`, `OperationTimeoutSeconds`, `ProviderRetryCount`, `ProviderRetryDelayMs`, `ExpiredOrderLookbackHours`), guarded by `SemaphoreSlim(1, 1)` and `PeriodicTimer` (no RabbitMQ).
  - **Worker User Secrets:** `MDMS.Worker` has its own `UserSecretsId` (`e8c4f1d2-9b3a-4f10-8e2c-7d5a1b6c9e03`). Configure `Razorpay:KeyId` (`rzp_test_*`) and `Razorpay:KeySecret` for `MDMS.Worker` (via `dotnet user-secrets set --project backend/MDMS.Worker/MDMS.Worker.csproj` or `Razorpay__*` env vars) when `Payments:EnableRazorpay=true` and `PaymentReconciliation:Enabled=true`.

---

## 20. SMS Transport Foundation & Simulated Adapter (`M08.1` — Real Gateway `M08.2` Pending)

> **Status:** `M08.1` implements the provider-independent `ISmsSender` transport foundation, `SmsOptions` validation, Indian mobile phone normalization, and `SimulatedSmsSender`. Actual external SMS gateway integration and India DLT onboarding remain deferred to `M08.2` (`docs/requirements/PHASE_3_DECISIONS.md` §4).

- **Contracts (`MDMS.Application/Interfaces/IPhase3Services.cs`):**
  - `ISmsSender.SendAsync(string phoneNumber, string message, string? templateId = null, CancellationToken cancellationToken = default)` returns `Task<SmsSendResult>`.
  - `SmsSendResult(bool Accepted, bool IsSimulated, string? ProviderMessageId = null, string? ErrorCode = null, string? ErrorMessage = null, bool IsRetryable = false)` with factory helpers `ProviderAccepted(...)`, `Simulated(...)`, and `Failed(...)`, plus `SmsErrorCodes`.
  - **Result semantics for callers (`S01`):**
    - `Accepted == true && IsSimulated == false`: provider accepted the request (map to `NotificationDeliveryStatus.ProviderAccepted`, record `ProviderMessageId` and `ProviderAcceptedAtUtc`).
    - `Accepted == true && IsSimulated == true`: local/test simulation only (map to `NotificationDeliveryStatus.Simulated`, record `ProviderMessageId`; never represent as real delivery).
    - `Accepted == false`: send failed (inspect `IsRetryable` to map to `NotificationDeliveryStatus.RetryableFailed` vs `NotificationDeliveryStatus.TerminalFailed`, and persist `ErrorMessage`).
- **Phone Normalization (`MDMS.Application/Notifications/IndianPhoneNumberNormalizer.cs`):**
  - `TryNormalize` normalizes `+91XXXXXXXXXX`, spaced/hyphenated `+91`, `91XXXXXXXXXX`, `0XXXXXXXXXX`, and 10-digit `[6-9]\d{9}` Indian mobile numbers into `+91XXXXXXXXXX` E.164 format without constraining the `ISmsSender` interface signature. `MaskForLog` masks sensitive digits in logs.
- **Configuration & DI (`MDMS.Application/Configuration/Phase3Options.cs`, `MDMS.Infrastructure/DependencyInjection.cs`):**
  - `SmsOptions` (`Sms` section / `Sms__*` env vars): `Provider` (default `"Simulated"`), `ApiKey`, `SenderId`, `DefaultCountryCode` (default `"+91"`), `RequestTimeoutSeconds` (`5`–`60`, default `15`), `MaxMessageLength` (`1000`).
  - Registered via `AddInfrastructure` with `ValidateOnStart()` (`SmsOptions.TryValidate`) so unsupported `Sms:Provider` values fail startup validation rather than silently falling back to `SimulatedSmsSender`.
  - `ISmsSender` is registered as scoped (`SimulatedSmsSender`) with no dependency on `HttpContext` or `ICurrentUserService`, making it usable in both `MDMS.API` and `MDMS.Worker` (`IServiceScopeFactory`).
- **S01 Integration Boundary:** `ISmsSender` is strictly a single-send transport abstraction. Notification preference precedence (`EnterpriseSetting` > `ZoneSetting` > `UserNotificationPreference`), `NotificationDeliveries` persistence, `(EventId, RecipientUserId, Channel)` deduplication, and bounded retry scheduling belong in `S01` (`INotificationDispatcher`).

---

## 21. SignalR Backend Foundation (`M09.1` — Worker Bridge `M09.2` & Clients `M09.3` Pending)

> **Status:** `M09.1` implements `MdmsHub`, JWT query-string authentication for browser transports, server-assigned scoped groups, `SignalRRealtimeNotifier`, and CORS support on `MDMS.API`. The Worker-to-API HTTP bridge (`POST /internal/realtime/invalidate`, `M09.2`) and React/Razor SignalR clients (`M09.3`) remain pending.

- **Hub & Route (`MDMS.API/Realtime/MdmsHub.cs`):**
  - Mapped at `SignalROptions.HubPath` (default `/hubs/mdms`) with `CloseOnAuthenticationExpiration = true`.
  - Protected by `[Authorize(Policy = MdmsPolicies.AuthenticatedUser)]`; exposes no client-callable group-joining or data-fetching methods.
- **Authentication & Security (`MDMS.API/Program.cs`):**
  - Reuses `JwtBearer` + `CurrentUserService.ResolveAndCacheAsync` (verifying `Active` status, single Identity role, zone assignment for `ZoneAdmin`, `SecurityStamp` fingerprint, and `AutoLogoutTimer` idle expiry against PostgreSQL on connect/reconnect).
  - `JwtBearerEvents.OnMessageReceived` extracts `?access_token=` **only** when `Request.Path.StartsWithSegments(SignalROptions.HubPath)` and never logs query strings or tokens.
  - `CorsOptions` (`MdmsFrontendCors`) permits configured non-wildcard frontend origins with `AllowCredentials()` and `X-SignalR-User-Agent`.
- **Server-Assigned Scoped Groups (`MdmsHubGroups`):**
  - `EnterpriseAdmin` -> `role:EnterpriseAdmin`
  - `ZoneAdmin` (with valid `ZoneId`) -> `zone:{zoneId}`
  - `Consumer` -> `user:{userId}`
- **Notifier & Clean Architecture (`MDMS.API/Realtime/SignalRRealtimeNotifier.cs`):**
  - `MDMS.Application` defines `IRealtimeNotifier`, `RealtimeInvalidationEvent`, `SignalRInvalidationMessage`, `RealtimeConstants`, and `SignalROptions` without any SignalR package dependency.
  - `MDMS.API` registers `SignalRRealtimeNotifier` as singleton `IRealtimeNotifier` backed by `IHubContext<MdmsHub, IMdmsHubClient>`.
  - Routing rules (never uses `Clients.All`; skips invalid/missing `ScopeId`):
    - `Enterprise` -> `["role:EnterpriseAdmin"]`
    - `Zone` or `Meter` (`ScopeId = zoneId`) -> `["role:EnterpriseAdmin", "zone:{zoneId}"]`
    - `User` (`ScopeId = userId`) -> `["user:{userId}"]` for `Notification*` and `ReadingIngested` events, or `["role:EnterpriseAdmin", "user:{userId}"]` for `Bill*`/`Payment*` events.
  - **Consumer-specific reading invalidations (`M09.2`):** `MeterReadingIngestor` currently emits `ReadingIngested` with `ScopeType = "Meter"` and `ScopeId = meter.ZoneId` (reaching `role:EnterpriseAdmin` and `zone:{zoneId}`). To notify owning consumers of their own readings without leaking other consumers' events, `M09.2` should also emit a paired `ReadingIngested` event with `ScopeType = "User"` and `ScopeId = meter.OwnerUserId`, which routes exclusively to `user:{userId}` without duplicating to `role:EnterpriseAdmin`.
  - Client method `"Invalidate"` delivers `SignalRInvalidationMessage` (`{ eventType, scopeType, scopeId, entityId, occurredAtUtc }`).
- **Next Steps (`M09.2` & `M09.3`):**
  - `M09.2`: Implement `POST /internal/realtime/invalidate` (`X-MDMS-Internal-Key`) in `MDMS.API` delegating to `IRealtimeNotifier.PublishInvalidationAsync`, and register an HTTP `IRealtimeNotifier` in `MDMS.Worker`.
  - `M09.3`: Connect React and Razor clients to `/hubs/mdms`, listen for `"Invalidate"`, coalesce/refetch authoritative REST endpoints, and retain bounded polling fallback while disconnected.

---

## 22. Worker-to-API Real-Time Bridge (`M09.2` — Implemented; Clients `M09.3` Pending)

> **Status:** `M09.2` implements the authenticated `POST /internal/realtime/invalidate` endpoint on `MDMS.API`, the typed `HttpRealtimeNotifier` in `MDMS.Worker`, and post-commit invalidation wiring for `M04` bulk meter commands and `M05` committed readings. React and Razor SignalR clients (`M09.3`) remain pending.

- **Architecture:**
  - `MDMS.API` exposes `InternalRealtimeController` (`POST /internal/realtime/invalidate`) delegating validated `RealtimeInvalidationEvent` payloads to `SignalRRealtimeNotifier` (`IRealtimeNotifier`).
  - `MDMS.Worker` registers `HttpRealtimeNotifier` as `IRealtimeNotifier` via `AddHttpClient<IRealtimeNotifier, HttpRealtimeNotifier>` in `WorkerServiceCollectionExtensions.AddMdmsWorkerServices`—preserving zero dependency from `MDMS.Worker` to `MDMS.API` and zero `ICurrentUserService`/`HttpContext` usage.
- **Configuration & Environment Variables (`InternalRealtimeOptions`):**
  - `InternalRealtime:Enabled` (`InternalRealtime__Enabled`, default `true`)
  - `InternalRealtime:ApiBaseUrl` (`InternalRealtime__ApiBaseUrl`, default `http://localhost:5175`, validated HTTP/HTTPS URI)
  - `InternalRealtime:InternalApiKey` (`InternalRealtime__InternalApiKey`, secret—configure via User Secrets or environment variables, never commit)
  - `InternalRealtime:RequestTimeoutSeconds` (`InternalRealtime__RequestTimeoutSeconds`, default `5`, range `1`–`60`)
- **Internal Authentication & Validation (`InternalRealtimeController`):**
  - `[AllowAnonymous]` bypasses JWT `FallbackPolicy` while enforcing `X-MDMS-Internal-Key` via SHA-256 + `CryptographicOperations.FixedTimeEquals`. Ordinary JWT Bearer tokens are **not** accepted as a substitute. Missing, empty, mismatched, or unconfigured keys return `401 Unauthorized` (`internal_unauthorized`) without logging secret values.
  - Validates `EventType` (`RealtimeConstants.EventTypes.All`), `ScopeType` (`RealtimeConstants.Scopes.All`), `ScopeId` (`null` for `Enterprise`; `> 0` for `Zone`/`Meter`/`User`), `EntityId` (`> 0` when present), `OccurredAtUtc`, and `CorrelationId`, returning `400 ValidationProblemDetails` on malformed payloads.
- **Integrated Producers & Failure Isolation:**
  - `M04`: `MeterCommandService.SubmitBulkAsync`, `MeterCommandMessageHandler` (`PersistTerminalResultAsync`, `MarkRetryExhaustedAsync`), and `CommandRecoveryService.FailExhaustedCommandsAsync` emit `CommandStatusChanged` post-commit (`Zone` or `Enterprise`). RabbitMQ ack/nack and retry semantics are unchanged.
  - `M05`: `MeterReadingIngestor.IngestAsync` emits `ReadingIngested` post-commit for both `Meter` (`ScopeId = meter.ZoneId`) and `User` (`ScopeId = meter.OwnerUserId`) when `OwnerUserId > 0`.
  - `M06`/`M07`: `BillingService` and `PaymentSettlementCore` already call `IRealtimeNotifier.PublishInvalidationAsync` post-commit; Worker-hosted billing/reconciliation jobs now automatically forward via `HttpRealtimeNotifier`.
  - **Failure Behavior:** All producer call sites and `HttpRealtimeNotifier` catch `HttpRequestException`, timeout `OperationCanceledException`, and non-2xx HTTP responses as warnings without rolling back committed PostgreSQL transactions (caller-initiated `CancellationToken` cancellation is still propagated).
- **Handoff Guidance for Teammates (`A01` — Aroma & `S01` — Sai Varsha):**
  - Inject optional `IRealtimeNotifier? realtimeNotifier = null` into `AlertEvaluator`/`AlertWriteService` (`A01`) and `INotificationDispatcher` (`S01`).
  - Always publish **only after** `transaction.CommitAsync(...)` succeeds, wrapped in a `try/catch` that logs warnings without failing business operations.
  - Use `RealtimeConstants.EventTypes` (`AlertCreated`, `AlertLifecycleChanged`, `NotificationCreated`, `NotificationUpdated`) and `RealtimeConstants.Scopes` (`Zone` for zone alerts; `User` for consumer notifications).

---

## 23. Shared React and Razor SignalR Clients (`M09.3` — M09 Complete)

> **Status:** `M09` is complete across `M09.1` (hub & routing), `M09.2` (Worker-to-API bridge & M04/M05 producers), and `M09.3` (React & Razor SignalR clients with polling fallback).

- **React (`frontend-react/src/shared/realtime/`):** `RealtimeProvider` + `useRealtimeInvalidation` manage one `@microsoft/signalr` connection per authenticated session, coalesce rapid bursts, prevent overlapping refreshes, and fall back to bounded polling when disconnected. Integrated with `RoleLayout` (header notifications) and `EndUser/MeterDataPage`.
- **Razor (`frontend-razor/MDMS.Web/`):** `RealtimeController` (`GET /realtime/access-token`, `[Authorize]`, `no-store`) + `wwwroot/js/mdms-signalr.js` + `window.mdmsRefreshAsyncTables` maintain one SignalR connection per authenticated page while keeping `MDMS.Auth` `HttpOnly` and JWTs out of HTML markup. Integrated with `EndUser/MeterData` (`end-user-meter-data.js`).
- **API CORS (`appsettings.Development.json`):** `Cors:AllowedOrigins` includes both React (`5173`) and Razor (`5180`/`7180`) origins for browser SignalR negotiate/transport requests.
- **Local Verification:** Run `MDMS.API` (`5175`), `MDMS.Worker` (with `InternalRealtime:InternalApiKey` matching `MDMS.API`), `MDMS.Web` (`5180`), and `frontend-react` (`5173`); sign in as Consumer/ZoneAdmin/EnterpriseAdmin and verify live updates on `MeterData` and notification headers without reload.
