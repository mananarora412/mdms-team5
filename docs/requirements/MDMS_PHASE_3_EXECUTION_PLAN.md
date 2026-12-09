# MDMS | Unified execution plan
Shared backend Phase 3 + React Phase 3 + Razor Phase 3

Team working document | Role-based ownership | Dependency-driven delivery

## 1. Scope, baseline and ownership
- **Manan:** architecture, migrations, contracts, simulator/ingestion, RabbitMQ, Worker and meter commands, SignalR, billing, payment integrity, Razorpay Test Mode, actual SMS transport, Enterprise Admin in both clients, shared security/policies, Neon migration, deployment and final integration.
- **Aroma:** automated alert engine and lifecycle, data/audit retention, Dockerfiles and Compose, Zone Admin in both clients.
- **Sai Varsha:** automated notifications and email, payment history and receipt APIs/PDF, Razorpay Checkout and End-user in both clients.
- **Start after the five agreed Phase 2 fixes:** map location picker/search and feasible meter drilldown; compact chart period/comparison context; automatic filters; remove generic user count from zone hover; Razor Add Zone provisioning parity. Verify these, do not reimplement indiscriminately.
- Use one ASP.NET Core API, EF Core and PostgreSQL; separate React and MVC/Razor clients over HTTP. Only backend processes access PostgreSQL/RabbitMQ. Preserve Phase 2 identity, authorization, audit, design and shared components.
- Include all React Core/Extra and Razor Required features with parity. Keep the internal mock payment and fixed-rate tariff for Razor assessment; official slab tariff and Razorpay Test Mode are the shared product defaults. Razor explicitly excludes external gateways and several advanced features: expanded scope is user-directed; confirm assessment acceptance rather than silently treating exclusions as requirements.
- Develop with separate local PostgreSQL databases. Compose must retain local PostgreSQL even after Neon deployment. No hosting vendor or topology selected now; reserve a final deployment window.
- **Baseline is assumed, not audited:** no current repository commit, builds, migrations or runtime verified. M01 must establish actual state and update AGENTS.md for Phase 3. Read DESIGN_SYSTEM.md and COMPONENTS.md; avoid unrelated refactoring.
- **Official deadlines:** Razor freeze 9 Dec 2026 EOD, demo 10 Dec morning; React freeze 10 Dec 2026 11:59 PM on main, demo 11 Dec. Prioritize shared required workflows and Docker for earlier freeze. No invented individual deadlines.

## 2. Execution order and parallel lanes
A dependency means the named task must deliver the relevant contract or working implementation before the dependent task can be accepted. UI scaffolding and isolated tests may start on agreed contracts; mock data is not completion. Execute any ready card rather than strictly by number. IDs are authoritative; partial handoffs are explicitly identified below.

| **Wave / gate** | Manan | Aroma | Sai Varsha |
|---|---|---|---|
| **W0: foundation** | M01–M02; publish G0/G1 | A01 rule design; A03 Docker skeleton | S01 notification design; S02 receipt contract |
| **W1: capstone** | M03–M04; G2 | A03 networking; A01 isolated tests | S01 delivery tests; S02 PDF fixtures |
| **W2: business** | M05–M07; G3/G4 | A01 live integration; A02 retention | S01 event integration; S02 history/receipts |
| **W3: live and payments** | M08–M10; G5/G6 | A04/A05 Zone UI; A03 complete | S03/S04 End-user UI and checkout |
| **W4: local acceptance** | M11–M13; G7 | A06 Zone/container acceptance | S05 End-user acceptance |
| **W5: deployment** | M14–M15; G8/G9 | Container and Zone smoke checks | End-user and notification smoke checks |

**Initial solo sequence:** M01 → M02 → M03 → M04. Publish contracts at M02 before full implementation. Start billing pure-function tests and provider onboarding independently; do not wait for teammates to implement alerts, notifications or Docker to prove command processing locally.

**Critical path:** M01 → M02 → M03 → M04 → command UI/Compose; M05 → A01 → live alert rollups; M06 → M07 → S02/S04; M08 → S01 real SMS; M09 → all live UIs; M10 → M11/M12 policy and Enterprise acceptance; M13 + A06 + S05 → M14 → M15. External provider approval and hosting are separate risks.

### Handoff gates
- **G0 — baseline (M01):** corrected Phase 2, runnable builds, database and role accounts; actual commit and blockers recorded.
- **G1 — contracts/schema (M02):** migrations, DTOs, events, job interfaces, sample payloads and ownership; contract release can precede implementations.
- **G2 — commands (M03/M04):** persisted bulk requests, RabbitMQ delivery, Worker outcomes, scoped status APIs and duplicate/retry tests.
- **G3 — readings/alerts (M05/A01):** simulator, persisted reading event, four rules, lifecycle and scoped rollups; reading contract released before alert integration.
- **G4 — billing (M06):** official tariff, fixed-rate alternative, scheduled/manual generation, late fee, daily reconciliation and dashboard totals.
- **G5 — payment/SMS (M07/M08):** mock and test gateway, verified payment states, SMS interface and actual provider verification or explicit blocker.
- **G6 — live/policies/notifications (M09/M10/A02/S01):** authorized live invalidation, enforced policies, safe retention and preference-aware notifications.
- **G7 — local release (M13/A06/S05):** both clients, all required workflows, Compose and tests verified; M11/M12 complete.
- **G8 — deployment (M14):** Neon migration, hosted clients/API/Worker/broker, public links and smoke evidence.
- **G9 — final acceptance (M15):** final regression, README, demos and explicit unresolved limitations.

### How to avoid blocking parallel development
- Manan alone authors migrations; Aroma and Varsha submit entity/index proposals at M02. Release schema slices and API families in small PRs; no competing migration snapshots.
- Alert and notification interfaces are defined before producers; use test fixtures/no-op adapters only in isolated tests. Persist business outcomes independently of external delivery. No silent production fallback or invented endpoints.
- Aroma starts Docker skeleton against known project paths, completes connectivity as M03/M04 land. Manan can run local broker/database without waiting for Compose.
- Role owners scaffold typed services/views from G1; integrate each ready endpoint family, not all backend at once. Coordinate shared clients, navigation, charts and notification header before editing.
- Record missing artifact, owner and next ready task when blocked. Required scope remains release-critical regardless of owner; escalate and explicitly reassign if needed.

## 3. Detailed task cards — Manan

### M01 | Baseline, configuration and agent scope

**Blocked by:** Completed Phase 2 fixes; first solo task.

**Unblocks / output:** G0; all developers.

- **Git/runtime:** fetch refs, inspect main and open PRs, record commit, tag corrected Phase 2 baseline; build API, React and Razor, run lint/tests and record actual warnings. Verify five fixes in both clients where applicable.
- **Database:** verify migration history, representative records, seeded accounts and scoped reads/writes; separate local DBs; preserve existing data. Check cumulative versus interval reading semantics and existing bill/day fields.
- **Configuration:** retain Clean Architecture and shared clients; document local DB, JWT, SMTP, broker, simulator and provider secrets via environment/user-secrets. Update AGENTS.md obsolete phase scope; no credentials in Git.
- **External onboarding:** begin Razorpay test account and SMS provider eligibility/DLT/template checks now; no hosting decision required. Record access and approval blockers.

**Acceptance:** Reproducible baseline, real role accounts and verified fixes; unresolved baseline issues recorded before dependent integration.

### M02 | Schema, migrations and API/event contracts

**Blocked by:** M01.

**Unblocks / output:** G1; M03–M10, A01–A03, S01–S04.

- **Schema:** reuse existing entities; add tariff mode/version snapshot, bill charge lines/generated date/due date/status, payment attempts/provider IDs, command batches/items, alert rule metadata and notification delivery state as needed. Preserve numeric IDs and relationships.
- **Constraints:** unique meter/period bill, unique successful payment per bill and provider transaction, one unresolved alert per meter/rule, command identity and reading deduplication. Index meter/time, scoped status/date and pending jobs. Use decimal money, UTC timestamps and concurrency tokens.
- **Contracts:** publish scoped request/response DTOs, paging/errors, command lifecycle, reading committed event, bill/payment/alert events, notification and SMS interfaces, scheduler registration and SignalR invalidation payloads. Define event IDs and idempotency keys.
- **Migrations:** Manan owns all EF changes; review teammate proposals early, upgrade existing DB and fresh seed; preserve historical bills without recalculating them. Seed known tariff/readings and deterministic demo cases; document reset.
- **Security:** reuse existing role policies; define Enterprise global, Zone own-zone, End-user own-resource scope and configurable permission checks. Publish exact routes and examples, not speculative endpoints.

**Acceptance:** Schema upgrades safely; contracts and sample fixtures released; all owners can begin independent implementation.

### M03 | RabbitMQ and Worker foundation

**Blocked by:** M02 command contract/schema.

**Unblocks / output:** M04; A03; G2 infrastructure.

- Create Backend/MDMS.Worker with DI, logging, scoped EF contexts, cancellation and graceful shutdown. Keep domain/use cases shared with API; no direct frontend broker access.
- Configure durable exchange, queue, routing key, persistent messages, publisher confirmation and bounded consumer prefetch. Use environment-based connection settings and local broker credentials; no production defaults.
- Define versioned message containing command ID and correlation ID; PostgreSQL remains authoritative. Handle reconnect and startup failures with bounded retry and useful health/log output.
- Provide scheduler hosting conventions for simulator, billing, inactivity checks, retention and notifications; each job independently configurable and protected from overlapping execution.

**Acceptance:** API publisher and Worker consumer communicate with local RabbitMQ; graceful shutdown and configuration documented.

### M04 | Bulk meter commands and Worker processing

**Blocked by:** M03; M02 command schema.

**Unblocks / output:** G2; M11, A05, A03 full command test.

- **API:** authorize Enterprise/Zone, validate nonempty distinct meter IDs, command type, eligible meters and scope before writes; persist batch and one command per meter transactionally. Define batch limits and reject foreign IDs.
- Publish after commit; mark Queued only when confirmed, without overwriting newer states. Recover pending/unpublished commands with bounded reconciliation; document publish/DB crash window without requiring transactional outbox.
- **Worker:** Pending/Queued/Processing/Succeeded/Failed; atomically claim command, simulate Ping Meter or retrieve latest stored reading, persist result/timestamps/error safely. Handle missing reading and unreachable meter. Recover stale processing claims; acknowledge only after durable result; bounded retries and idempotent duplicate delivery.
- **Reads:** scoped request summary, aggregate status/counts, paged individual results and history. Audit submission and outcomes; emit status invalidation for M09.
- **Tests:** invalid/foreign IDs, duplicate submit/delivery, broker unavailable, transient/permanent failure, Worker restart and persisted result.

**Acceptance:** Both commands traverse API → PostgreSQL → RabbitMQ → Worker → PostgreSQL; status API reflects real results and duplicate delivery is safe.

### M05 | Reading simulator, ingestion and analytics

**Blocked by:** M02; M03 hosting convention.

**Unblocks / output:** G3 reading contract; A01; M06/M09; all live dashboards.

- **Simulator:** repository runnable script/Worker job, configurable 10–30 second interval, active meters only, realistic daily patterns, small variation, spikes and gaps; deterministic demo seed and safe stop. Avoid generating duplicate readings on restart or multiple instances.
- **Ingestion:** validate meter, timestamp, units and monotonic cumulative values where applicable; define reset/gap handling; persist before publishing reading event. No fabricated missing readings or double counting interval and cumulative data.
- **Analytics:** extend existing scoped dashboard/chart/report queries with bounded windows, latest reading/last sync, correct day/week/month/year grouping and comparison periods. Index and paginate; limit chart points and query size.
- **Handoff:** provide committed-reading event and query interface to Aroma; expose last-sync and chart contracts to role owners. Tests cover known totals, gaps, duplicates, boundaries and inactive meters.

**Acceptance:** Readings arrive continuously, persist and reconcile with charts; simulator can be started/stopped independently; A01 receives actual committed readings.

### M06 | Tariff engine, bill generation and overdue processing

**Blocked by:** M02; M05 reading semantics (pure tests may start earlier).

**Unblocks / output:** G4; M07, S02/S03, M11/A04.

- **Pure backend calculation:** first 100 units INR 3.50, next 100 INR 4.80, above 200 INR 6.00; fixed INR 50; tax 5% of energy + fixed; round total once to two decimals. Fixed-rate alternative configurable (INR 5 example), no frontend-specific business rules. Snapshot tariff and amounts at generation.
- **Consumption:** use opening/closing cumulative readings or verified equivalent interval totals, define missing boundaries and reset behavior. Generate for active meters on first of month for completed period; manual Enterprise action and script for chosen month, optional scoped Zone generation only if approved. Define bill date and due date (12th of month after bill date) explicitly; no silent backdating.
- Persist bill and daily reading/consumption/cost breakdown atomically; allocate fixed/tax/rounding remainder transparently so daily totals plus separately shown late fee reconcile exactly. Unique meter/period prevents concurrent duplicates; report skipped/missing data.
- **Status:** Pending, Overdue, Paid; apply flat INR 25 once after due date to unpaid slab bills; fixed mode compatibility policy documented. Use configured business timezone; no late fee after payment. Publish bill-generated/due/overdue events and audit.
- Dashboard totals and existing bill PDF/print use stored amounts; outstanding includes late fee, last payment from successful records. Tests 0/100/101/200/201 units, 256 = 1276.80 (1301.80 overdue), fixed 150 = 750, duplicate generation, daily reconciliation and due boundaries.

**Acceptance:** Scheduled and manual generation persist correct totals and daily details, duplicate runs safe, overdue transition verified; both tariff modes tested.

### M07 | Payment backend, Razorpay Test Mode and integrity

**Blocked by:** M02 payment contract; M06 payable amount.

**Unblocks / output:** G5 payment; S02/S04; M11 financial totals.

- **Provider abstraction:** internal mock with deterministic test success/failure and simulated delay; Razorpay Test Mode order creation and verification. Server calculates amount in minor units and currency; never accept client price or real card data. Keep secret server-side.
- **Order/attempt lifecycle:** validate bill ownership and eligibility, reuse active order/idempotency key, persist attempts and provider references. Prevent concurrent successful payment; handle amount changes/late fee while order pending by explicit expiry/reconciliation policy.
- Verify checkout signature, stored order association, amount/currency and captured status via provider; authenticate webhook using raw body/signature and separate secret. Handle duplicates/out-of-order callbacks, cancellation, failed and pending payments; reconcile uncertain status. Do not mark Paid from browser callback alone.
- Commit successful transaction, bill Paid and audit atomically; publish payment event after durable write. Failed attempts retained, bill remains Pending/Overdue; safe retry and no second charge. Expose scoped order/status contracts and payment history query interface to Varsha.
- **Tests:** mock success/failure, wrong owner, forged signature, amount mismatch, duplicate callback/webhook, concurrent pay, capture uncertainty; real test-mode checkout evidence required separately.

**Acceptance:** Both providers work against same bill state; verified captured test payment persists once; failure does not mark paid; no live keys or money transfer.

### M08 | Actual SMS gateway transport

**Blocked by:** M02 delivery interface; provider account/approval for real send.

**Unblocks / output:** G5 SMS; S01 actual SMS channel.

- Select provider after checking India delivery, DLT sender/template requirements, trial limits, costs and consent; configure credentials and approved templates securely. Use verified test recipients only.
- Implement reusable SMS sender interface and simulated adapter for tests; validate phone format, map provider message ID/status, handle timeouts, rate limits and bounded retries. Distinguish accepted, delivered, failed and simulated; never log secrets or full sensitive message data.
- Coordinate template IDs/variables and delivery state with Varsha; notification service owns preference checks and event routing. Avoid duplicate sends on uncertain provider response; document reconciliation and callback verification if used.
- Verify actual SMS on authorized recipient; if onboarding blocked, record limitation and keep explicit simulation for local tests without claiming real delivery.

**Acceptance:** Provider-independent transport and documented configuration; real SMS delivery demonstrated or external blocker explicitly recorded.

### M09 | SignalR and shared live-update infrastructure

**Blocked by:** M02 event contracts; M04/M05 for live verification.

**Unblocks / output:** G6 live; M11, A04/A05, S03/S04.

- **API hub:** authenticate connections, derive role/zone/customer groups from trusted identity; publish minimal invalidation events, never broadcast private data. Revalidate scope on reconnect and account changes; avoid logging query tokens.
- **Worker-to-API bridge:** use agreed internal authenticated channel or persisted change feed so Worker commits trigger API hub notifications; do not assume Worker can access in-process hub context. Keep PostgreSQL authoritative; recover missed events by refetch.
- **React and Razor shared clients:** connect once per appropriate session, subscribe/unsubscribe on navigation, reconnect and refresh, coalesce events; bounded polling fallback while disconnected, stop on leave/logout. Preserve filters and avoid flicker/stale responses.
- **Events:** reading, alert, command, bill, payment and notification invalidation; role owners wire feature queries. Test cross-role isolation, reconnect, logout, duplicate events and bounded requests.

**Acceptance:** Both clients update without reload, including Worker-originated changes; no cross-scope events or runaway polling.

### M10 | Enterprise policy enforcement and audit completeness

**Blocked by:** M02; existing Phase 2 security; M06/M07 for final audit coverage.

**Unblocks / output:** G6 policies; M11/M12; A02 policy contract.

- **Audit:** reuse writer; cover login/logout, create/edit/status, import/export, billing, payment, alert changes, commands and policy changes. Record actor/system, action, resource, UTC time and outcome; no secrets. Coordinate A01/S01 audit hooks.
- **Idle timeout:** enforce Enterprise configured duration in React/Razor and server session/token policy; session-expired page, activity semantics, safe logout and expired/inactive account rejection. Do not rely solely on client timers.
- **Localization:** shared currency/date/timezone formatting contract; use actual bill currency, no implied FX conversion; consistent date filters and business timezone. Preserve existing language/theme behavior.
- **Permissions matrix Extra:** Enterprise editable grants/denials for supported role actions, server-side enforcement and UI affordances; default deny, protect last admin and immutable scope boundaries, audit changes and invalidate stale permissions. Test escalation and direct API access.
- **Retention policy contract:** define protected financial/audit dependencies, cutoff and dry-run expectations for A02; approve destructive behavior before enablement.

**Acceptance:** Policies actually enforced in API and both clients; audit entries real; permission changes cannot bypass resource scope.

### M11 | Enterprise live operations — both frontends

**Blocked by:** M04/M05/M09 per feature; A01 alert API for final rollups.

**Unblocks / output:** Enterprise operational acceptance; M13.

- **Dashboard/map:** live consumption, last sync, critical unresolved counts and zone rollups from scoped API. Preserve corrected map picker/search/drilldown and consumer count; do not reintroduce generic user count or fabricate coordinates.
- **Alerts:** real severity/status/rule filters, meter/zone context and permitted lifecycle actions with notes; use Aroma API and audit, not duplicate rule engine.
- **Commands:** multi-select meters, choose Ping/Latest Reading, confirmation, submit once, batch summary and individual status/results, refresh/live updates and errors. Preserve paging/selection semantics.
- React typed services/shared components; Razor controllers/ViewModels/typed client with antiforgery. Preserve automatic filters, chart date context, responsive layout and loading/empty/error states.

**Acceptance:** Enterprise can observe live readings/alerts and complete bulk commands in both clients; persisted results and counts match API.

### M12 | Enterprise billing, policies and audit UI — both frontends

**Blocked by:** M06/M07/M10; A02 retention status for final check.

**Unblocks / output:** Enterprise financial/policy acceptance; M13.

- **Billing:** manual chosen-month generation with confirmation and results, tariff configuration for authorized admin, real totals and status filters, charge breakdown and existing bill PDF/print. No frontend tariff arithmetic.
- **Policies:** retention/audit retention, timeout, localization and permission matrix editable with validation and feedback; show actual policy effects and protected scope. Coordinate A02 retention dry-run/status.
- **Audit:** real entries for new workflows, existing filters and CSV/PDF exports; verify same scoped results. Use shared client and existing UI; handle errors and pending states.
- Check Enterprise role routes, responsive layout, keyboard access, contrast and consistent charts/filters across both clients.

**Acceptance:** Enterprise billing and policy operations persist and affect backend behavior; audit and financial totals reconcile.

### M13 | Local backend and cross-application acceptance

**Blocked by:** M01–M12; A06/S05 for G7.

**Unblocks / output:** G7; M14.

- **Backend:** run isolated migration/seed, tariff, duplicate billing, payment, alerts, command Worker/broker, notification, retention and security tests. Include cross-zone/customer negative cases and concurrency. Verify no secrets or demo bypasses.
- **React:** at least 10 meaningful automated tests across tariff backend coverage, chart grouping, role guard, DataTable and validated form; ensure React suite itself covers UI cases and document one-command combined test runner. Error boundary, lazy routes, clean ESLint, no dead code, bounded charts and accessible responsive states.
- **Razor:** build/test controllers and typed clients, antiforgery, error/empty/loading, responsive and role routes. Verify all three roles in both clients against same DB; run Compose from clean environment and restart to prove persistence.
- **Acceptance evidence:** record commands/results, screenshots, known issues and PR references; rehearse required Razor demo first. Do not wait for hosting to prove local workflows.

**Acceptance:** G7 passes with both role-owner acceptance cards and real Compose workflow; any unresolved mandatory item explicitly blocks release.

### M14 | Neon migration and cloud deployment

**Blocked by:** G7; hosting decision reserved for this stage.

**Unblocks / output:** G8; M15.

- Choose hosting topology based on available budget, persistent Worker/broker, SignalR/WebSocket support, HTTPS, networking and both frontend requirements. Keep deployment independent of business logic; no vendor chosen in advance.
- Create Neon PostgreSQL, configure TLS and compatible connection settings, backup local data, apply EF migrations once and seed or transfer approved demo data; verify counts, relationships, sequences and representative queries. Never copy real secrets or destructive test data.
- Deploy React and Razor, API, Worker/simulator and RabbitMQ; use private service networking where possible, restricted CORS, correct browser-facing API/hub URLs, secure cookies, webhook HTTPS and environment secrets. Keep local five-service Compose plus React usable.
- Validate hosted role logins, live updates, commands, payment test webhook, SMS/email, billing and persistence. Publish links in README; if API/simulator hosting impractical, document React Extra limitation rather than claiming full deployment. Reserve rollback and smoke-test time.

**Acceptance:** Hosted clients and shared backend verified with Neon; local Compose remains reproducible; deployment limitations explicitly documented.

### M15 | Final technical integration, documentation and demo

**Blocked by:** M14/G8; G7; all owner signoffs.

**Unblocks / output:** G9; final submission.

- Run final regression on frozen commit; verify both clients and local fallback, clean builds/tests, no secrets, migration instructions and correct public links. Review all PRs and unresolved blockers.
- **README:** setup, Compose build/start/stop, local/Neon config, folder structure, tariff, test accounts via safe setup, simulator/alert/bill/retention scripts, provider setup, screenshots, known issues and deployment links.
- **Demo:** reading → threshold alert → Zone/Enterprise/map → bill → test payment → receipt/notification/audit; show bulk commands through RabbitMQ/Worker and Docker persistence. Rehearse success/failure and duplicate prevention. Each member explains shared architecture and own work.
- Observe separate official freeze times; do not represent post-freeze changes as evaluated work. Record final commit and actual evidence; no completion claim for simulated or untested real integrations.

**Acceptance:** G9 checklist signed off, submission artifacts and demo reproducible; explicit limitations if any.

## 4. Detailed task cards — Aroma

### A01 | Automated alert engine and lifecycle

**Blocked by:** M02 contract; M05 committed readings for live acceptance.

**Unblocks / output:** G3 alerts; M11, A04, S01.

- **Rules:** high/low consumption, abnormal reading frequency and inactive meter using persisted zone thresholds. Define evaluation window, units, threshold equality and missing-data behavior with Manan; high threshold strictly exceeded. Run server-side after committed reading and scheduled inactivity scan even when no readings arrive.
- Persist meter/zone/customer, rule, severity, observed value/threshold, timestamp and status; prevent duplicate unresolved alerts under concurrency. Acknowledged remains unresolved; resolved permits a later new incident according to documented rule semantics.
- **Lifecycle:** Open → Acknowledged → Resolved, actor/time and resolution note; validate allowed transitions and role/zone scope, audit each change. Expose scoped paged list and critical unresolved rollups for dashboard/map; customer only sees own permitted data.
- Publish alert-created/lifecycle events for notifications/live invalidation; notify Zone Admin of critical alerts via S01, no direct SMS integration. Register inactivity job using M03 convention; Manan authors migrations.
- **Tests:** threshold boundary, four rules, gaps/inactivity, duplicate concurrent events, resolved rollup, foreign zone/customer access and persisted status.

**Acceptance:** Real reading triggers correct alert once, lifecycle persists and critical counts update; contract handed to all consumers.

### A02 | Data and audit retention services

**Blocked by:** M02 policy contract; M10 approved retention semantics for enablement.

**Unblocks / output:** G6 retention; M12 policy UI.

- Reuse Enterprise retention settings; implement scheduled Worker and manual API cleanup using M03 hosting convention. Apply UTC/business cutoff consistently.
- Follow the approved policy in `PHASE_3_DECISIONS.md`: hard-delete eligible meter readings and audit logs, with no audit-category exemptions; preserve unbilled consumption periods, billing boundaries, and latest meter readings; never delete financial records.
- Dry-run counts are read-only. Actual cleanup uses bounded batches, cancellation, a shared PostgreSQL overlap lock, successful-run metadata updates (including zero-delete runs), and `IAuditWriter` aggregate-count auditing.
- Scheduled destructive cleanup requires `RetentionScheduler:Enabled=true` and `RetentionScheduler:DestructiveCleanupApproved=true` following M10 retention-boundary sign-off. Validate settings and rerun safety; do not run destructive tests against the shared DB.
- Test cutoff boundaries, repeat execution, protected references, disabled policy and failure recovery. Provide execution/status contract for Enterprise UI.

**Acceptance:** Retention settings have observable effect without corrupting history; repeatable safe script and evidence documented.

### A03 | Dockerfiles and Docker Compose

**Blocked by:** M01 project paths; M02 config; M03/M04 for full verification.

**Unblocks / output:** G7 container acceptance; M14 deployment portability.

- Create multi-stage Dockerfiles for MDMS.Web, MDMS.API, MDMS.Worker and React; use appropriate build/runtime images, non-root where practical, .dockerignore and no secrets in image layers.
- Compose required five services Web/API/Worker/PostgreSQL/RabbitMQ plus React for unified local run; shared network/service DNS, named PostgreSQL volume and broker persistence as appropriate. Configure internal vs browser-facing URLs correctly.
- Environment variables for DB, broker, JWT, SMTP, simulator, provider test settings; safe .env.example. Health checks/readiness and migration ownership (one migration runner, not racing services); restart behavior and graceful stop.
- Verify docker compose up --build, service connectivity, command through Worker and visible result, restart persistence, clean setup and stop instructions. Keep local DB service even when cloud uses Neon; do not choose hosting vendor.
- Coordinate configuration changes with Manan; start skeleton early, finish integration once backend available.

**Acceptance:** All required containers and React start reproducibly; real command workflow and persistence verified; README commands usable.

### A04 | Zone live dashboards, alerts and reports — both frontends

**Blocked by:** M05/M09; A01; M06 for financial totals.

**Unblocks / output:** Zone live/alert acceptance; A06.

- **Live dashboard and meter details:** last sync, consumption, bounded charts, actual bill totals and critical unresolved alerts. Use shared live invalidation and fallback; preserve corrected chart context and auto filters.
- **Alerts:** severity/rule/status/date filters, meter/customer context, acknowledge/resolve with note, audit feedback and refresh. Threshold settings for four rules with server validation; no client-side rule evaluation.
- **Reports:** live data with correct selected period and comparison, scoped meter filters and existing CSV/PDF downloads; preserve table paging and empty/error/loading states.
- React typed adapters and Razor MVC/ViewModels/antiforgery; use existing components, role restrictions and responsive layout.

**Acceptance:** Zone Admin sees only own zone, real alerts and totals, and can change thresholds/lifecycle in both clients.

### A05 | Zone bulk commands — both frontends

**Blocked by:** M04/G2; M09 for live status.

**Unblocks / output:** Zone command acceptance; A06.

- Use existing meter table selection, selected count and command type (Ping/Latest Reading); explicit confirmation and pending state. Do not send commands on filter changes.
- Wire scoped batch submission, request history, aggregate and individual statuses/results, timestamps and safe errors. Support refresh/live updates and partial failures; retain selected filters and paging.
- Use shared API contracts and authorization; no direct RabbitMQ access or duplicate handlers. Test foreign meter IDs, empty selection, repeated submit and Worker failure in both clients.

**Acceptance:** Zone Admin can submit and track commands end-to-end with real persisted results and correct scope.

### A06 | Zone, alert, retention and container acceptance

**Blocked by:** A01–A05; relevant G2–G6.

**Unblocks / output:** G7 with M13/S05.

- Verify all owned backend rules, retention and Compose tests; run both Zone clients against same DB, real live readings, alert transitions, commands, reports and financial totals.
- Check Phase 2 regression, responsive/accessibility, error states, build/lint and negative scope. Fix owned failures; coordinate shared-file changes.
- Provide PR references, test evidence, Docker instructions and known blockers; support M14 hosted smoke checks without taking ownership of deployment.

**Acceptance:** Owned modules pass real API and Compose acceptance; no hidden mock or mandatory gap.

## 5. Detailed task cards — Sai Varsha

### S01 | Automated notification service and email

**Blocked by:** M02 event/delivery contracts; M05/M06/M07/A01 for live events; M08 for real SMS.

**Unblocks / output:** G6 notifications; all role headers; S03/S04.

- Reuse existing notification entities/preferences and SMTP; handle bill generated, due soon, overdue, payment success/failure, own-meter alerts and critical alerts for assigned Zone Admin. Maintenance events where existing workflow supports them. Define due reminder schedule and recipient rules.
- Persist in-app notifications and per-channel delivery outcomes; respect email/SMS preferences at send time, validate recipient scope, deduplicate event/recipient/channel and scheduled reminders. Use stable event IDs and bounded retry; delivery failure must not roll back business transaction.
- Use Manan SMS sender interface and existing email infrastructure; templates contain minimal appropriate data, approved SMS variables and no sensitive credentials. Distinguish simulated, accepted, delivered and failed; do not claim send if disabled or failed.
- Register background delivery/reminder jobs under M03 convention; coordinate schema with Manan. Refresh shared header/list unread counts for all roles using M09 event contract; preserve mark one/all read.
- **Tests:** disabled channel, correct recipients, duplicate event, retry/failure, due-date boundary, unread persistence and cross-user denial.

**Acceptance:** Real events produce correct persisted notifications; preferences honored; actual email/SMS verified where configured, simulation labeled.

### S02 | Payment history and PDF receipt APIs

**Blocked by:** M02 contract; M07 persisted payment query for final acceptance.

**Unblocks / output:** S04; End-user payment document acceptance.

- **History:** scoped paged transactions with bill, amount/currency, method, reference, status and timestamp; include failed attempts appropriately. Reuse payment service query, never mutate payment state from history.
- **Receipt:** generate PDF from successful stored payment and bill snapshot; include receipt/reference, customer/meter, billing period, amount, method, payment time and status. No card details; no receipt for failed/pending attempt.
- **Download:** authorized own-payment endpoint, correct MIME/content-disposition and safe filename; readable print layout, error handling and no foreign receipt access. Use existing PDF library and conventions.
- **Tests:** success receipt matches stored amount, invalid/foreign IDs, failed attempt, paging and file integrity. Coordinate DTOs and migrations with Manan.

**Acceptance:** Own payment history and successful receipt PDF work through shared API; no duplicate payment logic.

### S03 | End-user live dashboard, bills and notifications — both frontends

**Blocked by:** M05/M06/M09; S01 for final notifications.

**Unblocks / output:** End-user live/billing acceptance; S04/S05.

- **Dashboard:** own consumption, last sync, current bill, outstanding balance and last successful payment from API; live updates without reload. Meter Data chart actual date range/interval/comparison and bounded readings table; preserve automatic filters.
- **Bills:** latest-first history, Pending/Overdue/Paid, due date and charge breakdown including late fee; daily table reconciles with total. Existing bill PDF/print works with generated bills; no client-side tariff calculation.
- **Notifications:** real event list, All/Unread, mark one/all read, synchronized header and preferences; show correct delivery status where applicable. No foreign meter/recipient data.
- React shared services and Razor typed MVC client/antiforgery; accessible responsive states, errors and loading.

**Acceptance:** Both End-user clients show real own data and live updates; bills and notifications reconcile with backend.

### S04 | Razorpay Checkout, payment result and receipts — both frontends

**Blocked by:** M07/G5; S02; S03 bill detail.

**Unblocks / output:** End-user payment acceptance; S05.

- Pay Now shows server payable amount including late fee and UPI/Card/Net Banking options via test checkout. Use public test key/order from API; no secret or card collection in app. Support internal mock mode for assessment and deterministic tests.
- Prevent duplicate clicks, handle checkout cancellation, failure and pending verification; submit provider callback to backend and display success only after authoritative Paid result. Refetch status on uncertain response/reconnect; safe retry only when allowed.
- Payment history and successful receipt download/print using S02; update bill, dashboard and notifications after verified payment. Preserve loading/error states and accessible responsive UX.
- Verify both clients with test-mode success/failure, mock success/failure, cancelled checkout, duplicate click, expired order and foreign bill denial. No actual money.

**Acceptance:** End-user completes verified test payment and downloads matching receipt in both clients; failure/retry and duplicate prevention work.

### S05 | End-user, notifications and payment acceptance

**Blocked by:** S01–S04; relevant G4–G6.

**Unblocks / output:** G7 with M13/A06.

- Verify all owned screens, notification preferences/delivery, payment history, receipts and real live updates across both clients. Test actual test gateway and mock; distinguish simulated SMS from real delivery.
- Run owned backend/frontend tests, builds/lint, responsive/accessibility and negative scope; verify Phase 2 profile and bill PDF regressions. Fix owned failures and coordinate shared header changes.
- Provide test evidence, PR references, configuration/template notes and known blockers; support M14 hosted smoke checks.

**Acceptance:** Owned modules pass real API acceptance; no hidden mock or unverified payment success.

## 6. API handoff reference and ownership rules
The route families below are existing Phase 2 references or Phase 3 brief suggestions, not verified current endpoints. Manan publishes actual OpenAPI and DTOs; extend existing services rather than duplicate routes.

| API family / contract | Required extension / consumers |
|---|---|
| /api/meterreadings, /api/analytics, /api/dashboards | M05 live windows, last sync, totals; all roles |
| /api/zones, /api/meters | M11 map rollups and command selection; Manan/Aroma |
| /api/billing/generate, /api/bills, /api/billdays | M06 generation, tariff, daily details; all roles |
| /api/bills/{id}/payments/mock | M07 mock attempt; Varsha |
| Payment order / verify / webhook / status | M07 actual paths to publish; Varsha |
| Payment history / receipt | S02 scoped reads/PDF; Varsha |
| /api/alerts, /api/zonesettings | A01 rules/lifecycle/thresholds; Manan/Aroma |
| /api/meter-commands/bulk | M04 submit; Manan/Aroma |
| /api/meter-commands/{requestId} and /commands | M04 summary/results; Manan/Aroma |
| /api/notifications, preferences | S01 events/delivery/read state; all roles |
| /api/enterprisesettings, /api/auditlogs | M10 policies/audit; A02 retention; Manan |
| SignalR hub and event contracts | M09 authorized invalidation; all roles |
| SMS sender / background job interfaces | M08/M03; S01/A02/A01 |

**Every new contract handoff:** HTTP method/path, roles/scope, DTOs, numeric IDs, query/defaults, validation/errors, status codes, file content type, event version/idempotency, sample request, test setup, implementation status and PR/commit reference. Positive and negative tests before marking ready.

**Shared ownership:** Manan owns migrations, auth/authorization, shared API clients, SignalR, navigation and shared infrastructure. Aroma owns alert/retention services and Docker; Varsha owns notification delivery orchestration/header and payment receipt/history. Role-specific services/controllers/views belong to respective role owner. Coordinate shared chart/DataTable/profile changes with existing owners before editing; no independent contract changes.

## 7. Git, AI-agent workflow and integration discipline
- Use focused branches, e.g. feature/p3-schema, feature/p3-meter-commands, feature/p3-billing, feature/p3-alert-engine, feature/p3-zone-live, feature/p3-notifications, feature/p3-enduser-payments, feature/p3-docker. Branch from latest compatible prerequisite; keep main runnable.
- Commit and push tested increments; open PRs with task IDs, gate, summary, tests, migrations/config and limitations. Review scope, authorization, secrets, duplicate logic and shared-file conflicts. Manan reviews shared backend contracts and migrations; do not bypass required review.
- **Before each Antigravity task:** supply task ID, this plan, relevant brief sections, AGENTS.md and actual repo paths. Ask for targeted inspection, implementation, checks, changed files and blockers. Do not ask one agent to implement whole plan or broad refactor.
- Use separate local databases and secrets; no destructive shared tests. Keep .env.example safe; no provider credentials, JWTs or real customer data in commits. Update README and COMPONENTS.md only when relevant contracts change.
- Track Not started / In progress / Blocked / Ready for integration / Verified. Record blocker ID, missing artifact, owner and next ready card. Ready for integration is not acceptance.
- Merge small and often; coordinate migration and shared-client changes. Preserve earlier Razor freeze commit and final React main commit; rehearse before each presentation.

## 8. Final acceptance checklist (G9)
- [ ] **Corrected Phase 2 baseline and all five UX fixes verified**; no regressions in auth, CRUD, reports or scope.
- [ ] **Fresh and upgrade migrations**, seed repeatability, local PostgreSQL and Neon data integrity verified.
- [ ] **Official slab tariff boundaries and 256-unit example pass**; fixed-rate alternative passes; daily breakdown reconciles; scheduled/manual generation duplicate-safe; due date/late fee correct.
- [ ] **Mock and Razorpay Test Mode success/failure**, cancellation/retry, signature/capture and duplicate protection verified; payment history and PDF receipt match stored transaction.
- [ ] **Simulator runs every configured 10–30 seconds**; real persisted readings, gaps/spikes, bounded charts and last sync; SignalR updates both clients with safe fallback.
- [ ] **Four automatic alert rules**, unresolved deduplication, lifecycle/note/audit and critical rollups on Zone/Enterprise/map verified.
- [ ] **Bill/due/payment/alert notifications respect preferences**; real SMS/email evidence or explicit external blocker; unread counts consistent.
- [ ] **Bulk Ping/Latest Reading through API**, PostgreSQL, RabbitMQ, Worker and UI; bounded retry, safe ack, duplicate delivery and restart tested.
- [ ] **Enterprise audit coverage**, retention, idle timeout, localization and editable permissions matrix enforced; no cross-role/zone/customer access.
- [ ] **All three roles in both frontends**; no direct DB/broker access, mock fallback or fabricated data; responsive, accessible, loading/empty/error states.
- [ ] **Docker Compose starts five required services plus React**, networking and named DB volume verified; clean restart and command demo.
- [ ] **Meaningful automated tests**, React UI test cases, backend/Worker integration, clean lint/build and one-command test instructions; no secrets.
- [ ] **Hosted React/Razor/API/Worker/simulator and broker verified with Neon**, or explicit documented deployment limitation; public links in README.
- [ ] **README**, scripts, screenshots, tariff, setup, test accounts, configuration, known issues, PR history and demo rehearsal complete; freeze commits recorded.

## 9. Decisions, limitations and optional scope
- Final ownership follows the agreed role-based allocation with actual SMS transport assigned to Manan. Manan is the primary bottleneck. Aroma alert engine and Docker and Varsha payment UI remain release-critical. Reassign explicitly if necessary, not silently.
- **Billing conflict:** React official slabs versus Razor fixed-rate. Shared configurable modes, slab default and fixed-rate assessment option are proposed reconciliation. Do not branch calculation by frontend. Proposed completed-period generation, daily charge allocation and due-date semantics must be documented at M06; brief wording about month/bill date is ambiguous.
- **Payment conflict:** Razor p4 explicitly prohibits external gateway SDK/keys/webhooks, while React permits test gateway. User chooses Razorpay Test Mode plus internal mock. Confirm trainer acceptance of expanded shared scope; no real money. Test account/webhook access external.
- Actual SMS exceeds React simulation allowance and Razor exclusions. Provider, cost, DLT/approved templates and verified recipient access remain undecided; start onboarding early. Simulated adapter is testing fallback, not actual delivery.
- **All React Extras included:** SignalR, editable permission matrix, hosted API/simulator and .NET/PostgreSQL. Razor excluded advanced features that overlap React are included for parity; unrelated outbox, DLX/replay, advanced Polly, distributed tracing, extra command types and Kubernetes are not assumed requirements.
- Scheduled retention cleanup stays disabled until M10 retention-boundary sign-off; A02 then applies the approved hard-delete policy while preserving financial records, unbilled consumption and required meter-reading boundaries. Localization formats stored currency, does not perform currency conversion. Command retry limits, rule windows and notification reminder timing are contract decisions to document.
- Local PostgreSQL first; Neon and hosting topology decided at M14. Deployment window must be reserved; no provider pricing or availability verified. Compose local remains mandatory.
- No live repository audit, runtime tests or implementation performed while authoring this plan. Current Phase 2 completion, actual routes and effort estimates must be verified at M01. Official deadlines are tight for expanded scope; complete required workflows first and report any unmet extras honestly.

## 10. Source basis
- **MDMS_Phase_2_Execution_Plan_Role_Based.pdf — pp. 1–24:** ten-section structure, parallel lanes, task cards, handoff gates, API ownership, Git discipline and acceptance format. Historical audit is not a current Phase 3 baseline.
- MDMS Project Brief - Phase 3.pdf — React pp. 2–5 (Core/Extra, billing, payments, live data, alerts, policies, quality, tariff/scripts), pp. 6–7 (layout references), pp. 8–9 (evaluation and schedule).
- MDMS_Phase_3_Project.pdf — Razor pp. 2–5 (scope, fixed billing, mock payments, alerts), pp. 6–8 (bulk commands, RabbitMQ/Worker, Docker), pp. 9–11 (architecture, security/tests and schedule).
- AGENTS.md, DESIGN_SYSTEM.md, COMPONENTS.md — existing engineering/design conventions to verify against current repository before implementation.
- **Agreed conversation decisions:** Phase 2 fixes prerequisite, role ownership, full parity and extras, Razorpay Test Mode, actual SMS, local PostgreSQL then Neon, deferred hosting selection. These extend or reconcile source scope as explicitly noted above.
