# MDMS | Phase 2 Project Brief

**Behaviour, Access & Operational Workflows**

Meter Data Management System

ASP.NET Core MVC + Razor Views | ASP.NET Core Web API | PostgreSQL | EF Core | Identity | JWT

| PHASE | APPLICATION STRUCTURE | PRESENTATION |
| --- | --- | --- |
| Phase 2 – Behaviour & Access 4–7 December 2026 | Separate Frontend and Backend Authenticated, role- and zone-protected application | Monday, 7 December 2026 Afternoon presentation |

### Purpose of this brief

This document defines the Phase 2 application work: real authentication, JWT-secured API access, role and zone authorisation, write operations, business rules, email workflows, server-side data operations, imports/exports, reports, analytics, maps and persisted notifications.

### PHASE 2 PRODUCT OUTCOME

A working, access-controlled MDMS application

All three user areas operate with real identity and permissions. Authorised users can manage records, the Backend validates every operation, data is persisted in PostgreSQL, and reporting and notification workflows use application data.

### Implementation decision

Keep the Phase 1 separation: ASP.NET Core MVC is the Frontend, ASP.NET Core Web API is the Backend, and PostgreSQL is accessed through EF Core. Use ASP.NET Core Identity for user management and JWT Bearer tokens to secure API requests. The Frontend must never connect directly to PostgreSQL.

## 01 | About MDMS and Phase 2

MDMS is used by an electricity provider to manage smart meter information. Phase 2 turns the Phase 1 read-only foundation into an operational application with authenticated users, enforced access boundaries and persistent business operations.

| User type | Responsibility | Authorised operations |
| --- | --- | --- |
| End-user | Customer consuming electricity. | Sign in; view own account, meters, bills and notifications; update permitted profile/security information. |
| Zone Admin | Responsible for one geographical zone. | Manage customers and meters in assigned zone; import/export permitted data; view zone reports and settings. |
| Enterprise Admin | Top-level administrator. | Manage zones and administrators; view organisation-wide data; manage users/roles, reports and audit logs. |

### Core business relationships

- No public registration. Enterprise Admin creates zones and assigns Zone Admins; Zone Admins create customers.
- A meter belongs to exactly one customer and exactly one zone. A customer may own multiple meters.
- Every API request enforces role and permitted data scope. Hiding a button is not authorisation.
- End-user data is restricted to the authenticated customer; Zone Admin data is restricted to the assigned zone; Enterprise Admin has organisation-wide scope.

### How the three phases fit together

| Phase | Main outcome | Boundary |
| --- | --- | --- |
| Phase 1 – Foundation | Pages, navigation, shared UI, seed data and GET API integration. | Read-only prototype. |
| Phase 2 – Behaviour and access | Identity, JWT, authorisation, CRUD, email, server-side tables, CSV, reports, map and notifications. | Operational, secured application. |
| Phase 3 – Depth and integration | Billing/payments, live readings, automated alerts and integration capabilities. | Deeper business processing and live operations. |

## 02 | Phase 2 scope and boundaries

Phase 2 builds on the Phase 1 repository, database, role pages and typed API-client boundary. All write operations must be authenticated, authorised, validated and persisted.

| Build in Phase 2 | Do not build in Phase 2 |
| --- | --- |
| ASP.NET Core Identity; JWT Bearer API authentication; role and zone authorisation; CRUD/write endpoints; business rules; email/password reset; server-side search/filter/sort/pagination; CSV import/export; bulk deactivation; PDF/CSV reports; dynamic analytics; Enterprise map; persisted notifications and preferences. | Tariff calculation and automatic bill generation; payment gateway/settlement; continuous meter ingestion; meter simulator; automatic threshold alerts; RabbitMQ; Worker Service bulk command processing; SignalR live command dashboard; transactional outbox/DLX; advanced command retry policies. |

### Behaviour model

- Business-changing operations use Backend HTTP endpoints (POST, PUT/PATCH and DELETE as appropriate).
- Backend validates identity, role, zone/customer scope and business rules before changing data.
- Frontend calls Backend through typed HttpClient API clients. Tokens must not be placed in URLs or logs.
- Every operation returns predictable success/error responses and useful UI feedback.
- Audit important administrative actions; never trust client-supplied role, user ID or zone ID as proof of access.

### Technology mapping

| Responsibility | Technology |
| --- | --- |
| Identity and password management | ASP.NET Core Identity |
| API authentication | JWT Bearer authentication and token validation |
| Authorisation | Role policies plus resource/zone-scoped checks |
| Persistence | EF Core, PostgreSQL and migrations |
| Email | SMTP configured through secrets/environment settings |
| Reports and charts | PDF/CSV generation; Chart.js with API-derived data |

## 03 | Authentication architecture and request flow

Keep the Phase 1 Frontend/Backend separation. Identity manages users and password workflows; JWT protects API requests; authorisation checks the user's role and data scope before application logic executes.

### Recommended authentication flow

User submits credentials. The Backend validates credentials using ASP.NET Core Identity and issues a signed, short-lived JWT. The authenticated Frontend API client sends it as a Bearer token. The API validates the token and applies role and resource-scope policies.

### JWT contents and validation

- Include required claims only: subject/user ID, role, token identifier, issuer and audience. Avoid sensitive personal data in tokens.
- Validate signing key, issuer, audience, lifetime and signature on every protected API request.
- Store strong signing keys outside source control. Never commit production keys or credentials.
- Use short access-token lifetimes. Add refresh tokens only if required; store and revoke them securely.
- Never put JWTs in query strings, browser-visible logs or error messages.

### Role and zone authorisation

| Role | Scope | Examples |
| --- | --- | --- |
| Enterprise Admin | Organisation-wide, subject to policy. | Manage zones/admins; view all meters and users; cross-zone reports. |
| Zone Admin | Assigned zone only. | Create customers in own zone; manage own-zone meters; read own-zone reports. |
| End-user | Authenticated customer only. | Read own profile, meters, bills and notifications; no access to another customer. |

### Expected request flow

Browser → Frontend MVC Controller → Typed API Client → Backend API → JWT validation → Role/resource authorisation → Application use case → Infrastructure/EF Core → PostgreSQL → DTO/JSON → Razor View.

### Server-side security rule

Changing a route ID, query parameter, hidden field or request body must never bypass access controls. The Backend derives identity from validated claims and checks ownership/zone scope against trusted database records.

## 04 | Local configuration and engineering rules

The solution must remain reproducible across team machines. Secrets, token settings, SMTP credentials and service URLs must be configurable without committing sensitive values.

| Setting | Location | Expected approach |
| --- | --- | --- |
| Database connection | Backend configuration | Use local secrets/environment variables; do not commit credentials. |
| JWT issuer/audience/key | Backend configuration | Store in secrets/environment; validate at startup; never use weak production keys. |
| Token lifetime | Backend configuration | Document a short-lived access-token policy. |
| Frontend API URL | Frontend configuration | One configurable Backend base URL. |
| SMTP configuration | Backend configuration | Host, port, sender and credentials from secrets. |
| Migrations | Backend/Infrastructure | Keep EF migrations in source control and document commands. |
| CORS and HTTPS | Backend configuration | Allow known Frontend origins; require HTTPS outside local development. |

### Engineering rules

- Use async/await for database, email and HTTP operations.
- Keep API controllers thin; place validation/use-case logic in Application services; persistence in Infrastructure.
- Use request/response DTOs and Frontend ViewModels; do not expose EF entities.
- Use EF Core migrations for schema changes.
- Return consistent validation, unauthorised, forbidden, not-found and server-error responses; ProblemDetails is recommended.
- Use parameterised queries; never concatenate user input into SQL.
- Audit privileged changes. Never log passwords, JWTs, reset tokens or secrets.

### Repository readiness

A developer should clone the repository, configure PostgreSQL and secrets, apply migrations, start Backend and Frontend, sign in with development accounts and verify each role can access only permitted data.

## 05 | Identity, login and JWT API security

Implement real authentication using ASP.NET Core Identity and protect Backend API endpoints using JWT Bearer authentication.

| Capability | Required behaviour |
| --- | --- |
| User provisioning | No public registration. Enterprise provisions Zone Admins; Zone Admin provisions customers. |
| Login | Validate email/password using Identity; return safe response and JWT. |
| Logout | End Frontend session and clear authentication state; revoke refresh token if used. |
| Password hashing | Use Identity hashing; never store plain-text passwords. |
| Forgot Password | Generate secure, single-use, time-limited reset token and send email. |
| Reset Password | Validate token/expiry/account state; enforce policy; invalidate token after use. |
| Account setup | Send secure setup link, not a reusable password. |
| Deactivated accounts | Prevent authentication and protected operations. |
| JWT validation | Validate signature, issuer, audience, expiry and required claims. |
| Access denied | 401 for unauthenticated requests; 403 for authenticated users without permission. |

### JWT/API security requirements

- Use [Authorize] and explicit policies on protected endpoints.
- Use role policies for Enterprise Admin, Zone Admin and End-user operations.
- Add resource-based checks for zone/customer ownership; role claims alone are insufficient.
- Keep signing keys and SMTP credentials out of Git.
- Test missing, expired, malformed and tampered tokens, wrong roles and wrong zones.

### Acceptance evidence

A valid user signs in and obtains a token; protected APIs reject missing/invalid/expired tokens; correct roles access permitted routes; Zone Admin cannot access another zone; End-user cannot access another customer's data.

## 06 | CRUD operations and business rules

Convert Phase1 read-only screens into working management workflows. Each operation must be validated by the Backend and persisted through EF Core.

| Module | Operations | Key business rules |
| --- | --- | --- |
| Zone Management | Create, view, edit, activate/deactivate. | Enterprise Admin only; validate required fields; show affected meter count before deactivation. |
| Meter Management | Create, view, edit, activate/deactivate. | Meter ID unique; exactly one customer and zone; Zone Admin restricted to assigned zone. |
| Customer Management | Create, view, edit, activate/deactivate. | Zone Admin creates customers in own zone; unique email; customer may own multiple meters. |
| User Management | View/edit; activate/deactivate; assign permitted roles. | Enterprise manages administrators/roles; customer creation remains with Zone Admin. |
| Profile | Update personal details. | User updates own permitted fields only. |
| Security | Change password. | Require current password and Identity password policy. |
| Zone Settings | Save alert thresholds/preferences. | Zone Admin updates assigned zone only. |
| Enterprise Settings | Save organisation policies/defaults. | Enterprise Admin only. |

### CRUD interaction requirements

- Create/edit forms show field-level and server-side validation.
- Disable submit while saving; prevent accidental duplicate submissions.
- Show success/failure feedback and refresh the relevant list.
- Use confirmation dialogs; prefer soft deactivation where historical records exist.
- Use concurrency handling where simultaneous edits are possible.
- Write audit records for create, update, activate and deactivate.

### Business rules to test

Zone Admin cannot manage another zone; End-user cannot modify another customer; a meter cannot have multiple owners/zones; Enterprise Admin has no Add Customer action; deactivated accounts cannot use protected operations.

## 07 | Server-side tables, CSV import and bulk operations

Search, filtering, sorting and pagination must be executed by the Backend/database, not by downloading every record to the browser.

| Table | Search and filter fields |
| --- | --- |
| Meters | Meter ID, owner, status and zone (Enterprise only). |
| Customers | Name, email, status and zone where permitted. |
| Users | Name, email, role, zone and account status. |
| Zones | Zone name, location and status. |
| Bills | Customer, bill status, month, amount and due date (read-only bill data). |
| Alerts | Severity, status, meter and zone; generation remains Phase 3. |
| Audit Logs | User, action, resource, result/status and date range. |

### Table behaviour

- Server-side pagination with page number, page size and total count.
- Server-side sorting using an allow-list of sortable fields.
- Represent search and filters in query parameters; preserve them in the URL where practical.
- Apply role and zone scope before returning records or counts.
- Return consistent empty, loading, validation and error states.

### CSV import

- Zone Admin imports customers and meters only within assigned zone.
- Upload and preview before committing records.
- Validate required columns, formats, duplicates, customer references and meter-zone relationships.
- Display row-level errors and downloadable error report where practical.
- Require explicit confirmation; document all-or-nothing versus valid-row import behaviour.

### CSV export and bulk operations

- Export permitted records using current filters and scope.
- Bulk deactivate only after confirmation and server-side permission checks.
- Report per-record outcomes; protect exports against CSV formula injection.

## 08 | Reports, PDF generation and analytics

Phase 2 reports and charts use seeded and persisted meter-reading data. Tariff calculations and automatic bill generation remain Phase 3.

| Report | Scope and behaviour |
| --- | --- |
| Zone consumption | Zone Admin selects date range/meters; report summarises consumption and trend. |
| Meter-specific | Readings and consumption for one meter over selected date range. |
| Enterprise comparison | Compare consumption between zones for selected period. |
| Audit export | Export filtered audit records in CSV/PDF with role-appropriate access. |
| Bill PDF | Render existing bill and stored daily breakdown; no new tariff calculation. |
| CSV report | Export report data using selected filters and date range. |

### Chart aggregation

| Period | Expected aggregation |
| --- | --- |
| Day | 24 hourly values where hourly data exists. |
| Week | 7 daily values. |
| Month | Weekly buckets (Week 1 to Week 5 as appropriate). |
| Year | 12 monthly values. |

### Analytics and PDF requirements

- Zone trends, meter comparisons, Enterprise consumption by zone and active/deactivated user statistics.
- Use API-derived aggregates; do not hardcode chart series.
- Apply role/zone scope to report data.
- PDFs include title, selected period, generated timestamp and relevant zone/meter context.
- Validate parameters and prevent report downloads outside authorised scope.

## 09 | Enterprise map and persisted notifications

### Enterprise geographical map

- Use Google Maps, with Leaflet/OpenStreetMap fallback.
- Store latitude and longitude for each zone and display zone markers.
- On marker interaction, show zone name, customer count, monthly consumption and critical alert count.
- Load marker details dynamically through a secured Backend API.
- Enterprise sees organisation-wide data; Zone Admin sees only assigned zone if that view is enabled.

### Persisted notifications

| Audience | Notification examples and behaviour |
| --- | --- |
| End-user | Bill generated (from existing bill records), payment due/received, high consumption or maintenance messages; All/Unread; mark read. |
| Zone Admin | Relevant zone notifications and operational notices; restricted to assigned zone. |
| Enterprise Admin | Organisation-wide administrative notices subject to enterprise permissions. |
| Shared header | Dynamic unread count and latest notifications; Mark as Read and Mark All as Read persist to PostgreSQL. |

### Notification preferences

- Persist email and SMS preference values in Profile & Settings.
- Users update own preferences; administrators manage permitted organisation defaults.
- Load saved preferences and show save feedback.
- SMS can remain simulated/not configured; never claim delivery without a provider.

### Phase boundary

Phase 2 stores and displays notifications and preferences. Automatic alert generation from live meter readings and continuous dispatch are Phase 3.

## 10 | Database changes and persistence

Extend the Phase 1 PostgreSQL model for Identity, authentication workflows, CRUD operations, imports/exports and persisted notification state. Keep migrations reproducible.

| Entity/table area | What it stores or supports |
| --- | --- |
| Identity tables | ASP.NET Core Identity users, roles, claims, logins and supported token records. |
| User profile extension | Application-specific profile, role, zone/customer association and status linked to Identity user. |
| Zones and ZoneSettings | Zone details, assigned administrator, location, status and zone configuration. |
| Meters | Unique meter ID, one owner, one zone, status, installation date and tariff category. |
| ImportJobs/Rows (if used) | Import metadata, status, file summary and row-level validation results. |
| AuditLogs | Actor, action, resource, timestamp, outcome and non-sensitive metadata. |
| Notifications | Recipient, type, message, timestamp, read state and optional related resource. |
| UserNotificationPreferences | Per-user email/SMS preference values. |
| EnterpriseSettings | Organisation defaults, retention and localisation settings. |

### Persistence rules

- Use Identity's supported schema/migrations; do not create a parallel password store.
- Add unique email and meter ID constraints and foreign keys for zone/customer relationships.
- Use transactions for multi-record operations and import batches.
- Never persist raw passwords, JWTs, reset tokens or SMTP credentials in application tables/logs.
- Use soft deactivation where history must remain; store timestamps consistently (UTC).

### Migration expectations

Migrations must upgrade the Phase 1 database without destroying seeded records. Document migration commands, configuration and repeatable development seed accounts.

## 11 | Backend API and Frontend integration

Phase 2 adds authenticated write endpoints to the stable API boundary established in Phase 1. Use consistent route conventions, DTOs, validation and status codes.

| Feature | Suggested endpoint patterns (illustrative) |
| --- | --- |
| Authentication | POST /api/auth/login • POST /api/auth/forgot-password • POST /api/auth/reset-password |
| Zones | GET/POST /api/zones • GET/PUT /api/zones/{id} • PATCH /api/zones/{id}/status |
| Customers | GET/POST /api/customers • GET/PUT /api/customers/{id} • PATCH /api/customers/{id}/status |
| Meters | GET/POST /api/meters • GET/PUT /api/meters/{id} • PATCH /api/meters/{id}/status |
| Users | GET /api/users • GET/PUT /api/users/{id} • PATCH /api/users/{id}/status |
| CSV | POST /api/imports/customers • POST /api/imports/meters • GET /api/exports/meters |
| Reports | GET /api/reports/consumption • GET /api/reports/audit-logs • GET /api/bills/{id}/pdf |
| Notifications | GET /api/notifications • PATCH /api/notifications/{id}/read • POST /api/notifications/read-all |
| Settings | GET/PUT /api/settings/profile • GET/PUT /api/settings/zone • GET/PUT /api/settings/enterprise |

### Integration rules

- Use typed Frontend API clients; no raw HTTP calls in Razor Views.
- Attach JWT Bearer tokens through a controlled authentication handler/client.
- Backend controllers call Application use cases; no EF queries directly in controllers.
- Validate all incoming data; return 400, 401, 403, 404 and appropriate success codes.
- Apply role/zone scope before fetching, counting, updating or exporting.
- Use ProblemDetails or a consistent error envelope.

### End-to-end write path

Razor form → MVC Controller → typed API client + JWT → Web API authentication/authorisation → Application validation/use case → EF Core → PostgreSQL transaction → DTO response → Frontend feedback.

## 12 | Git collaboration and team ownership

Continue using one GitHub repository per team. Phase 2 coordinates Identity, API contracts, Frontend authentication and migrations; review and integration discipline are essential.

- Do not work directly on main. Use focused branches such as feature/identity-jwt, feature/zone-meter-crud, feature/csv-import or feature/reports.

- Open a pull request for each branch and require teammate review.
- Agree API DTOs, route patterns and JWT claims before parallel work.
- Commit small and often; every member must contribute meaningful commits.
- Pull latest main before starting; resolve migration/API contract conflicts carefully.
- Never commit secrets, tokens, credentials or customer exports.
- Update README with identity setup, development users, environment variables, migrations and run instructions.

### Suggested ownership for a three-person team

| Member focus | Initial ownership | Shared responsibility |
| --- | --- | --- |
| Member A – Frontend | Login/session, role navigation, CRUD forms, tables and validation UI. | Integrate reports, map and notifications. |
| Member B – Security/data | Identity, JWT, policies, zone/customer scoping, migrations and CRUD use cases. | Security tests and API integration. |
| Member C – API/workflows | Endpoints, CSV, reports, analytics, notifications and map APIs. | Database integration, testing and documentation. |

### Team learning expectation

Every team member should explain Identity/JWT, role and zone authorisation, one CRUD workflow, one server-side query and one report/import workflow.

## 13 | Phase 2 delivery schedule and presentation

The Phase 2 work window follows the Phase 1 handover and runs from Friday, 4 December through Monday, 7 December 2026. The formal presentation is Monday afternoon, 7 December 2026.

| Date | Development focus | Expected output |
| --- | --- | --- |
| Friday, 4 December | Identity; login/logout; JWT issuance/validation; role policies; zone/customer checks; initial CRUD endpoints | Users authenticate; protected APIs reject invalid tokens; core access boundaries and first write workflows work. |
| Saturday, 5 December | Complete remaining CRUD and business rules; email/reset; server- side tables; CSV; reports/PDF; analytics; map; notifications. | All core features built and integrated; role-scoped workflows and exports work. |
| Sunday, 6 December | Run integration tests and fix issues; run role/zone security tests; verify migrations and seed accounts; finalize README and prepare demo. | Application stable; demo environment and team ready by Monday morning. |
| Monday, 7 December – Morning | Phase 2 presentation and walkthrough. | Demonstrate authentication, JWT, role/zone restrictions, CRUD, CSV, reports, analytics, map and notifications. |

### Presentation walkthrough

- Sign in as Enterprise Admin, Zone Admin and End-user; show role-specific pages.
- Show JWT authentication and a protected API request; demonstrate unauthenticated and forbidden responses.
- Prove Zone Admin cannot access another zone and End-user cannot access another customer's records.
- Create/edit/deactivate a permitted record and show persisted database result.
- Demonstrate password reset, CSV preview/import/export and server-side filtering.
- Generate report/PDF, show dynamic charts and open Enterprise map.
- Show notifications, unread count, Mark as Read and saved preferences.

### Reviewer evidence

| Area | Expected evidence |
| --- | --- |
| Security | Identity works; JWT validated; 401/403 correct; no secrets committed. |
| Isolation | Backend blocks cross-zone/customer access even when IDs are changed. |
| Operations | CRUD validates, persists and follows business rules. |
| Data/reporting | Server-side tables, CSV and reports use authorised data. |
| Integration/team | Charts, map, notifications use API data; each member explains contribution. |

## 14 | How Phase 2 prepares Phase 3

Phase 2 establishes secure operational workflows without implementing later billing, payment processing or live telemetry prematurely.

| Capability | Phase 2 treatment | Later phase |
| --- | --- | --- |
| Authentication/access | Identity, JWT API security, role policies and zone/customer checks. | Retained and extended. |
| CRUD | Persisted CRUD with validation, business rules and audit records. | Used by billing and meter operations. |
| Email/reset | Account setup and reset emails with expiring tokens. | Reusable for business notifications. |
| CSV/reports | Imports/exports, PDF/CSV reports and API analytics. | Extended for billing/operations. |
| Map/notifications | Dynamic zone map and persisted notifications/preferences. | Automated alerts and live events in Phase 3. |
| Billing/payments | View/download existing seeded bill data; no tariff or payment processing. | Phase 3 billing and payment workflow. |
| Live readings/alerts | Existing history only; no continuous ingestion or automatic thresholds. | Phase 3 simulator/ingestion and alerts. |
| RabbitMQ/Worker/SignalR | Not implemented in Phase 2. | Advanced integration/capstone scope. |

### Phase 2 handover into Phase 3

- Keep migrations reproducible and document Identity/JWT configuration.
- Preserve meter, customer, zone, reading, bill and notification relationships.
- Keep API contracts, service boundaries and audit records documented.
- Retain reliable development seed data and repeatable test accounts.
- Document limitations, including simulated email/SMS or mock integrations.

### FINAL PRODUCT EXPECTATION

At the end of Phase 2, MDMS is an authenticated and access-controlled application. Users perform permitted operations, data persists in PostgreSQL, APIs enforce JWT and role/resource permissions, and reporting, imports/exports, maps and notifications work within authorised scope.
