# MDMS | Unified execution plan

**Remaining Razor Phase 1 + shared backend Phase 2 + React Phase 2 + Razor Phase 2**

Team working document | Latest ownership allocation | Dependency-driven delivery

## 1. Scope, baseline and ownership

- **Manan:** entire backend, database, API contracts, React and Razor authentication and shared API infrastructure, technical integration and final acceptance.
- **Aroma:** administrative read migration and write workflows, server-side tables, CSV/bulk interfaces, administrative reports, charts, map and audit interfaces in both frontends.
- **Sai Varsha:** remaining Razor Phase 1 screens and End-user module, then End-user integration, profile, settings, notifications and alerts in both frontends. No shared security or database ownership.
- Mandatory work assigned to any person still gates final delivery. No deadlines are imposed by this plan.
- Use one ASP.NET Core Web API and PostgreSQL database via EF Core; separate React and Razor frontends. No duplicate business logic, direct frontend database access or active JSON Server runtime after migration.
- Audit baseline: main `075aca0`; 54 GET endpoints across 14 controllers, 13 domain entities, two migrations, existing paging, dashboard, analytics and report services. No Identity/JWT, protected APIs, write operations, CSV/PDF or map coordinates at that snapshot. React Phase 1 UI exists but uses JSON Server. Razor Enterprise and Zone pages exist; End-user, authentication/utility views and full profile remain incomplete. Verify current branches and unpushed work before changing files.
- Audit was static: Razor and React builds passed; React lint reported one DataTable error and warnings; backend build was blocked by locked DLLs from a running API, with vulnerable Pkcs dependency warnings. Runtime and database integrity were not independently verified.
- Preserve existing design, shared components and feature structure. Read relevant requirements, AGENTS.md, DESIGN_SYSTEM.md and COMPONENTS.md. AGENTS.md currently describes Phase 1 only: Manan must update its obsolete scope and JSON Server instructions for Phase 2 before agents implement new work. Do not treat this plan as permission for unrelated refactoring.

## 2. Execution order and parallel lanes

A dependency means the named task must deliver the relevant contract or working implementation before the dependent task can be accepted. UI scaffolding can start from an agreed contract, but mock data is not completion. Tasks within a lane can be split into focused PRs. IDs below are the authoritative references.

| Wave / gate | Manan | Aroma | Sai Varsha |
|---|---|---|---|
| W0: solo start | M01, M02, M03; begin M04 | No work assumed | No work assumed |
| W1: shared foundation | Finish M04; M05, M06; publish G1/G2 | A01 contract review and read migration on available APIs | S01–S03 on preserved Phase 1 baseline or agreed auth contracts |
| W2: core workflows | M07, M08, M09, M10; publish G3/G4 incrementally | A02–A04; integrate each released CRUD endpoint | S04–S06; use released shared APIs |
| W3: operational features | M11, M12, M13; publish G5/G6 | A05–A07 CSV, reports, map, audit | S07–S08 bill PDF, notifications, alerts |
| W4: acceptance | M14 security and cross-app verification | A08 admin acceptance | S09 feature acceptance |

**Tonight (solo):** start M01 → M02 → M03 → M04. Publish contracts before implementation is complete. If time permits, build M05 (React shared infrastructure) and M06 (Razor shared infrastructure). Do not wait for Razor login views; agree their models/actions and use API tests or a temporary local harness. Next implement M07/M08, then remaining modules. No teammate deliverable is required for this initial sequence. Do not claim that all tasks must fit one night.

**Critical path:** M01 → M02 → M03 → M04 → M05/M06 → authenticated frontend read integration; M07 + M08 → M09 → administrative writes and M11 imports; M10 → shared profile/notification writes; M12/M13 → report/map/bill download acceptance. Final gate requires both frontends and all mandatory modules.

### Handoff gates

- **G0 — baseline (M01):** reproducible build/database, Phase 1 tag or branch, agreed ownership, current contracts and configuration instructions.
- **G1 — identity/security (M02–M04):** migration, seed accounts, login/me, role and scope enforcement, negative tests and OpenAPI. Publish role claims, numeric IDs, error format and auth configuration.
- **G2 — frontend foundation (M05/M06):** authenticated React and Razor clients, session/route behavior, shared pagination/error types, Razor auth view contracts. Can be delivered separately per frontend; full dashboard data migration is not required for this gate.
- **G3 — management (M07–M09):** audit writer, provisioning contract and working zone/customer/meter/user endpoints. Release endpoint families independently; provide sample requests and errors.
- **G4 — shared operations (M10):** profile, settings, preferences, alerts and notifications endpoints with scoped tests.
- **G5 — operational (M11):** CSV templates, preview/confirm, export and bulk outcomes; publish exact file and response contracts.
- **G6 — analytics/documents (M12/M13):** verified chart buckets, map summary, report queries and PDF/CSV downloads; document missing-data behavior.
- **G7 — release (M14/A08/S09):** all mandatory screens and workflows verified against same secured backend, clean builds and documented limitations.

### How to avoid blocking parallel development

- Preserve a runnable Phase 1 baseline before enforcing JWT. Sai Varsha can complete missing read-only Razor screens against that baseline using a separate local database/worktree. Never introduce a public bypass into the secured Phase 2 API.
- Keep security cutover on a coordinated integration branch until clients can authenticate. React migration may be incomplete at G2: use explicitly scoped development branches, not a production fallback to JSON Server or demo identities. Merge the complete cutover only when both clients are usable.
- Aroma can inspect existing admin forms, prepare typed service adapters and table URL state before G2. Sai Varsha can complete views and ViewModels before new write APIs. Neither should invent API routes or change shared contracts independently.
- Manan owns shared HTTP clients, auth, routing/layout identity and migrations. Aroma and Sai Varsha own feature services/controllers/views; coordinate changes to IMdmsApiClient/MdmsApiClient and shared layout via small agreed additions. Sai Varsha owns Razor auth markup, Manan owns controller actions and models; agree names before edits.
- If a task is blocked, work on another released module or UI scaffold; record exact missing contract and owner. If a mandatory Sai Varsha feature slips, Manan/Aroma reassign it explicitly; do not leave a hidden release blocker.

## 3. Detailed task cards — Manan
### M01 | Baseline, configuration and agent scope

**Blocked by:** None; first solo task.

**Unblocks / output:** G0; all developers.

- **Git and runtime:** fetch refs, inspect current main and open PRs, check for teammate changes; create a Phase 1 baseline tag/branch. Stop only your own running API if it locks build files. Build solution, Razor and React; record lint and package warnings.
- **Database:** verify PostgreSQL connection, migration history, seed counts and representative GET responses. Use a separate local database for each developer. Resolve task-related dependency vulnerabilities (including reported System.Security.Cryptography.Pkcs warnings) with compatible packages and verify builds.
- **Configuration:** retain Domain/Application/Infrastructure/API separation; configure known React origins, HTTPS outside local development, environment/user-secrets for DB/JWT/SMTP, startup validation and OpenAPI bearer support. Add test project and consistent ProblemDetails/error envelope without exposing secrets.
- **Contracts:** inventory existing routes and DTOs, publish versioned API handoff notes, role names, pagination conventions and error format. Update obsolete Phase 1-only AGENTS.md instructions while preserving design and code conventions.

**Acceptance:** Baseline builds and representative GETs run; migration/seed steps documented; no secrets committed; unresolved failures recorded.


### M02 | Identity schema, additive migrations and seed data

**Blocked by:** M01.

**Unblocks / output:** M03; coordinates and lifecycle data for M12.

- **Identity:** integrate ASP.NET Core Identity using a **unified integer-key user model** (`User : IdentityUser<int>` mapped to the existing `Users` table with `Id` mapped to `UserId`); preserve numeric `UserId`, zone/customer FKs, and all 13 entities. Use Identity hashing and supported schema—no separate authentication user table, linked authentication profile, or parallel password store. Use Identity roles (`EnterpriseAdmin`, `ZoneAdmin`, `Consumer`) as the single authoritative role source with a single-role-per-user invariant (`UQ_AspNetUserRoles_UserId` + `SingleRoleAssignmentService`), and keep `UserName`/`Email` synchronized.
- **Migrations:** add zone coordinates (`Latitude`, `Longitude` with range constraints), user deactivation/lifecycle fields (`UpdatedAt`, `DeactivatedAt`, `DeactivatedByUserId`, `DeactivationReason`, `UserStatusHistories.ChangedByUserId`, effective-range constraint), audit `Details` metadata, and Identity supporting tables (`AspNetRoles`, `AspNetUserRoles`, `AspNetUserTokens`, etc.); retain unique email/normalized email/meter number and owner-zone integrity. Use UTC timestamps and Identity `ConcurrencyStamp` protection. Manan alone authors migrations.
- **Seed:** create repeatable development accounts for all roles via `UserManager<User>` and `SingleRoleAssignmentService`; obtain development passwords from local User Secrets or environment variables (`Seed:DefaultPassword`), never committed secrets. Preserve existing bills, readings, history, and IDs; add coordinates for every zone and 120 days (~4 months) of hourly readings for 12 selected meters without duplicating daily totals.
- **Verification:** test migration from existing Phase 1 DB and fresh DB; run seed twice; verify existing relationships and counts, unique normalized email, single-role invariant, valid coordinates, and history intervals.

**Acceptance:** Existing data survives upgrade; unified Identity accounts and single roles work; seed is repeatable; migration commands documented.


### M03 | Login, JWT and session contracts

**Blocked by:** M02.

**Unblocks / output:** M04–M06; G1 authentication contract.

- **Auth API:** implement login and me, safe DTOs with domain user ID, role, zone and permitted profile; logout clears frontend state and revokes refresh token if one exists. No public registration. Use Identity password verification and reject inactive accounts.
- **JWT:** sign short-lived tokens; validate issuer, audience, signature, expiry and required claims; include minimal subject/role/token identifier. Do not place JWTs in URLs/logs. Prefer no refresh token unless needed; document expiry and logout limitations.
- **Errors:** return consistent 401/403 and validation responses. React brief asks distinct unknown-email, wrong-password and inactive messages; document enumeration risk and confirm trainer expectations; rate-limit login and use generic forgot-password response regardless.
- **Handoff:** publish exact login/me payloads, role landing routes, token lifetime and error examples. Test valid accounts, wrong password, unknown email, inactive user and invalid tokens.

**Acceptance:** All three seeded roles authenticate and me returns correct identity; invalid login/token cases fail safely.


### M04 | Authorization, resource scoping and read contracts

**Blocked by:** M03.

**Unblocks / output:** G1; A01/S04 authenticated reads.

- **Policies:** default-deny protected business endpoints; explicit anonymous auth/setup/reset routes only as needed. Enforce role and current account status on every protected operation, including already-issued tokens after deactivation; resolve trusted current zone/role from database or invalidate stale claims.
- **Resource scope:** Enterprise organization-wide subject to policy; Zone Admin assigned zone only; End-user own records only. Apply scope before filtering, counting, aggregating, exporting or fetching detail. Never trust body/query/route IDs as authorization.
- **Coverage:** secure all existing 54 GETs, including direct IDs, lists, dashboards, bill days, meter readings, analytics, reports, settings, audit and preferences. Audit every controller and new write endpoint against same policies.
- **Tables:** reuse PagedQuery/PagedResult, validate page/pageSize, search, filters, sortBy/sortDir allowlists and date ranges. Verify required fields for meters, customers/users, zones, bills, alerts, audit, readings and notifications. Add missing scoped filters only where needed.
- **Tests:** missing/expired/malformed/tampered JWT, wrong role, foreign zone/customer IDs in every access path, scoped totals and deactivated account. Document 401 vs 403 vs safe 404 conventions.

**Acceptance:** Protected APIs cannot leak foreign records or counts; existing authorized read contracts remain compatible or changes are documented.


### M05 | React authentication and shared API foundation

**Status:** Implemented (`feature/react-auth`) — **G2 React Ready** (pending final M08 password-reset/account-setup endpoint wiring).

**Blocked by:** M03 contract; final acceptance M04.

**Unblocks / output:** G2 React; A01 and S04–S08.

- **Client:** configure VITE_API_BASE_URL in src/services/http.ts; shared Axios bearer interceptor, typed errors and 401 handling. Define numeric IDs and common paged response adapters; no HTTP inside JSX.
- **Session:** AuthContext with refresh persistence as required, clear on logout/expiry, validate restored session via me; document browser storage risk and avoid token exposure. ProtectedRoute and role checks in central routes; safe same-origin return path after login; wrong role goes Access Denied.
- **Identity:** replace shared RoleLayout/ZoneProvider demo role and zone selection with authenticated identity; remove role switcher from Phase 2. Coordinate feature-specific demo IDs with owners. Preserve theme, navigation and shared UI.
- **Auth pages:** wire existing login/logout and forgot/reset/check-email/password-updated/account setup screens to contracts; final reset/setup integration after M08. Handle validation, pending, errors and invalid/expired links. Do not migrate all feature services yourself.
- **Verification:** test three role logins, refresh, logout, direct URL and wrong-role routes; smoke-test a secured read per role without claiming full dashboard migration.

**Acceptance:** Shared client and session are usable by feature owners; auth contract and usage examples published; no demo fallback in final runtime.


### M06 | Razor authentication and shared API foundation *(Implemented — G2 Razor ready)*

**Blocked by:** M03 contract; final acceptance M04; view markup from S01 only for final UI check.

**Unblocks / output:** G2 Razor; A02–A07 and S04–S08.

- **MVC auth:** configure cookie authentication with secure HttpOnly/SameSite settings and server-side token storage or protected ticket; typed HttpClient DelegatingHandler attaches bearer. Keep JWT out of Razor markup, URLs and logs. Handle expiry and 401/403 centrally.
- **Controllers:** own AuthController, login/logout/forgot/reset/setup actions, agreed ViewModels, local return URL validation and antiforgery for mutations. Apply role policies to existing controllers; agree EndUserController/ProfileController annotations with Sai Varsha. Remove demo identity picker and userId query-based identity at cutover.
- **Views contract:** publish action names, routes, fields, validation and error model for S01. Use API tests or temporary local harness while markup is missing; do not overwrite teammate views. Wire final password flows after M08.
- **Client:** maintain IMdmsApiClient/MdmsApiClient and shared error/paging behavior; coordinate feature-specific additions via small PRs. Update shared layout identity/navigation without touching feature views unnecessarily.

**Acceptance:** Authenticated typed requests and role routing work; no direct DB access or raw HTTP in views; final auth UI smoke test after S01/M08.


### M07 | Audit writer and shared mutation conventions

**Blocked by:** M02, M04.

**Unblocks / output:** M08–M11; G3.

- **Audit service:** persist actor, action, resource ID/type, UTC timestamp, outcome and safe metadata for privileged create/edit/status/role/settings/import/bulk actions; include relevant login/security events without logging credentials or tokens.
- **Mutation conventions:** request DTO validation, consistent field errors, concurrency conflict handling, transactions for multi-record operations and soft deactivation. Define how success audit entries commit with writes and how failures are recorded without claiming success.
- **Read compatibility:** retain existing audit GETs and extend filters for actor/action/resource/outcome/date as required. Restrict audit access to Enterprise.

**Acceptance:** Representative successful and rejected mutations produce appropriate audit evidence; no sensitive payloads in logs.


### M08 | Provisioning, setup email and password reset

**Blocked by:** M03, M07; define provisioning interface before M09.

**Unblocks / output:** G3; M09 customer/admin creation; M05/M06 final auth flows.

- **Provisioning:** create unified `User` account via `UserManager<User>` with its single authoritative Identity role (`SingleRoleAssignmentService`) and zone atomically; no public signup. Enterprise creates zone administrators; Zone Admin creates customers. Use unique normalized email and initialize status history/preferences.
- **Email:** use .NET SMTP via secrets; provide documented development mail preview/test SMTP fallback if needed. **Project decision:** both React and Razor use secure, expiring, single-use account setup links (via ASP.NET Core Identity) rather than emailing plaintext, temporary, or reusable passwords—intentionally following the more secure .NET requirement (resolving the React brief §3.3 discrepancy).
- **Reset/setup:** generate purpose-bound, expiring, single-use tokens; verify account status, password policy and token consumption; invalidate on successful use and test replay/concurrent use. Generic check-email response for unknown/existing addresses; no raw tokens in application logs/tables. Encode links correctly for intended frontend origin.
- **Delivery:** handle SMTP failure after account transaction predictably, expose safe status and authorized retry/resend where needed; do not claim email sent on failure. Publish payloads and test both frontend link targets.

**Acceptance:** Provisioned user can set password and log in; forgot/reset works once; expired/used tokens fail; email delivery or simulation documented.


### M09 | Core management write APIs

**Blocked by:** M04, M07, M08 provisioning interface; full creation acceptance M08.

**Unblocks / output:** G3; A03/A04 and M11.

- **Zones:** Enterprise create zone + assign/provision admin, edit permitted fields including location/coordinates, activate/deactivate; return affected meter count before confirmation and recheck at write. Define cascade semantics explicitly; preserve historical records.
- **Customers/users:** Zone Admin creates customers only in own zone; edit and activate/deactivate permitted users. Enterprise edits/status-manages users and permitted administrator roles, never adds customers. Prevent invalid role/zone assignments and protect last privileged admin if applicable; coordinate Identity role/status updates.
- **Meters:** Zone Admin creates/edits/status-manages own-zone meters; Enterprise edits/status-manages existing meters. Validate unique meter number, exactly one eligible owner and zone, owner-zone match, installation fields and status. No hard deletes of historical data.
- **Lifecycle:** maintain UserStatusHistories on create/status changes, update deactivation timestamp and close/open intervals; enforce inactive account restrictions and exclude inactive meters from active counts. Decide effects of customer/zone deactivation before implementing cascades.
- **Contracts/tests:** release zones, users, meters separately with DTOs, status routes, confirmation counts, validation and concurrency responses. Test duplicate email/meter, cross-zone writes, invalid owner, forbidden Enterprise customer creation and persistence after reload.

**Acceptance:** All required CRUD/status operations persist with audit and scope; frontend owners have examples for every action.


### M10 | Profile, settings, alerts and notifications APIs

**Blocked by:** M04, M07; M08 Identity for password change.

**Unblocks / output:** G4; S05/S06/S08.

- **Profile:** own name/email/phone edits only; update unified `User` email/normalized email/username via `UserManager<User>` with uniqueness. Change password verifies current password and policy; invalidate sessions/tokens as appropriate. No role/zone/status escalation via profile.
- **Settings:** scoped zone thresholds, frequency/duration and notification defaults; Enterprise retention, policies, localization/timezone/currency and configured idle timeout value. Validate values and persist; optional idle timeout behavior is separate.
- **Notifications:** scoped paged list, latest items, unread count, mark one/all read and saved email/SMS preferences. Mark-all affects only current recipient; return updated count or refetch. Use seeded and permitted action-generated notifications, no automatic live alert generation.
- **Alerts:** scoped severity/status filters and permitted acknowledge/resolve transitions for Zone/Enterprise; persist and audit. End-user notification read state is distinct from operational alert status. SMS may be simulated; never claim actual delivery.

**Acceptance:** All shared writes persist and reload; wrong user/zone denied; notification counts consistent and preferences retained.


### M11 | CSV import/export and bulk operations

**Blocked by:** M09, M07, M08 for customer provisioning.

**Unblocks / output:** G5; A05.

- **Import:** customer and meter templates, upload preview without writes, row-level required columns/formats/duplicates/reference and owner-zone validation; scope to authenticated Zone Admin. Return normalized rows and errors, optional downloadable error report. Enforce file size/type limits.
- **Confirm:** revalidate server-side at confirmation (do not trust preview payload); choose documented all-or-nothing policy unless team approves valid-row import. Use transactions and shared CRUD/provisioning/audit services; handle duplicates arising after preview and email delivery status.
- **Export:** filtered meter CSV with same search/filter/sort/scope as table, not just visible page; protect formula injection and escape CSV correctly. Audit CSV is M13.
- **Bulk:** explicit selected meter IDs, server permission and status checks, per-record outcomes, no foreign IDs changed; document partial success behavior. Keep individual deactivation.

**Acceptance:** Preview has no writes; confirm persists only permitted valid records under chosen policy; filtered export and bulk outcomes verified.


### M12 | Analytics and map data

**Blocked by:** M02, M04; M09 lifecycle for final verification.

**Unblocks / output:** G6 data; A06/A07 and S04.

- **Consumption:** reuse AnalyticsReadService and report/dashboard queries. Verify pure grouping/summing logic for day 24 hourly, week 7 daily, month weeks 1–5, year 12 monthly; define timezone, week boundaries, empty buckets and missing hourly data. Avoid double counting daily/hourly readings; do not fabricate values.
- **Scope:** support End-user own meters, Zone own zone/meter, Enterprise comparisons; validate date range and scope IDs. Return chart labels/series and totals for dashboard, Meter Data and reports; preserve existing API-derived data.
- **Lifecycle:** selected-year active/deactivated donut based on created dates and effective status history, including reactivation; document exact year snapshot/interval semantics and verify known seed cases.
- **Map:** secured Enterprise zone summary with ID/name/lat/long, user and customer count as required by respective briefs, current-month consumption and critical alert count. Define critical count status and month boundary; no fixed marker values.

**Acceptance:** Known reading fixtures reconcile with totals and all buckets; map and lifecycle summaries reflect database changes and scope.


### M13 | Reports, bill PDF and audit exports

**Blocked by:** M04, M07, M12; existing bills/bill days.

**Unblocks / output:** G6 downloads; A06 and S07.

- **Reports:** zone consumption for selected date range/meters, meter-specific consumption/readings and Enterprise zone comparison. Reuse scoped report services; provide CSV/PDF formats required by unified scope; validate dates/IDs and reject unauthorized downloads.
- **Bill PDF:** render existing bill metadata and stored daily breakdown, not tariff calculation. Include title, billing period, generated timestamp, customer/meter context as appropriate, totals and readable multipage tables.
- **Audit exports:** filtered CSV and PDF using same scoped query and filters as table, not page only. Include safe actor/action/resource/outcome/time metadata; formula injection protection for CSV.
- **Download contract:** correct MIME type, safe filename/content-disposition, predictable errors; PDFs include report title, period, generated time and relevant zone/meter context. Test empty data, large tables, wrong scope and file integrity.

**Acceptance:** Files open correctly, match filtered API data and cannot be downloaded outside authorized scope.


### M14 | Final backend and cross-application acceptance

**Blocked by:** M01–M13; A08/S09 for full release.

**Unblocks / output:** G7.

- **Backend tests:** migration upgrade/fresh seed, auth and negative scope matrix, CRUD/constraints/concurrency, audit, token replay, CSV/bulk, reports and notification persistence. Run tests against isolated database; no destructive shared DB tests.
- **Integration:** verify all roles in both apps, same persisted records across clients, secure direct API access, no demo identities or JSON Server fallback. Diagnose API/client issues with feature owners; each fixes own code.
- **Handover:** update README with setup, migration, development accounts configuration, environment variables, SMTP/map setup, token policy, API examples and limitations. Review PRs, build/lint/test results, secret scan and requirements coverage.

**Acceptance:** All G7 checks pass or explicit unresolved blockers are reported; no claim of completion on mocked or untested features.


## 4. Detailed task cards — Aroma


### A01 | React administrative read migration and tables

**Blocked by:** M01 contracts; G1/G2 React for live integration.

**Unblocks / output:** A03–A07; admin read baseline.

- **Inventory:** inspect existing Enterprise/Zone services, types and pages; map JSON Server collections to actual OpenAPI routes. Replace string id with numeric domain IDs and remove feature demo identities. Use Manan’s shared client and session.
- **Reads:** migrate Enterprise dashboard, zones/details, meters, users, reports, alerts, audit and settings reads; Zone dashboard, meters/details, customers/details, reports, alerts and settings. Aroma owns these A01 read adapters; S06/S08 reuse them for later settings/alert write workflows rather than creating duplicates.
- **Tables:** use /paged endpoints, page/pageSize/sortBy/sortDir/search/filters/from/to as actual contracts specify. Remove full-collection joins and browser paging. Keep URL query state with useSearchParams; reset page on filter change; preserve refresh/back navigation and selection semantics.
- **UI:** reuse DataTable, MeterTable, status badges, cards and loading/empty/error states. Fix existing DataTable lint issue with minimal shared change coordinated with Manan; update COMPONENTS.md if public behavior changes.

**Acceptance:** Admin reads use .NET only, totals and filters match API, all owned pages render under correct roles.

**Open write integrations after the A01 read migration (do not use JSON Server for writes):**

| Feature | Missing backend API | Temporary React behavior | Follow-up owner/task |
|---|---|---|---|
| Enterprise settings | No `PATCH`/`PUT /api/enterprisesettings/{id}` contract or controller action | Keep the existing settings form and validation; its action validates only and explicitly says changes are not saved. | M10 (Manan, API); S06 (Sai Varsha, React settings integration). |
| Zone settings | No `PATCH`/`PUT /api/zonesettings/{id}` contract or controller action | Keep the existing settings form and validation; its action validates only and explicitly says changes are not saved. | M10 (Manan, API); S06 (Sai Varsha, React settings integration). |
| Enterprise and Zone alerts | No alert acknowledge/resolve write endpoint; only secured alert `GET` routes are currently contracted. | Keep the migrated alert lists read-only; do not show an action as applied or change status locally. | M10 (Manan, API); S08 (Sai Varsha, React alert actions), coordinated with A01. |
| Enterprise zones | No `POST`/`PATCH` zone create/edit/status API in the current contract. | Keep form validation and status confirmation previews; display that no zone is created or changed while write APIs are pending. | M09 (Manan, API); A03 (Aroma, Enterprise React workflows). |
| Zone meters | No `POST`/`PATCH` meter create/edit/status API in the current contract. | Keep form validation and status confirmation previews; display that no meter is created or changed while write APIs are pending. | M09 (Manan, API); A04 (Aroma, Zone React workflows). |

These are intentionally deferred from A01. They are not persistence implementations; do not add backend endpoints or simulate successful writes as part of the read-migration task.


### A02 | Razor administrative read verification and tables

**Blocked by:** G0 for baseline; G2 Razor/G1 for authenticated acceptance.

**Unblocks / output:** A03–A07 Razor.

- **Reuse:** inspect EnterpriseController/ZoneController, ViewModels, typed client, ApiQueryBuilder, _DataTable/_AsyncTableRegion and mdms-data-table.js. Existing pages are GET-backed; avoid rebuilding them.
- **Identity:** replace feature-level demo IDs with authenticated context; preserve role navigation and scope. Verify all 9 Enterprise and 8 Zone pages, including detail routes; coordinate settings/alerts with Sai Varsha.
- **Tables:** verify server-side search/filter/sort/paging, URL state where practical, scoped counts, validation and empty/error states. Add only missing query parameters and typed client methods with Manan coordination.

**Acceptance:** Existing Razor admin reads remain functional after JWT cutover; no raw HTTP in views or client-side full dataset paging.


### A03 | Enterprise management workflows — both frontends

**Blocked by:** A01/A02 per frontend; M09 zone/user/meter contracts and M08 for creation.

**Unblocks / output:** Core Enterprise acceptance.

- **Zones:** add/edit forms, administrator assignment/provisioning, coordinates where required, status changes and confirmation showing affected meter count. Display safe email/setup status; refresh zone list/details and dashboard counts.
- **Users and meters:** edit/status actions, permitted role/admin management, meter owner/zone rules. Do not expose Add Customer for Enterprise. Use server-provided validation and restrict actions by role.
- **React:** reuse existing modal/form components and typed services; disable pending submit, show field errors/toasts, refetch affected data and preserve table state.
- **Razor:** MVC POST actions with antiforgery, typed API client and ViewModels; map server errors to fields, use redirect/refetch and toast feedback. Avoid writes directly from views.

**Acceptance:** Create/edit/status operations persist and reflect in both clients; forbidden actions absent and rejected by API.


### A04 | Zone customer and meter management — both frontends

**Blocked by:** A01/A02; M09 customer/meter endpoints, M08 provisioning.

**Unblocks / output:** Core Zone acceptance; A05.

- **Customers:** add/edit/status forms, fixed assigned zone, unique email validation, setup email status, customer details and associated meters. Confirm deactivation and show server-defined impact.
- **Meters:** add/edit/status forms with owner selection restricted to eligible own-zone customers, unique meter number, required fields and confirmation. Preserve single-item deactivation alongside bulk.
- **Both clients:** use existing shared form/modal/confirm components, pending submit state, field errors, toast and refetch. Razor uses typed client/antiforgery; React uses shared Axios services. Never rely on hidden fields for authorization.

**Acceptance:** Zone Admin can manage own customers/meters only; persisted data and table counts update without manual refresh.


### A05 | CSV import, filtered export and bulk UI — both frontends

**Blocked by:** A04; M11/G5.

**Unblocks / output:** Operational admin acceptance.

- **Import:** customer and meter dialogs with template download, file selection, preview table, row errors and explicit confirm; show documented all-or-nothing or valid-row policy. No automatic commit on upload. Display import results and refresh lists.
- **Export:** download meter CSV with current filters/search/sort and authenticated request; handle file/error responses and safe filenames. Do not export only current page.
- **Bulk:** use DataTable selection/check boxes; show selected count, confirmation, per-record success/failure, clear successful selection and refresh. Preserve single status actions.
- **Razor:** multipart MVC upload with antiforgery and typed client forwarding; React uses FormData via shared client. Test invalid file, duplicate row, cancel, stale preview and partial bulk failure.

**Acceptance:** Both clients complete preview-confirm-export-bulk flow against actual API and display actionable errors.


### A06 | Administrative reports, charts and audit — both frontends

**Blocked by:** A01/A02; M12/M13/G6.

**Unblocks / output:** Report/audit acceptance.

- **Reports:** Zone date range/meter selection, meter-specific reports and Enterprise zone comparison; load API-derived chart series and totals. Wire CSV/PDF download controls, preserve selected filters and show errors.
- **Charts:** update Zone/Enterprise dashboard and report day/week/month/year controls to actual API aggregates; selected-year active/deactivated donut uses lifecycle endpoint. Do not recalculate from full raw collections or hardcode series.
- **Audit:** Enterprise audit table with actor/action/resource/outcome/date filters, sorting/paging and CSV/PDF exports of current filtered scope. Ensure generated files match table filters, not visible page only.
- **UI:** reuse ChartCard/Recharts and Razor Chart.js helpers; loading/empty/error states, accessible legends, responsive layout.

**Acceptance:** Charts reconcile with API, report filters change results, audit and report downloads open and match selected scope.


### A07 | Enterprise map — both frontends

**Blocked by:** M02 coordinates, M12 map contract; map key availability.

**Unblocks / output:** Map acceptance.

- **React:** Google Maps required; configure restricted browser key via environment, red marker for every zone, hover/click details with user count, monthly consumption and critical alerts. No hardcoded marker data.
- **Razor:** Google Maps with Leaflet/OpenStreetMap fallback as permitted by Razor brief; use same secured summary data and customer count. Keep provider attribution and configuration outside committed secrets.
- **Behavior:** fit region/markers, handle loading, missing coordinates/key and API failure; document limitations. A fallback does not automatically satisfy React Google Maps requirement.

**Acceptance:** Markers and details reflect real API data in both clients; provider/key setup documented.


### A08 | Administrative acceptance and cleanup

**Blocked by:** A01–A07; G2–G6.

**Unblocks / output:** G7 with M14/S09.

- **Verify:** all Enterprise and Zone owned pages, forms, CRUD, filters, exports, charts, map, role restrictions and responsive themes. Test both clients against same DB and check persisted changes.
- **Cleanup:** remove owned JSON Server dependencies and demo IDs; coordinate final runtime retirement with Manan/Sai Varsha after all feature services migrated. Run build/lint and fix task-related failures; report unrelated warnings.
- **Handoff:** document changed routes/services and verification evidence; review PRs and flag remaining API or UI blockers.

**Acceptance:** Owned modules pass real API acceptance; no unfinished mock workflows represented as complete.


## 5. Detailed task cards — Sai Varsha


### S01 | Razor Phase 1 authentication and utility views

**Blocked by:** G0 or existing Phase 1 baseline; M06 view contracts for Phase 2 wiring.

**Unblocks / output:** Missing UI for M06 final acceptance.

- **Auth markup:** Login with email/password/show-hide/remember-me/Forgot link; Forgot Password email form; Check Email with resend/back; Reset Password with token route, rules and matching confirmation; Password Updated confirmation. Use shared form partials and agreed ViewModels/actions.
- **Utility:** 404, Access Denied, Maintenance; retain existing 500 and verify loading/skeleton, empty/error states. Configure status-code route behavior in coordination with Manan if shared startup changes are needed.
- **Phase boundary:** on Phase 1 baseline, prototype validation/navigation only; no real email or writes. On Phase 2 integration, bind to Manan’s AuthController and remove temporary role links; do not implement competing auth logic.

**Acceptance:** All missing views render and validate; routes work; final real auth flow verified jointly with M06.


### S02 | Razor Phase 1 End-user module

**Blocked by:** Existing GETs; G0 baseline.

**Unblocks / output:** S04/S07; mandatory Phase 1 completion.

- **Dashboard:** welcome/name/date/zone, last sync/source meter, consumption, current bill/due date, outstanding balance, last payment, Day/Week/Month/Year chart and quick-action navigation. Add missing GetEndUserDashboardAsync for existing /api/dashboards/end-user via coordinated client addition.
- **Bills & Payments:** latest-first bill history with month, amount, due date, status and View/Pay navigation; paged/filterable using existing bills API. Payment remains display/navigation only.
- **Bill Details:** billing month/total/due date/status and daily date/reading/consumption/cost table from existing details API; working print layout. PDF/Pay Now may be inactive in Phase 1.
- **Meter Data:** date range and Day/Week/Month controls, current vs previous period chart, legend, readings table date/reading/difference/notes using analytics and meterreadings APIs.
- **Alerts & Notifications:** seeded bill/payment/consumption/maintenance items, unread styling and All/Unread filters via existing notifications API.
- **Structure:** EndUserController, typed ViewModels, views, shared partials and correct sidebar links/active state; coordinate RoleNavigationCatalog edits with Manan. Use existing GET APIs; no new backend needed.

**Acceptance:** Five pages are navigable, responsive and GET-backed; no payments or writes in Phase 1 baseline.


### S03 | Razor Phase 1 profile completion

**Blocked by:** G0 baseline; existing profile/preferences GETs.

**Unblocks / output:** S05.

- **Profile:** replace placeholder identity card with Profile tab (name/email/phone), Security tab (current/new/confirm password) and Notifications tab (email/SMS toggles). Use shared tabs/forms and load existing preference values.
- **Behavior:** local validation and preview only on Phase 1 baseline; no persistence until Phase 2. Ensure all roles reach same shared profile screen and layout is consistent.

**Acceptance:** Three tabs render with correct GET data and validation; ready for real writes in S05.


### S04 | End-user Phase 2 read migration — both frontends

**Blocked by:** S02 for Razor; G1/G2 per frontend; M12 for final chart verification.

**Unblocks / output:** S07/S08; End-user read acceptance.

- **React:** migrate endUserService and related feature types from JSON Server to .NET; remove DEMO_USER_ID/ROLE_DEMO_USER_ID and string IDs; use authenticated identity and shared Axios client. Use dashboard, bills, bill details, readings, analytics and notifications APIs.
- **Razor:** replace prototype identity with authenticated user, use typed client and role authorization agreed with Manan. Verify direct detail routes cannot expose other customers.
- **Tables/charts:** server-side filters/search/sort/paging and React URL state; API-derived day/week/month/year series and previous/current period comparison. Handle missing readings, loading and empty/error states; preserve existing UI.

**Acceptance:** All End-user reads in both clients use secured API and own customer data only.


### S05 | Profile and password change — both frontends

**Blocked by:** S03 for Razor; G2 and M10/G4.

**Unblocks / output:** Shared profile acceptance.

- **Profile:** bind editable name/email/phone to own-profile API; show field errors including duplicate email, pending state and success feedback. Refresh displayed identity after save using shared session mechanism.
- **Security:** current/new/confirm password form, verify policy and current password via API; handle session invalidation according to Manan’s contract. Never log passwords.
- **Preferences:** load/save email and SMS toggles, reload to verify persistence; show simulated SMS limitation if relevant. Reuse shared UI and typed services/MVC antiforgery.

**Acceptance:** All three roles can update permitted own fields and preferences; password change works and invalid current password is rejected.


### S06 | Zone and Enterprise settings — both frontends

**Blocked by:** G2; M10/G4.

**Unblocks / output:** Settings acceptance.

- **Zone:** load and save alert thresholds, abnormal reading frequency, inactive duration and notification defaults for assigned zone. Validate numeric ranges and required fields.
- **Enterprise:** load/save retention, audit retention, idle timeout value, timezone, language, currency and notification defaults as supported by existing forms and API. Optional idle logout/i18n behavior is not core.
- **Integration:** use feature-specific typed services/client methods, pending/validation/toast states and refetch; Razor antiforgery. Coordinate existing settings read adapters with Aroma to avoid duplicate work.

**Acceptance:** Settings persist after refresh and wrong-role/foreign-zone writes fail.


### S07 | Bill PDF and print — both frontends

**Blocked by:** S04; M13/G6.

**Unblocks / output:** End-user document acceptance.

- **PDF:** wire bill details Download PDF to authenticated file endpoint, handle content type, filename, pending/error state and unauthorized response. Use stored bill data only.
- **Print:** verify browser print layout and readable daily breakdown; preserve existing bill history and status. Do not implement tariff generation or payment processing.

**Acceptance:** Own bill PDF opens and matches details; print works; foreign bill access rejected.


### S08 | Notifications and alerts — both frontends

**Blocked by:** G2; M10/G4; S04 for End-user.

**Unblocks / output:** Shared notification/alert acceptance.

- **Header:** replace static bell count/latest items and sidebar badges with real scoped API data. Implement mark one/all read, refresh count and list after mutation; coordinate shared layout edits with Manan.
- **End-user:** All/Unread filters, unread styling, paged notifications and persisted read state. Keep notification preferences in S05.
- **Admin alerts:** Zone/Enterprise severity/status filters, permitted acknowledge/resolve operations, scoped table paging and feedback. Distinguish alert status from personal notification read state. Coordinate alert read services with Aroma.
- **Verification:** read state survives reload, counts update across header/list, wrong recipient/zone denied; no automatic alert generation or actual SMS claim.

**Acceptance:** All roles have working notification header and assigned alerts pages, with persisted state and correct scope.


### S09 | Assigned feature acceptance and handoff

**Blocked by:** S01–S08.

**Unblocks / output:** G7 with M14/A08.

- **Verify:** missing Razor Phase 1 pages, all End-user views, profile/settings, notifications/alerts, PDF/print, responsive themes and utility routes. Test both clients with real accounts and data.
- **Cleanup:** remove owned demo IDs/JSON Server services and temporary scaffolds; run builds/lint and fix owned failures. Document remaining blockers and hand off shared-file changes to Manan.

**Acceptance:** Assigned features pass acceptance; no hidden mock or missing mandatory page remains.

## 6. API handoff reference and ownership rules

The following are existing route families from audit section 6, not a promise of final new endpoint names. Manan must publish actual OpenAPI and DTOs. The Phase 2 PDF endpoint patterns are illustrative; prefer extending existing routes rather than duplicating customer/user services.

| Existing API family | Required extension / consumers |
|---|---|
| /api/zones, /paged, /{id}/details | M09 writes, M12 map; Aroma |
| /api/users, /paged, /zone/{zoneId}, /{id}/notification-preferences | M09 users, M10 profile/preferences, M11 import; Aroma/Sai Varsha |
| /api/meters, /paged, /zone/{zoneId}, /user/{userId} | M09 writes, M11 CSV/bulk; Aroma |
| /api/meterreadings/paged, /meter/{meterId} | M04 scope, M12 analytics; both feature owners |
| /api/bills/paged, /{id}/details, /api/billdays | M13 bill PDF; Sai Varsha |
| /api/alerts/paged, /zone/{zoneId} | M10 status; Sai Varsha |
| /api/notifications/paged, /user/{userId} | M10 unread/read-all; Sai Varsha |
| /api/auditlogs/paged | M07 audit, M13 exports; Aroma |
| /api/zonesettings, /api/enterprisesettings | M10 writes; Sai Varsha |
| /api/dashboards/enterprise, /zone, /end-user | M04 scope, M12 map/analytics; both |
| /api/analytics/consumption, /user-status | M12 buckets/lifecycle; both |
| /api/reports/zone-usage, /zone-comparison | M13 report downloads; Aroma |

**Every new contract handoff:** HTTP method/path, permitted roles and scope, request/response DTOs, numeric IDs, query parameters/defaults, validation and error examples, status codes, file content type if applicable, test account/setup, sample request, implementation status and PR/commit reference. Do not mark an endpoint ready before positive and negative tests pass.

## 7. Git, AI-agent workflow and integration discipline

- Use focused task branches, e.g. feature/backend-identity, feature/backend-auth, feature/react-auth-foundation, feature/razor-enduser, feature/admin-crud. Branch from latest compatible base; dependent branches must include prerequisite commits. Do not create independent branches from stale main for sequential migrations.
- Tonight, commit and push tested work incrementally; open PRs for review when teammates return. Do not bypass required review merely because teammates are offline. Use an integration branch for dependent security cutover and keep main runnable.
- Each developer owns their feature files. Manan exclusively owns backend migrations and shared auth/client infrastructure; coordinate shared Razor client/interface, RoleNavigationCatalog, React routes, DataTable and COMPONENTS.md changes. Avoid overlapping broad formatting/refactoring.
- Before each agent task: give task ID, this plan, relevant requirement sections and actual repo paths. Ask agent to inspect only necessary files, implement within scope, preserve existing contracts, run relevant checks and report changed files, verification and blockers. Do not ask one agent to implement the entire plan in a single run.
- At each PR: include task IDs, dependency gate, implementation summary, test evidence, migration/config changes and known limitations. Review diffs for scope, security, secrets, duplicate logic and shared-file conflicts. Rebase/merge latest compatible base before final review.
- Use separate local databases and configured secrets; no shared destructive migrations or test imports. Keep .env.example and configuration examples without real credentials. Update README and shared component contracts when changed.
- At handoff, mark task Not started / In progress / Blocked / Ready for integration / Verified. Record blocker ID, missing artifact, owner and next available task. Ready for integration is not final acceptance.

## 8. Final acceptance checklist (G7)

- [ ] Both apps build and run from documented setup; PostgreSQL migrations upgrade existing data and fresh seed works; no active JSON Server dependency.
- [ ] All three roles log in, refresh, logout, land correctly and cannot open wrong-role routes; expired/invalid tokens rejected; inactive accounts blocked even with existing JWT.
- [ ] Cross-zone and cross-customer direct API requests, counts, exports and writes denied; no client-provided identity trusted.
- [ ] Provision zone admin/customer, deliver secure setup-link email (or documented simulation) with no passwords emailed, forgot/reset once, and reject expired/replayed links in both frontends.
- [ ] Zone/customer/meter/user create/edit/status operations obey roles, uniqueness, owner-zone consistency, confirmation counts and audit/history persistence.
- [ ] Every required table uses API search/filter/sort/paging; React URL state survives refresh; Razor URL state where practical.
- [ ] CSV preview/errors/confirm, filtered export and bulk outcomes work; no unauthorized rows or formula injection.
- [ ] Zone/meter/Enterprise reports, audit CSV/PDF, bill PDF and print work; files match selected data and scope.
- [ ] Day/week/month/year charts and selected-year lifecycle donut derive from readings/history; map markers show real counts/consumption/alerts; provider requirements met.
- [ ] Profile/password/settings/preferences persist; notification unread counts, read-all and alert status/filter behavior work across both clients.
- [ ] All remaining Razor Phase 1 pages and utility states complete; no payment/tariff/live ingestion/automatic alert functionality added.
- [ ] Builds, lint, backend tests and manual cross-app verification recorded; README, API contracts and PR history complete; no secrets or temporary harnesses committed.

## 9. Decisions, limitations and optional scope

- **Account provisioning email decision (Resolved):** React brief §3.3 asks for a credentials email with a password, whereas the .NET/Razor brief (§05) requires a secure setup link without reusable passwords. **Project-level decision:** both React and Razor follow the more secure .NET requirement—administrators create accounts in their authorized scope, the shared backend generates an expiring, single-use ASP.NET Core Identity setup token, and the user receives a setup link to set their own password. No plaintext, temporary, or reusable passwords are sent via email. Future agents must follow this decision (implemented in M08 and frontend auth tasks) rather than flagging it as an unresolved blocker.
- **Identity (Resolved — M02):** unified ASP.NET Core Identity model (`User : IdentityUser<int>` mapped to `Users` with `UserId` PK and integer Identity roles) is the implemented architecture; no parallel password store or separate auth profile table.
- **Authentication, JWT & Logout (Resolved — M03):** `POST /api/auth/login`, `GET /api/auth/me`, and `POST /api/auth/logout` are implemented and verified. Login returns generic `401` (`invalid_credentials`) for both unknown emails and wrong passwords to prevent account enumeration (resolving React brief §3.1 vs. security trade-off), enforces Identity lockout (5 attempts / 15 min) and per-IP rate limiting (`429`), and checks `Status == "Active"` after credential verification. Stateless HS256 JWTs (60-minute default lifetime, 30-second clock skew, no refresh tokens or server-side blacklist) are discarded client-side on logout, while `/api/auth/me` (and M04 endpoints) re-validate current database `Status` and authoritative Identity role on every call.
- **Authorization & Resource Scoping (Resolved — M04):** Default-deny `FallbackPolicy`, `MdmsPolicies`, per-request DB-backed `CurrentUserService` (`ICurrentUserService`) inside `OnTokenValidated`, and query-level zone/owner scoping across all 57 business `GET` endpoints are implemented and verified. Foreign explicit scope parameters (`zoneId`, `userId`, `scope`) return `403 Forbidden`; out-of-scope resource IDs return `404 Not Found` to conceal existence. Unblocks `M05` (React auth client), `M06` (Razor auth client), and `G1`.
- **Deactivation/roles:** agree zone/customer cascade behavior, affected meter count meaning, permitted role transitions and last-admin safeguards before M09. Existing brief requires confirmation and rules but does not fully specify cascades.
- **CSV:** proposed all-or-nothing import and per-record bulk outcomes; document policy before UI integration. Confirm with team if valid-row import is preferred.
- **Tokens and analytics:** decide browser token persistence, expiry/invalidation, timezone/week boundaries, lifecycle year semantics and missing hourly data treatment in contracts. No raw secrets or fabricated data.
- **Map:** trainer-provided Google Maps key is external dependency; Razor fallback permitted, React Google Maps still required. Restrict browser keys by origin/API; environment variable alone does not make browser key secret.
- **Optional only after core:** idle logout/session-expired behavior, i18n, per-user theme/language persistence, Enterprise heatmap. Assign explicitly if capacity remains. No tariff billing, payment processing, live ingestion, automatic alerts, RabbitMQ, Worker Service, SignalR or deployment expansion.
- **Verification limitation:** No live repository audit or runtime tests were performed while authoring this plan; verify current state before implementation.

## 10. Source basis

- MDMS_CURRENT_STATE_AUDIT.md — sections 2–16, especially architecture, entity/API inventory, Razor gaps, React migration and build risks.
- MDMS_DOTNET_PHASE_1_REQUIREMENTS.md — sections 5–7 and shared engineering rules.
- PHASE_2_REQUIREMENTS.md — React core requirements §§3.1–3.12, optional §3.13, data/security §§4–5, evaluation §8.
- MDMS_Phase_2_Project.pdf — Razor/backend Phase 2 brief, pp. 2–13 and 15 (Identity, security, CRUD, tables, reports, maps, notifications, persistence and Git).
- AGENTS.md, COMPONENTS.md, DESIGN_SYSTEM.md and existing Phase 1/Phase 2 team plans — conventions and reuse context; latest ownership and dependency sequence in this document supersede older assignments.
