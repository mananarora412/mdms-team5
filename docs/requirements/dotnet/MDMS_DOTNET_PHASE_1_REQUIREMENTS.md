# MDMS — Phase 1 Project Brief

PROJECT BRIEF / PHASE 1 MDMS

### Foundation, Navigation & Read-only Data Integration

### Meter Data Management System

ASP.NET Core MVC + Razor Views | ASP.NET Core Web API | PostgreSQL | Entity Framework Core

| Phase | Application structure | Presentation |
| --- | --- | --- |
| Phase 1 – Foundation 2–3 December 2026 | Separate Frontend and Backend One repository, two independently runnable applications | 3 December 2026 Afternoon walkthrough |

### Purpose of this brief

This document describes the Phase 1 application the team must build. It defines the pages, page content, shared interface, backend structure, database model, seed data and API integration expected for the foundation release.


**PHASE 1 PRODUCT OUTCOME**

A coherent MDMS web application in which all three user areas can be previewed, every required page is navigable, and the Frontend displays realistic data retrieved through the Backend API from PostgreSQL. The application remains read-only in this phase.

### Implementation decision

The implementation in this brief is ASP.NET Core MVC for the Frontend and ASP.NET Core Web API for the Backend, with PostgreSQL accessed through EF Core. The Frontend must not connect directly to the database.

## 01. About MDMS and its users

MDMS is a web application used by an electricity provider to manage smart meter information. Customers view their own consumption and bills; Zone Admins manage customers and meters in one zone; Enterprise Admins monitor the organisation across all zones.

| User type | Responsibility | What the Phase 1 area must show |
| --- | --- | --- |
| End-user | A customer consuming electricity. | Personal dashboard, bills, bill details, meter readings, alerts and profile/settings screens. |
| Zone Admin | Responsible for one geographical zone. | Zone dashboard, meter management, customer management, reports, alerts and zone settings. |
| Enterprise Admin | Top-level administrator for the provider. | Organisation dashboard, zones, meters, users, reports, alerts, audit logs and enterprise settings. |

### Core business relationships

- There is no public registration page. The Enterprise Admin creates zones and assigns Zone Admins; Zone Admins add customers.
- A meter belongs to exactly one customer and exactly one zone.
- A customer may own more than one meter.
- The same meter must never be associated with more than one zone.
- The End-user area represents one customer; the Zone Admin area represents one zone; the Enterprise area represents the whole organisation.

**PHASE 1 ROLE PREVIEW**

Use a temporary development role switcher to preview End-user, Zone Admin and Enterprise Admin areas. It is only a navigation/demo mechanism. Real authentication, sessions and enforced role/zone authorisation are Phase 2 work.

### How the three phases fit together

| Phase | Main outcome | What changes from the previous phase |
| --- | --- | --- |
| Phase 1 – Foundation | Pages, navigation, shared UI, PostgreSQL seed data and GET API integration. | Read-only prototype with all role areas. |
| Phase 2 – Behaviour and access | Real login, authorisation, CRUD, zone-scoped operations, CSV, reports and persisted notifications. | The application becomes operational and access-controlled. |
| Phase 3 – Depth and integration | Billing/payment workflows, live readings, automated alerts and integration capabilities. | The system gains deeper business processing and live operations. |

## 02. Phase 1 scope and boundaries

Phase 1 establishes the full application shell and page structure. Screens should look complete and use realistic data, but actions that change business data are not implemented yet.

| Build in Phase 1 | Do not build in Phase 1 |
| --- | --- |
| Separate Frontend MVC and Backend API projects; shared layouts; role-specific navigation; all required role pages; reusable UI components; PostgreSQL schema; EF Core migrations; seed data; GET endpoints; typed HttpClient API clients; tables, cards and charts; client/server display validation; loading, empty and error states; Git collaboration. | Real login/password verification; role-based blocking; real sessions; email delivery; create/update/delete operations; Google Maps; tariff-based bill calculation; payment processing; automatic alerts; continuous/live meter readings; CSV import/export; RabbitMQ; SignalR live processing; Dockerised capstone integration. |

### Read-only interaction model

- All business data shown by the application must come from Backend HTTP GET endpoints.
- Forms must be designed and validate user input, but submitting them must not insert or update database records.
- Buttons for later-phase actions may be shown as disabled or lead to a clearly labelled placeholder. They must not pretend that an email, payment or update occurred.
- Static seeded values are acceptable for previewing UI states only where the brief explicitly calls for a visual placeholder. Core tables and dashboards should use API data.
- The temporary role switcher is not authentication and must not be treated as a security feature.
### Technology mapping

| Responsibility | Phase 1 technology |
| --- | --- |
| Frontend pages and routing | ASP.NET Core MVC controllers and Razor Views (with progressive-enhancement Fetch + Razor Partial Views for DataTable search, filter, sort, and pagination) |
| Reusable UI | Razor Partial Views, View Components and shared helpers |
| Frontend-to-Backend calls | HttpClient through typed API-client services |
| Backend endpoints | ASP.NET Core Web API controllers |
| Database | PostgreSQL through EF Core and Npgsql |
| API contracts and UI models | C# DTOs and Frontend ViewModels |
| Charts | Chart.js |

## 03. Repository structure and architecture

Create one Git repository for the team. Keep Frontend and Backend as separate top-level folders. Both applications must be independently runnable.

```text
MDMS/
├── Frontend/
│   └── MDMS.Web/
│       ├── Controllers/    # MVC page controllers
│       ├── Views/          # Razor Views grouped by role/feature
│       ├── ViewModels/     # UI-specific models
│       ├── Services/
│       │   └── ApiClient/  # Typed HttpClient services
│       └── wwwroot/        # CSS, JS, images and libraries
├── Backend/
│   ├── MDMS.API/           # API controllers and middleware
│   ├── MDMS.Domain/        # Entities, enums and domain rules
│   ├── MDMS.Application/   # Read use cases, DTOs, interfaces
│   └── MDMS.Infrastructure/ # EF Core, PostgreSQL, repositories
├── Tests/                  # Test projects as solution grows
├── .gitignore
└── README.md
```

### Project responsibilities

| Project | What it owns in Phase 1 |
| --- | --- |
| Frontend / MDMS.Web | ASP.NET Core MVC, Razor Views, Bootstrap, JavaScript, Chart.js, ViewModels and typed HttpClient API clients. |
| Backend / MDMS.API | Read-only REST endpoints, request handling, response DTOs, dependency injection and API error handling. |
| Backend / MDMS.Domain | Core entities, enumerations and domain relationships/rules. |
| Backend / MDMS.Application | Read use cases, service/query interfaces and DTO contracts. |
| Backend / MDMS.Infrastructure | EF Core DbContext, PostgreSQL configuration, migrations, repository implementations and seed data. |


**DEPENDENCY RULE**

Controllers must not contain database query logic. The Frontend must not reference the Infrastructure project or connect to PostgreSQL. Keep dependencies directed toward Domain and Application.

### Expected request flow

```text
Browser -> Frontend MVC Controller -> Typed Frontend API Client (HttpClient) -> Backend API Controller -> Application query/service -> Infrastructure repository / EF Core -> PostgreSQL
```

```text
PostgreSQL records -> DTO -> JSON response -> Frontend ViewModel -> Razor View + Chart.js
```

## 04. Local configuration and engineering rules

The solution must be reproducible on another team member’s machine. Keep URLs and credentials configurable and document how to run both applications.

| Setting | Location | Expected approach |
| --- | --- | --- |
| Backend database connection | Backend/MDMS.API configuration | Read from local secrets or environment configuration. Do not commit real credentials. |
| Frontend API base URL | Frontend/MDMS.Web configuration | Use one configurable Backend base URL; do not hardcode localhost in multiple files. |
| Environment | Both applications | Use Development locally and document required settings. |
| Database migrations | Backend/MDMS.Infrastructure | Keep EF Core migrations in source control and explain how to apply them. |
| Seed data | Backend/MDMS.Infrastructure | Make seed generation repeatable and safe for a development database. |

- Use async/await for database and HTTP operations.
- Use DTOs for API request/response contracts and ViewModels for Frontend rendering.
- Keep API controllers thin; place read/use-case logic in Application services or queries.
- Use EF Core migrations for schema changes; do not manually alter a shared database without a migration.
- Return predictable responses for success, not found and server errors.
- Keep sample data and local configuration separate from production secrets.
- The Frontend obtains business data only through the Backend API.
### What the repository must enable

A developer should be able to clone the repository, configure PostgreSQL, apply migrations, start the Backend API, start the Frontend MVC application, and navigate all three role areas with seeded data. The two applications must run independently and communicate through the documented API contract.

## 05. Shared layout, navigation and reusable UI

Build the shared application shell once and reuse it across the three role areas. Change the navigation menu through role-specific menu configuration rather than duplicating the full layout.

### Shared application shell

- Header: MDMS product name, notification bell with a static unread count, working light/dark theme switch, language selector shown for layout only, and profile menu containing Profile, Settings and Logout.
- Sidebar: role-specific navigation items, active-page highlighting and collapsible behaviour on smaller screens.
- Profile & Settings: one shared page opened from the header for all three user types.
- Visual consistency: consistent page width, spacing, typography, buttons, tables and status colours.
| Role | Sidebar navigation |
| --- | --- |
| End-user | Dashboard; Bills & Payments; Meter Data; Alerts |
| Zone Admin | Dashboard; Meter Management; User Management; Reports & Analytics; Alerts; Settings |
| Enterprise Admin | Dashboard; Zone Management; Meter Management; User & Role Management; Reports & Analytics; Alerts; Audit Logs; Settings |

### Reusable components to implement

| Component | Expected behaviour and use |
| --- | --- |
| StatCard | Displays a value, label, optional hint or navigation link. Used across all dashboards. |
| DataTable | Configurable columns, search, sorting, pagination, loading/empty states, row actions and optional row selection. |
| StatusBadge | Consistent visual states such as Active, Deactivated, Pending, Paid, Overdue, Critical and Warning. |
| ChartCard + TimeRangeToggle | Chart container with title and Day/Week/Month/Year selector where relevant. |
| PageHeader | Page title, subtitle and action buttons in a consistent position. |
| Modal + ConfirmDialog | Reusable dialog and confirmation UI for actions that will become active in later phases. |
| Form fields | Reusable input, select, toggle and password fields with validation messages. |
| Tabs, Pagination, EmptyState, Loader/Skeleton, Toast | Small shared building blocks reused across modules. |

## 06. Authentication screens and utility pages

These screens are interface prototypes only. They prepare the application structure for Phase 2 authentication without implementing real identity or email workflows.

| Screen | Route | What to build in Phase 1 |
| --- | --- | --- |
| Login | /login | Email and password fields, show/hide password, remember-me checkbox, Forgot Password link and temporary development role links. |
| Forgot Password | /forgot-password | Email field and validation. On submit, display the Check Your Email screen; do not send an email. |
| Check Your Email | /check-email | Informational confirmation screen with resend and Back to Login controls. Resend is not functional. |
| Reset Password | /reset-password/{token} | New password and confirmation fields, password rules and matching validation. Do not validate a real token. |
| Password Updated | /password-updated | Confirmation screen with a route back to Login. |

### Utility and error pages

| Page/state | When it appears / expected behaviour |
| --- | --- |
| 404 Not Found | For an unknown Frontend route. |
| 500 Server Error | Shown when an unhandled error reaches the MVC error handler. |
| Maintenance | A designed page reachable through a known maintenance route. |
| Access Denied | A designed utility page for the Phase 2 authorisation flow; Phase 1 can open it directly. |
| Loader / Skeleton | Reusable loading UI while the Frontend waits for API responses. |
| Empty State | Shown when an API returns no rows for a list, table or chart. |
| Error State | Shown when the Backend API is unavailable or returns an error; provide retry/navigation where appropriate. |

### Form and navigation behaviour

- Every visible form must have labels, suitable input types, required-field indicators and validation messages.
- Password fields need show/hide behaviour. Confirm-password fields must validate that both values match.
- Date and select controls should show sensible initial values and validation feedback.
- Submit buttons may show local validation results, but must not create or update database records.
- Every page must be reachable from its role sidebar or a relevant page action. The active sidebar item must match the current page.
- The sidebar must collapse or adapt for smaller screens. Keep page titles, action placement, table layout and spacing consistent.

**IMPORTANT**

Do not implement real access control, real session handling, email sending, database writes, payment processing or live updates in Phase 1.

## 07. End-user area – pages to build

The End-user is a customer consuming electricity. This area focuses on personal consumption, bill visibility, meter readings and notifications.

| Page | Required content and behaviour |
| --- | --- |
| Dashboard | Welcome banner with customer name, today’s date and zone. Show last-synced time and source meter number. |
| Dashboard cards | Current consumption (kWh); this month’s bill and due date; outstanding balance; last payment and paid-on date. |
| Consumption overview | Chart views for Day (24 hourly values), Week (7 daily values), Month (week 1 to week 5) and Year (12 months). The time-range control changes the displayed series. |
| Quick actions | Pay Bill; View Bill History; View Detailed Usage; Manage Notifications. Each action navigates to its corresponding page. |
| Bills & Payments | Show all bills since joining, latest first. Columns: month, amount, due date, status (Pending/Paid/Overdue), and View or Pay action. Provide pagination and status filtering. |
| Bill Details | Show billing month, total, due date and status; include a daily date, reading, consumption and cost breakdown table. Print must work. Download PDF and Pay Now may be visible but inactive. |
| Meter Data | Provide date range and Day/Week/Month selector, line chart comparing previous and current periods, legend, and table of date, reading, difference and notes. |
| Alerts & Notifications | List bill generated, payment due soon, payment received, high consumption and maintenance items. Unread items stand out; provide All and Unread filters. |
| Profile & Settings | Three tabs: Profile (name, email, phone); Security (current, new and confirm password); Notifications (email and SMS toggles). |


**END-USER PHASE 1 BOUNDARY**

Display seeded bills and payment information only. Do not calculate a tariff-based bill or process a payment in this phase.

## 08. Zone Admin area – pages to build

The Zone Admin handles meters and customers inside one assigned zone. In Phase 1, show the selected development zone’s data. Do not show a zone selector or cross-zone comparison.

| Page | Required content and behaviour |
| --- | --- |
| Dashboard | Three StatCards: active meters; average usage, comparing this month with the average; pending alerts. Show a zone consumption chart with Week and Month views. Add Meter and Generate Report buttons navigate to their screens. |
| Meter Management | Table columns: meter ID, owner, status and last reading. Row actions: View Details, Edit, Activate or Deactivate. Include search, status filter and pagination. Add Meter opens a validated form. Do not show a zone column. |
| Meter Details | Show meter ID, owner, address, status, installed date, tariff category and last reading. Include usage chart and recent-readings table. |
| User Management | List customers in this zone with ID, name, email, phone, number of meters and status. Include search and row actions. View opens customer details and the customer’s associated meters. |
| Reports & Analytics | Energy usage trend line chart, date-range filter, meter filter and summary table. Generate Report button opens the report flow. |
| Alerts | Zone alert table with severity and status filters. |
| Settings | Show thresholds for high consumption, low consumption, abnormal reading frequency and inactive-meter duration. Include notification channel toggles. |


**KEEP THESE MODULES DISTINCT**

User Management is about the customer as a person. Meter Management is about the device. Keep the pages separate and link customer details to their associated meters.

## 09. Enterprise Admin area – pages to build

The Enterprise Admin monitors the organisation across every zone. This area provides organisation-wide dashboards, management screens and configuration views.

| Page | Required content and behaviour |
| --- | --- |
| Dashboard | StatCards: total zones, total meters across all zones and critical alerts. Bar chart for average consumption per zone. Recent critical-alert list with link to Alerts. |
| Zone Management | Table: zone ID, zone name, assigned admin, total meters and status. Row actions: View, Edit, Activate or Deactivate. Add Zone form includes name, admin, location, pincode and description. |
| Zone Details | Zone summary cards and tabs for its meters and users. |
| Meter Management | Reuse the meter table with an additional zone column and a zone filter. Include a consumption-by-zone chart. |
| User & Role Management | Tabs for Admins and Consumers. Show ID, name, email, role, zone and status. Donut chart of active/deactivated users with year selector. Enterprise views users but does not add customers. |
| Reports & Analytics | Compare consumption between zones using a grouped bar chart and period filter. |
| Alerts | Show alerts from all zones, including a zone column and filters. |
| Audit Logs | Show log ID, timestamp, user, action, resource and status. Include filters for user, status and date. |
| Settings & Configuration | Show data-retention period, auto-logout policy, audit-log retention, time zone, default language, currency (for example INR) and notification defaults. |


**ENTERPRISE RESPONSIBILITY**

The Enterprise Admin manages zones and views users. Customer creation is performed by the Zone Admin. Do not provide an Add Customer action in the Enterprise interface.

## 10. PostgreSQL data model and seed data

PostgreSQL replaces the JSON Server approach. The Frontend requests data from the Backend API; the Backend uses EF Core and Npgsql to retrieve records from PostgreSQL. Do not assemble all records only in the browser.

| Entity / table | What it stores |
| --- | --- |
| Users | Enterprise Admins, Zone Admins and customers: role, zone association, name, email, phone and status. |
| Zones | Zone ID, name, location, pincode, description, assigned admin and status. |
| Meters | Meter ID, exactly one owner, exactly one zone, status, last reading, installed date and tariff category. |
| MeterReadings | Meter, reading value, reading timestamp and source/notes. |
| Bills + BillDays | Monthly bill amount, due date, status and daily readings/consumption/cost breakdown. |
| Alerts + Notifications | Zone alerts and customer notifications, type/severity, status, timestamp and read/unread state. |
| AuditLogs | Who did what, to which resource, when and with what result. |
| ZoneSettings + EnterpriseSettings | Zone alert thresholds and Enterprise policies/localisation. |
| UserNotificationPreferences | Email and SMS preference values shown in the shared Profile & Settings page. |

### Minimum seed-data volume

| Data item | Minimum seed requirement |
| --- | --- |
| Zones | At least 4 zones. |
| Zone Admins | One assigned admin per zone. |
| Customers | At least 12 customers in each zone (at least 48 total). |
| Meters | Every meter has one owner and one zone; some customers own multiple meters. |
| Bills | At least 12 months per customer, with Paid, Pending and Overdue examples. |
| Readings | Daily readings for every month of at least one customer, plus hourly readings for at least one day. |
| Alerts / Notifications / Audit logs | At least 20 alerts, 15 notifications and 30 audit-log entries. |


**SEED DATA APPROACH**

Generate data using a repeatable C# seed routine or a separate seed-data script. Keep the generator in the repository. Data must be realistic, internally consistent and safe to recreate in a development database.

## 11. Backend API and Frontend integration

Phase 1 uses read-only GET APIs. Keep the API contract stable and typed so Phase 2 can add write operations without changing the overall Frontend/Backend boundary.

| Feature | Suggested GET endpoint |
| --- | --- |
| Zones | GET /api/zones • GET /api/zones/{id} |
| Customers | GET /api/customers • GET /api/customers/{id} |
| Meters | GET /api/meters • GET /api/meters/{id} |
| Readings | GET /api/meters/{id}/readings |
| Bills | GET /api/bills • GET /api/bills/{id} |
| Alerts | GET /api/alerts |
| Notifications | GET /api/notifications |
| Audit Logs | GET /api/audit-logs |
| Settings | GET /api/settings/zone • GET /api/settings/enterprise |
| Dashboard data | GET /api/dashboard/end-user • GET /api/dashboard/zone • GET /api/dashboard/enterprise |

### Integration rules

- Frontend page controllers call typed API-client services using HttpClient. Do not put raw HTTP calls inside Razor Views.
- Backend API controllers call Application read services/queries. They must not contain EF Core query code directly.
- Infrastructure implements database access through EF Core and PostgreSQL.
- Return DTOs designed for the API consumer; do not expose EF Core entities directly.
- Use consistent not-found and server-error responses. Display a loading state while calls are in progress and an empty state when there are no records.
- Phase 1 endpoints are GET-only. POST, PUT, PATCH and DELETE operations are introduced in Phase 2.
### Example Frontend route to API mapping

| Frontend page route | Backend API |
| --- | --- |
| /user/dashboard | GET /api/dashboard/end-user |
| /zone/meters | GET /api/meters?scope=zone |
| /enterprise/zones | GET /api/zones |
| /user/bills/{billId} | GET /api/bills/{id} |


**END-TO-END DATA PATH**

A page should demonstrate the complete path: Razor page → MVC controller → typed HttpClient → Web API → Application query → EF Core → PostgreSQL → DTO/JSON → ViewModel → Razor page.

## 12. Git collaboration and team ownership

Use one GitHub repository per team. Work insmall branches and use pull requests so changes to the Frontend, Backend and shared API contracts can be reviewed before merging.

- Add all team members as repository collaborators.
- Do not work directly on main. Create focused branches such as feature/frontend-enduser-dashboard or feature/backend-meter-read-api.
- Open a pull request for each branch and have at least one teammate review it before merging.
- Commit small and often with clear messages. Every member must have meaningful commits.
- Pull the latest main before starting work each day and resolve conflicts carefully.
- Keep Frontend-only changes inside Frontend/ and Backend-only changes inside Backend/ unless a coordinated contract change is required.
- Update README when setup commands, ports, environment variables or migrations change.
### Suggested ownership for a three-person team

| Member focus | Initial ownership | Shared responsibility |
| --- | --- | --- |
| Member A | Frontend shared layout and End-user pages. | Review Backend API contracts; help with Zone and Enterprise pages. |
| Member B | Backend Domain, Application, Infrastructure and PostgreSQL. | Review Frontend integration; help implement APIs for all roles. |
| Member C | Backend API endpoints and Frontend Zone/Enterprise integration. | Help seed data, charts, API integration and end-to-end verification. |

### Code standards

- Use clear, consistent C# naming conventions and keep types explicit.
- Keep controllers thin; place use-case logic in Application services/queries.
- Use DTOs for API requests/responses and ViewModels for Frontend pages.
- Use async/await for database and HTTP I/O.
- Keep configuration and connection strings out of source control; commit a safe appsettings example where appropriate.
- Keep API URLs configurable in Frontend settings and document migration commands.

**TEAM LEARNING EXPECTATION**

By the end of the project, every member should have worked on all three user types. Rotate ownership across phases so the team understands the complete application.

## 13. Phase 1 delivery schedule and presentation

The Phase 1 work window is fixed to 2–3 December 2026. The team should prioritise a working end-to-end path early, then complete the role pages and shared UI.

| Date | Development focus | Expected output |
| --- | --- | --- |
| Wednesday, 2 December | Repository and solution setup; Frontend MVC project; Backend project layers; PostgreSQL connection; initial migration; shared application shell; initial entities and seed-data foundation. | Both applications start independently; initial database schema exists; shared header/sidebar and role navigation are in place. |
| Thursday, 3 December – before presentation | Complete core seed data; GET endpoints; typed Frontend API clients; finish End-user, Zone Admin and Enterprise pages; reusable components; forms and validation; loading/empty/error states; integration and responsive fixes. | All required pages are navigable and display API-backed seeded data. README and demo flow are ready. |
| Thursday, 3 December – afternoon | Phase 1 presentation and walkthrough. Demonstrate the three role areas, data flow, database relationships and application structure. |

### Presentation walkthrough

- Open the application and demonstrate the shared header, sidebar, theme switch and responsive navigation.
- Use the temporary role switcher to enter the End-user area and show the dashboard, bills, meter data and alerts. • Enter the Zone Admin area and show the zone dashboard, meter management, user management, reports and settings.
- Enter the Enterprise area and show the organisation dashboard, zones, meters, users, reports, alerts, audit logs and settings.
- Show that the Frontend obtains data from Backend GET endpoints and that PostgreSQL contains the seed records.
- Explain the folder structure, one shared component, one API client, one API endpoint and one EF Core entity relationship.
### What the reviewers will look for

| Area | Expected evidence |
| --- | --- |
| Navigation and completeness | Every required page opens and is reachable from the sidebar or a relevant page action; all three user areas are represented. |
| Architecture | Frontend and Backend are separate; the API boundary is respected; PostgreSQL is accessed through EF Core. |
| Code structure | Sensible project responsibilities, typed DTOs/ViewModels and no duplicated full layouts. |
| Reusable components | StatCards, tables, status badges, chart cards, forms and dialogs are reused consistently. |
| Look and feel | Consistent styling, working theme, loading/empty/error states and smaller-screen usability. |
| Data quality | Seed records are realistic and respect meter/customer/zone relationships. |
| Teamwork and understanding | Branches, pull requests, reviews and meaningful commits; each member can explain their contribution and make a small change. |

## 14. How Phase 1 prepares the next phases

Phase 1 should create a stable foundation rather than prematurely implementinglater-phase business logic. Keep the data model, API contracts and project boundaries ready to extend.

| Capability | Phase 1 treatment | Later phase |
| --- | --- | --- |
| Authentication and access | Login and password-related screens are UI-only; temporary role switcher previews areas. | Phase 2 implements real Identity login, sessions, roles and zone access enforcement. |
| Create/update/delete | Forms and actions are visible and validate locally; no persistence. | Phase 2 implements CRUD and business rules. |
| Email and password reset | Show confirmation UI only; no email is sent. | Phase 2 implements email delivery and reset workflow. |
| Maps and CSV | Do not implement map integration or CSV import/export. | Phase 2 scope. |
| Billing and payments | Display seeded bill/payment history; no tariff calculation or payment processing. | Phase 3 scope. |
| Live readings and automatic alerts | Display seeded readings and alert records; no continuous ingestion or automatic alert engine. | Phase 3 scope. |
| RabbitMQ and SignalR | Do not implement live command processing or messaging integration. | Advanced Phase 3 integration scope. |

### Phase 1 handover into Phase 2

Keep the repository clean, migrations reproducible, API contracts documented and seed generation repeatable. Phase 2 should be able to add authentication, write endpoints and access enforcement on top of the existing architecture without rebuilding the Frontend/Backend boundary.


**FINAL PRODUCT EXPECTATION**

At the end of Phase 1, MDMS should feel like one coherent application: the three role areas are navigable, the pages contain the specified information, reusable UI is consistent, and the Frontend reads realistic data from PostgreSQL through the Backend API. Business data remains unchanged by user actions.

