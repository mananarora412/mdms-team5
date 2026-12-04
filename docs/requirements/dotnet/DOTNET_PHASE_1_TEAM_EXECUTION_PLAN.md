# MDMS .NET Phase 1 — Team Execution Plan

**Foundation, Navigation & Read-only Data Integration | 2–3 December 2026**

**Delivery:** 3 December evening. Demo-ready before the afternoon walkthrough. Internal effort target: 60% today, 40% tomorrow.

## 1. Objective and scope

Deliver all three role previews and 22 required role page/module entries with realistic PostgreSQL data. Use a backend-first foundation, then complete read APIs with Manan and Aroma while Sai Varsha builds independent Razor screens. Transition to role-specific frontend work as API groups become ready. The .NET Phase 1 brief and setup guide are the scope authority; React Phase 2 follows this release.

- Use ASP.NET Core MVC, Razor Views, Bootstrap, JavaScript, Chart.js, ASP.NET Core Web API, EF Core with PostgreSQL (Npgsql). All three applications must run independently. MVC reads business data exclusively via typed HTTP clients.
- Build navigation, shared components, working theme, forms with client/server validation, charts, tables, loading/empty/error states and retry. Bill Print must work.
- Temporary role switching is a development preview, not authentication. All business actions remain read-only. Later-phase buttons may be disabled or clearly labelled previews; never pretend a payment, email or update occurred.
- Exclude real authentication, sessions, authorization, email, password reset tokens, CRUD persistence, maps, CSV, PDF download, tariff calculation, payments, live ingestion, automatic alerts, RabbitMQ, SignalR and Docker deployment.
- Reuse React/Lovable design as a visual reference, not its runtime components. Preserve the existing React application inside the monorepo.

## 2. Team ownership

| Owner | Primary deliverables | Additional deliverables |
|---|---|---|
| Manan | Repository, backend architecture, database, seed, dashboard/analytics/report APIs | All Enterprise pages, shared table/chart patterns, technical release |
| Aroma | Core domain read APIs, MVC foundation, typed HTTP clients, shared components | Zone Admin and MVC integration |
| Sai Varsha | Authentication/utility screens, End-user, shared profile | Seed/API verification, bill Print, cross-role UI verification and README |

Each owner implements their pages end to end: MVC controller, typed client methods, ViewModel, Razor markup, interactions and verification. Manan owns schema and backend contracts; Aroma owns shared MVC files; Sai Varsha consolidates documentation with verified setup instructions from both. Coordinate changes to shared files. Everyone reviews PRs and understands the entire request path. Rotate roles in later phases as agreed.

## 3. Stage 0 — Monorepo and project setup

**Lead: Manan | Contributors: all | First 30–45 minutes (target)**

### 3.1 Confirm the working arrangement

- **Use the existing MDMS GitHub repository.** Preserve its history, React implementation and existing branches; do not create a separate .NET repository.
- **Use PostgreSQL (Npgsql)** with EF Core, aligning with the .NET brief and setup guide, while keeping the monorepo folder layout (`backend/`, `frontend-react/`, `frontend-razor/`).
- Agree on a compatible .NET SDK, local PostgreSQL availability, distinct application ports and the actual demo time. Let the coding agent inspect the repository and recommend compatible versions, configuration and implementation details.
- Confirm the React Phase 2 deadline separately; this plan prioritizes .NET Phase 1.

### 3.2 Restructure the existing repository (Manan)

- **Protect the baseline:** verify current main builds, ensure outstanding teammate changes are accounted for, and create a baseline tag before moving files.
- Create a short-lived monorepo setup branch. Move the existing React application into `frontend-react/`, preserving source, assets, package files, configuration, scripts and relevant documentation. Fix paths and verify the existing React application still runs against its current data source.
- Establish `backend/` for the shared ASP.NET Core API and required Domain, Application and Infrastructure projects. Establish `frontend-razor/` for the independently runnable ASP.NET Core MVC application.
- Preserve relevant React-specific agent instructions within its folder; add root-level instructions explaining the monorepo boundaries. Keep common requirements and execution plans discoverable. Update ignore rules and root README for all three applications.
- **Merge the minimal scaffold early**, after review and build checks. Everyone synchronizes from the updated main before starting feature branches. Avoid concurrent file moves or merging old paths blindly.

### 3.3 Target repository structure

```text
MDMS/                         Existing GitHub repository
  backend/                    Shared API and layered backend projects
  frontend-react/             Existing React application
  frontend-razor/             ASP.NET Core MVC / Razor Views
  docs/                       Shared requirements and execution plans
  README.md                   Setup and run instructions
  .gitignore
```

- **Manan:** owns repository restructuring, backend project setup and database foundation.
- **Aroma:** verifies the existing SQL Server backend and adapts core read APIs; transitions to MVC foundation as soon as those APIs are ready.
- **Sai Varsha:** prepares account/utility screen requirements and visual references, then begins independent views after the scaffold merges.

**Exit gate:** all members can access the same repository; React remains runnable; backend and Razor project scaffolds build independently; application boundaries and local run instructions are agreed.

## 4. Common architecture and coordination

- **One backend, one PostgreSQL database, two frontends.** React, Razor and API run independently on distinct configurable ports. Razor accesses business data through typed HTTP clients; React will migrate to the same API in Phase 2. Do not migrate React's data layer during this Phase 1 task.
- Retain the brief's layered backend responsibilities: Domain (entities/rules), Application (use cases/contracts), Infrastructure (EF Core/data access/migrations), API (HTTP endpoints). MVC must not access the database directly. Use async operations, typed DTOs and ViewModels.
- **Publish API contracts incrementally:** agreed routes, sample responses, filters, demo identities and error behavior. Feature owners should be able to build against these contracts before every endpoint is complete.
- **Keep Phase 1 read-only.** Preview role selection and form validation are not real authentication or authorization. Use only development data; do not expose the preview API publicly.
- **Leave implementation choices to the coding agent:** exact package versions, commands, ports, class/file names, query implementation, component internals and DTO shapes should be chosen after inspecting the actual code and requirements. Record decisions that affect teammates before merging.

## 5. Manan — Ordered implementation tasks

### M1. Import and adapt existing backend

**Branch:** `feature/backend-foundation`.

- **Reuse Aroma’s existing API code** from src.zip: entities, relationships, SQL Server configuration, read queries and seed logic. Do not overwrite the existing React application with the starter files in the archive.
- Adapt the existing single-project API to the required layered architecture. Keep controllers thin and preserve valid relationships, uniqueness and business rules.
- Review the existing schema against the brief. Fill gaps in notification preferences, reading notes/source and historical user status data needed by the year selector.
- The archive contains basic read endpoints but lacks complete dashboard/report coverage, migrations and sufficient meter reading history. Verify these gaps against the actual code before implementing.

### M2. PostgreSQL, EF Core and migrations

- **Get the database and API running locally** using compatible PostgreSQL (Npgsql) and EF Core configuration. Keep credentials outside source control.
- Establish reproducible migrations and a repeatable development seed process. Retain useful existing SQL scripts where appropriate without creating competing schema sources.
- Manan owns schema and migrations. Publish verified setup instructions for teammates; each developer uses a local development database.
- Verify one complete database-backed list/detail API and share the contract with Aroma. Merge the foundation early rather than waiting for every read endpoint.

### M3. Repeatable seed and validation

Implement a repeatable development-only seed process. Ensure repeatable seeding and stable demo identities. Do not silently overwrite existing data; document safe local reset.

| Entity | Minimum / target |
|---|---|
| Zones | 4 minimum |
| Zone admins | One assigned per zone |
| Customers | 12 per zone; 48 total minimum |
| Enterprise admin | One demo identity |
| Meters | Valid owner/zone; some customers own multiple; reuse 60 target |
| Bills | 12 months/customer; 576 minimum; Paid/Pending/Overdue |
| BillDays | Daily breakdown with coherent costs and consumption |
| MeterReadings | Daily every month for at least one customer; hourly at least one day |
| Alerts / notifications / audit | 20 / 15 / 30 minimum |
| Settings/preferences | Each zone, enterprise, preview identities |

Prefer reading coverage across all zones and demo meters, including comparison periods. Seed alert severity/status, unread/read, payment dates and audit filters. Verify counts, unique keys, no orphans, matching owner-zone, assigned admin role/zone, bill-day sums and chart totals. Record known values and demo IDs. Merge foundation after one database-backed list/detail endpoint works; send URL, IDs and sample responses to Aroma.

### M4. Phase 1 read APIs — architecture, dashboards and analytics

**Branch:** `feature/backend-phase1-reads` (small PRs by group).

**Aroma owns implementation of groups 1–3 below; Manan owns groups 4–6, shared query conventions and final backend review.** Publish contracts early and merge groups independently.

1. Zones, customers/users and meters: joins/projections for owner/admin names and counts; scoped preview queries, search/filter/sort/paging; verify two zones and multi-meter customer.
2. Bills, BillDays and readings: latest-first bills, status/date filters, ownership context, differences and notes. Hand contracts to Sai Varsha immediately.
3. Alerts, notifications, audit, settings and preferences: all display fields and filters; hand off as soon as each group works.
4. Dashboard summaries: End-user current usage, current bill/due, outstanding, last payment, last sync/source meter; Zone active meters, current-vs-average usage, pending alerts; Enterprise zones/meters, critical alerts, zone averages and recent critical list.
5. Chart/report series: required periods, current/previous comparison, zone report filters, grouped enterprise comparisons and year status summary. Document date conventions and historical limitations; no Phase 2 analytics engine.
6. Verify paging, sorting, filters, missing IDs, invalid dates, empty results and safe errors. Publish sample requests and responses. Merge usable groups early. All needed endpoints must return typed data from SQL Server; no writes.

### M5. All Enterprise pages

**Branch:** `feature/mvc-enterprise`. Start after API handoff; reuse shared MVC components.

- **Dashboard:** total zones/meters/critical alerts; average consumption per zone bar chart; recent critical alerts linking to Alerts. Reconcile totals.
- **Zone Management:** ID, name, admin, meter count, status; search/filter/paging; View/Edit/Activate/Deactivate; Add Zone form with name, admin, location, pincode, description; validation only.
- **Zone Details:** summary cards, meters/users tabs, scoped lists, not-found/back navigation.
- **Meter Management:** shared meter table plus zone column/filter and consumption-by-zone chart. Coordinate table contract with Aroma; edit/status actions preview only.
- **User & Role Management:** Admins/Consumers tabs; ID, name, email, role, zone, status; active/deactivated donut with year selector. No Add Customer.
- **Reports & Analytics:** grouped zone comparison bar chart and period filter. API-backed series; no export.
- **Alerts:** all zones, zone column, severity/status and zone filters; correct badge and date formatting; paging and empty state.
- **Audit Logs:** ID, timestamp, user, action, resource, status; user/status/date filters and pagination. Read-only; no export.
- **Settings & Configuration:** data retention, auto-logout policy, audit retention, timezone, language, currency and notification defaults. Read API values; validate preview form, no persistence.
- **Acceptance:** all nine Enterprise entries integrated and verified by Manan. Own Enterprise navigation and fixes; coordinate shared component changes with Aroma. Provide reusable table and chart patterns for both role owners.

### M6. Technical release

Run clean migration/seed, build and independent application startup; review contracts, architecture and integration. Confirm no secrets or business writes. Tag verified release after acceptance. Prepare architecture and database explanation for demo.

## 6. Aroma — Ordered implementation tasks

### A0. Core domain read APIs

**Branch:** `feature/backend-core-reads` | Start after backend scaffold and agreed contracts.

- **Adapt existing APIs** for zones, users/customers, meters, readings, bills, bill days, alerts, notifications, audit logs, settings and profile/preferences (M4 groups 1–3).
- Follow Manan’s layered architecture and query conventions; verify list/detail fields, demo scope, filters, paging and error behavior. Coordinate schema changes with Manan, who owns migrations and seed.
- Publish working sample responses to all page owners and merge each coherent group early. Transition to MVC foundation once core groups are ready; do not wait for dashboard/report completion.

### A1. MVC foundation and typed HTTP infrastructure

**Branch:** `feature/mvc-foundation` | Start after core API handoff; prepare MVC contracts during backend work.

- Establish the MVC project structure, routing, error handling and configurable API connection. Keep MVC independent of database access.
- **Build one reference page** consuming a real API through a typed HTTP client, with a ViewModel and clear empty/error handling. Share the pattern with both teammates.
- Establish temporary role preview navigation, demo identity selection and shared profile links. Use the existing React/Lovable design as the visual reference, with Bootstrap and Chart.js as required by the brief.
- **Merge the minimal shell and client pattern early.** Feature owners implement their own client methods and pages using the agreed conventions.

### A2. Shared layout and reusable components

- **Application shell:** header, role-specific sidebar, active navigation, responsive collapse, theme toggle, static notification count, language preview and profile menu.
- **Reusable UI:** stat cards, data tables, status badges, chart cards and time-range controls, page headers, modals, confirmation dialogs, form fields, tabs, pagination, loaders, skeletons, empty/error states and toast feedback.
- Ensure visible forms support client/server validation, accessible labels and honest preview feedback without persistence. Verify light/dark themes, responsive behavior and chart controls.
- Document shared component usage and ownership. Let the coding agent choose appropriate Razor partials, helpers or View Components rather than prescribing internals.

### A3. Zone Admin pages

**Branch:** `feature/mvc-zone` | Use fixed development zone; no selector or cross-zone comparison.

- **Dashboard:** three StatCards (active meters, average usage comparing this month with average, pending alerts); Week/Month consumption chart. Add Meter and Generate Report navigate to corresponding flow. Verify API totals for selected zone.
- **Meter Management:** meter ID, owner, status, last reading; no zone column. Search/status filter/pagination; View Details, Edit, Activate/Deactivate and validated Add Meter form. Owner lookup only shows customers in selected zone. Use shared table model reusable by Enterprise. Actions preview only.
- **Meter Details:** meter ID, owner, address, status, installed date, tariff category, last reading; usage chart and recent readings. Preserve selected zone on detail links; show not-found/empty/error state.
- **User Management:** customer ID, name, email, phone, meter count, status; search and row actions. View opens customer details with associated meters. Add/edit form previews where relevant; no writes. Keep customer and meter modules distinct.
- **Reports & Analytics:** energy trend line chart, date range, meter filter and summary table. Generate Report opens labelled preview flow; no CSV/PDF. Validate date range and reconcile totals.
- **Alerts:** zone-only table, severity/status filters, correct badges and empty state.
- **Settings:** high/low consumption, abnormal reading frequency, inactive-meter duration and notification channel toggles. Read existing settings from API; validate values without saving.

**Acceptance:** all seven modules reachable, use real API data, scope to selected zone, reuse shared components, validate forms and preserve filters. Test at least one multi-meter customer and one meter detail. No cross-zone selector or fake success.

### A4. Integration and handoff

Review Manan's API response shapes and flag gaps early. Verify typed client behavior with API stopped and restarted. Own shared shell/JS/CSS fixes; coordinate route/DI changes rather than overwriting feature files. Help verify shared API and MVC integration if backend runs late; Manan retains all Enterprise views. Review final MVC build and explain typed HTTP flow during demo.

## 7. Sai Varsha — Ordered implementation tasks

### S1. Account and utility pages (start independently)

**Branch:** `feature/mvc-account-utility` | Start after scaffold.

| Route | Required implementation |
|---|---|
| /login | Email/password, show/hide, remember-me, forgot link, development role links |
| /forgot-password | Email validation; valid preview submission leads to check-email; no email |
| /check-email | Informational preview, resend inactive, back to login |
| /reset-password/{token} | New/confirm password, rules, matching validation; no token validation |
| /password-updated | Clearly labelled confirmation preview, back to login |
| /access-denied | Designed utility page reachable directly |
| /maintenance | Designed page reachable via known route |
| Unknown route / 404 | Actual not-found response and navigation |
| /error / 500 | Safe MVC error page, no stack trace |

Implement the account views, controllers and validation using the shared MVC conventions. Coordinate error routing with Aroma. Use shared form components as they become available. No registration page, real login, password verification, session, email or reset persistence. Verify keyboard navigation, show/hide, invalid inputs and links. Merge independent screens after review.

### S2. End-user pages

**Branch:** `feature/mvc-end-user`. Use configured demo consumer; no hardcoded business values in views. Implement the feature controllers, clients, ViewModels and views. Build against agreed contracts while APIs are pending, then replace temporary fixtures.

- **Dashboard:** welcome customer name, date, zone, last sync and source meter; cards for current kWh, monthly bill/due date, outstanding balance, last payment/paid date. Consumption chart Day 24 hourly, Week 7 daily, Month weeks 1–5, Year 12 months; controls change displayed series. Quick actions Pay Bill, Bill History, Detailed Usage, Manage Notifications link to corresponding page/preview.
- **Bills & Payments:** all bills since joining, latest first; month, amount, due date, status, View/Pay actions; status filter and pagination. Pay remains inactive or labelled preview. Verify only selected consumer's bills.
- **Bill Details:** month, total, due date, status, daily date/reading/consumption/cost breakdown. Print must work with a readable bill-only layout; verify multi-page output. PDF/Pay Now inactive. Missing or wrong-preview bill shows appropriate not-found state.
- **Meter Data:** date range and Day/Week/Month selector, current vs previous line chart, legend, date/reading/difference/notes table. Handle multiple meters with owned-meter selection if needed; validate date range and show empty state.
- **Alerts & Notifications:** bill generated, due soon, payment received, high consumption, maintenance items; unread visual emphasis and All/Unread filters. No persisted mark-read actions.
- **Profile & Settings:** shared page for all three roles, opened from header; Profile tab name/email/phone from API, Security tab current/new/confirm password, Notifications tab email/SMS preferences from API. Validate preview inputs; no persistence. Coordinate preview identity and route with Aroma.

**Acceptance:** six entries reachable; charts change with selected period; bills and readings match API; Print works; profile works for all three preview roles; no write or fake payment. Verify empty, loading and API error states.

### S3. Seed and API verification; independent integration checks

**Branch:** `feature/phase1-verification` (only for committed verification assets or documentation).

- **Verify seed coverage** against the minimum counts in M3, owner/zone relationships, multi-meter customers, bill-day totals and reading history. Report gaps to Manan; do not change migrations or seed schema independently.
- **Shared async DataTable standard:** Table-scoped search, filtering, reset, sorting, pagination, and page-size changes use the shared Fetch + `Components/_AsyncTableRegion` partial-view pattern (`wwwroot/js/mdms-data-table.js`) with normal GET navigation preserved as a fallback; page-level filters and charts remain full-page navigation.
- **Exercise read APIs** as they become available: list/detail, valid and missing IDs, empty results, filters and paging. Record expected versus observed results and report defects to the backend owner.
- **Verify Bill Print** with long daily breakdowns, readable totals and hidden navigation; verify shared profile and account/utility flows for all preview roles.
- **Perform cross-role UI checks** for responsive layout, theme, navigation, form validation and API failure/retry. Report Enterprise issues to Manan, Zone/shared issues to Aroma. Do not implement Enterprise pages.
- These checks can proceed incrementally and must not delay other developers' implementation or merges. Publish findings and retest fixes before release.

### S4. Verification and documentation

Maintain manual checklist with page, expected result, observed result, owner and issue. Verify responsive layouts, theme, utility pages, form errors, print and API outage/retry. Report bugs to owner rather than editing shared files uncoordinated. Consolidate README with SDK/package versions, SQL Server setup, user-secrets key, migrations/seed commands, ports, run commands, demo IDs, known limitations and walkthrough. Manan verifies backend instructions; Aroma verifies MVC instructions. Prepare demo sequence and screenshots if useful. No claim of completion without actual verification.

## 8. Dependency handoffs and Git workflow

| Handoff | Producer → consumer | Required evidence |
|---|---|---|
| Scaffold | Manan → everyone | Merged buildable solution, folder ownership |
| Contracts | Manan → Aroma/Sai Varsha | DTO fields, sample JSON, IDs, filters, endpoint list |
| MVC base | Aroma → both | Layout, preview context, typed client example, routes |
| Database | Manan → both | Migration, seed command, known IDs and counts |
| Read groups | Manan/Aroma → page owners | Working requests, errors and availability status |
| Shared UI | Aroma → both | Partial contracts, example markup, CSS/JS conventions |
| Role pages | Each → reviewers | Real API integration and manual verification |
| Release | All → Manan | Build, checklist, README, demo-ready commit |

### Branch and PR sequence

| Branch | Owner | Merge dependency |
|---|---|---|
| feature/monorepo-scaffold | Manan | Initial main |
| feature/backend-foundation | Manan | Scaffold |
| feature/mvc-foundation | Aroma | Scaffold |
| feature/mvc-account-utility | Sai Varsha | Scaffold; sync shared UI later |
| feature/backend-phase1-reads | Manan | Backend foundation |
| feature/backend-core-reads | Aroma | Backend foundation |
| feature/mvc-zone | Aroma | MVC foundation; read contracts |
| feature/mvc-end-user | Sai Varsha | MVC foundation; read contracts |
| feature/mvc-enterprise | Manan | Read APIs; MVC foundation |
| feature/phase1-verification | Sai Varsha | Available seed/API and views |

Split large branches into coherent PRs; no need to wait for every endpoint to merge. Review ring: Aroma reviews Manan, Manan reviews Sai Varsha, Sai Varsha reviews Aroma; another available teammate can review if needed. Every PR has at least one review. Keep shared Program.cs, solution/package files and migrations under designated owners. Sync before dependent work. Use local DB per developer.



Open PR against main, describe scope, contracts changed, verification commands/results and blockers. Review diff, resolve conflicts, merge after approval. For ongoing branch sync, fetch and merge origin/main (or team-agreed rebase); do not force-push shared branches. Delete merged branches when safe. Every member must have meaningful commits. Never commit secrets, local DB dumps or build outputs.

## 9. Schedule and checkpoints — 60:40

The split is an effort target, not a measured estimate. Work blocks overlap and are not equal duration. The afternoon demo is the real readiness gate; confirm exact time at kickoff.

| Block | Manan | Aroma | Sai Varsha |
|---|---|---|---|
| Dec 2 kickoff | Repo/scaffold, contracts | Environment, UI reference | Environment, account screens prep |
| Dec 2 foundation | SQL Server setup, entities, seed | Core read APIs | Account/utility views |
| Dec 2 core | Dashboards/reports, query contracts | Finish core APIs; MVC base/shared UI | End-user pages, profile |
| Dec 2 late | Finish read APIs; start Enterprise | Zone integration | End-user integration, seed/API checks |
| Dec 3 morning | All Enterprise pages, API fixes | Finish Zone, shared fixes | Finish End-user and verification |
| Dec 3 before demo | Technical release checks | MVC integration | Acceptance/README/demo |
| Dec 3 final | Review, fix blockers, tag | Review, fix blockers | Review, verify evidence |

### Wednesday 2 December — 60% target

- **First 30–45 min:** scaffold merged, decisions recorded, all machines checked. If provider/SDK issue blocks, escalate immediately rather than waiting until evening.
- **Next 2–3 hours:** backend foundation and core read APIs developed concurrently; account/utility pages underway. Gate: SQL Server → API path, seed IDs and contracts published; MVC reference page follows core API handoff.
- **Remaining work blocks:** merge read groups incrementally; Aroma completes shared components and majority of Zone pages; Sai Varsha completes account/utility and majority of End-user pages; Manan starts Enterprise after read handoff.
- **End-of-day gate:** database/migrations/seed, all required read APIs and contracts, shared MVC foundation and components complete; most Zone/End-user views integrated; Enterprise pages underway. List every unfinished page/API with owner and ETA. Do not leave foundational issues unreported.

### Thursday 3 December — 40% target

- **Morning:** finish remaining Enterprise, Zone and End-user pages; integrate all API responses, fix missing fields and charts. No new architecture or Phase 2 work.
- **Midday or earlier if demo requires:** all 22 entries navigable and API-backed, auth/utility previews and Print verified. Freeze features at least two hours before presentation where feasible.
- **Final block:** clean clone/run on a second machine, migration/seed, build, review, responsive and failure-state checks, demo rehearsal. Fix blockers only; defer cosmetic polish, not required scope.
- **Before afternoon walkthrough:** verified main and demo snapshot ready. Evening: final submission and documentation of any issues. Do not rely on evening time to finish features needed for afternoon demo.

### Contingency rules

If foundation slips, publish DTO examples immediately so views continue. If read API work consumes Manan’s Enterprise time, Aroma assists with backend fixes or shared components and Sai Varsha takes verification tasks; Manan retains all Enterprise implementation. If shared components slip, use simple consistent Bootstrap partials rather than building a generic framework. If chart coverage is insufficient, extend deterministic seed data, not hardcoded browser series. If any required feature remains incomplete, record it explicitly; do not present a placeholder as completed. Stop all optional polish and Phase 2 work until release gate passes.

## 10. Local setup and verification

- **Manan:** document and verify SQL Server prerequisites, local credentials, migrations, seed process and API startup.
- **Aroma:** document and verify Razor startup, configurable API address and independent MVC execution.
- **Sai Varsha:** consolidate README instructions and verify them on a second machine, including existing React startup after the folder move.
- Run all applicable build and verification checks. Start the API and Razor separately; verify database-backed pages and error/retry behavior. Confirm React still runs with its existing configuration and that all three application ports are distinct.
- Record actual commands and versions after the coding agent has implemented and tested the setup; do not prescribe unverified commands in this execution plan.

## 11. Final acceptance checklist and demo

### Architecture and data (Manan)

- [ ] Solution builds; MVC/API start independently; no MVC Infrastructure reference or DB credentials.
- [ ] SQL Server migrations reproducible; repeatable seed meets all minima and relationships.
- [ ] All required GET groups return typed data; no write endpoints; safe 400/404/500 behavior.
- [ ] Filters, paging, scope and chart totals verified against known seed records.
- [ ] No secrets committed; clean clone works on another machine.

### Shared MVC and Zone (Aroma)

- [ ] Single layout, role navigation, active menu, responsive sidebar, theme, header/profile links.
- [ ] Reusable cards/tables/badges/charts/forms/dialogs/tabs/paging/loading/empty/error/toast.
- [ ] Seven Zone modules complete; no zone selector/cross-zone data; form validation without writes.
- [ ] API outage displays error/retry; empty result distinct from failure; all required links work.

### End-user, utility and verification (Sai Varsha)

- [ ] Six End-user entries complete; all chart controls, bills, owned readings and filters work.
- [ ] Bill Print works; shared profile for all roles; account and utility routes complete.
- [ ] Seed/API verification recorded; cross-role UI defects reported and retested.
- [ ] README verified, checklist records actual results, responsive/theme checks done.

### Enterprise and team release (Manan + all)

- [ ] All nine Enterprise entries complete; zone details tabs, zone meter filter, user year donut and grouped reports work.
- [ ] No Enterprise Add Customer; no fake writes, emails, payments or exports.
- [ ] All 22 page/module entries reachable, plus account/utility routes; no business-data fixtures in final screens.
- [ ] Every PR reviewed, meaningful commits by all, final main builds and demo rehearsed.

### Presentation sequence

1. Aroma: open MVC, demonstrate header/sidebar, theme, responsive navigation and role preview. Explain shared partial and typed HttpClient.
2. Sai Varsha: End-user dashboard, bill list/details/Print, meter chart/filter, alerts and shared profile; show account preview validation and error state.
3. Aroma: Zone dashboard, meters/details, customers with owned meters, report filters, alerts and settings; show validated Add Meter preview without persistence.
4. Manan: Enterprise dashboard, zones/details, meters, users/year donut, grouped reports; Manan also demonstrates alerts/audit/settings.
5. Manan: show API request/response, SQL Server seed counts and owner-zone relationship; explain Domain/Application/Infrastructure/API and MVC boundary. Demonstrate one complete request path.
6. Everyone: explain own commits and another member's module; be ready for a small live change. Record outstanding issues honestly.

**After successful verification, tag the exact demo commit** (suggested tag: `dotnet-phase1-demo`) and push the tag.



## 12. Handover to React Phase 2

Only after .NET Phase 1 release, extend the same backend for real auth/authorization, account/meter/zone mutations, email/reset, settings/profile, notification persistence, CSV/bulk and analytics/maps support. React continues using existing components and typed Axios services, replacing JSON Server contracts incrementally. Preserve the demo tag and use separate Phase 2 branches; real authorization may break preview MVC routes, so do not claim both clients remain compatible without verification. Agree shared API versioning, CORS, identity and contract changes before migration. Do not duplicate the database or business logic.

The React Phase 2 plan supplied earlier assumes JSON Server and a 3 December 11:59 PM deadline. That deadline conflicts with starting Phase 2 after the .NET evening delivery. Confirm revised React deadline with trainer; this plan does not promise both releases in the same remaining hours.

## 13. Risks, decisions and source basis

- **Scope authority:** MDMS_Phase_1_Project.pdf, pp. 1–15 (architecture, scope, all pages, seed, Git, demo); MDMS_Setup_Guide.pdf (repository, solution, references, PostgreSQL, HTTP and migrations). Existing React PHASE_2_TEAM_EXECUTION_PLAN.md informs ordered ownership, handoffs, PRs and acceptance format, not .NET requirements.
- Existing src.zip was statically inspected; SQL Server setup, package compatibility and runtime behavior remain unverified. No implementation or repository creation is claimed by this plan.
- The existing-repository monorepo and SQL Server are team decisions; the original brief specifies PostgreSQL and separate Frontend/Backend folders. Confirm trainer approval. MVC/Razor, API boundary and read-only scope remain brief requirements. Branch names and internal milestones are recommendations.
- Manan and Aroma’s backend work is a critical dependency; publish contracts and merge small groups early. Aroma's shared MVC base is another dependency; merge a minimal working shell/client first. Available developer-hours and current live repository status are unknown; the 60:40 schedule is a target, not a guarantee.
- Existing React design documents are visual references only; no React-specific architecture should be imposed on MVC. Keep Phase 1 release stable before Phase 2 changes.
