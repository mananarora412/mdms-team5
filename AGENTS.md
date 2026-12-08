# AGENTS.md — MDMS Monorepo

## Project architecture and active scope

MDMS (Meter Data Management System) is a full-stack monorepo with two separate frontends consuming one shared ASP.NET Core Web API and PostgreSQL database (accessed through EF Core). Use `MDMS` throughout as the application name.

```text
MDMS/
├── backend/          # Shared ASP.NET Core Web API (MDMS.Domain, MDMS.Application, MDMS.Infrastructure, MDMS.API)
├── frontend-react/   # Vite + React + TypeScript frontend
├── frontend-razor/   # ASP.NET Core MVC + Razor Views frontend (MDMS.Web)
├── docs/             # Shared requirements, design system, data model, execution plans, baseline
└── references/       # Historical UI/component reference materials (read-only)
```

- **`backend/`** (`http://localhost:5175` / `https://localhost:7218`): Shared ASP.NET Core Web API using PostgreSQL, Npgsql, and EF Core. Preserves the `MDMS.Domain` → `MDMS.Application` → `MDMS.Infrastructure` → `MDMS.API` layered separation.
- **`frontend-razor/`** (`http://localhost:5180` / `https://localhost:7180`): ASP.NET Core MVC + Razor Views (`MDMS.Web`). Must have no direct database access; consumes the shared backend exclusively through typed `HttpClient` services configured via `ApiSettings:BaseUrl`.
- **`frontend-react/`** (`http://localhost:5173`): Vite + React + TypeScript frontend. Consumes the shared backend via Axios (`VITE_API_BASE_URL`), with SignalR (`/hubs/mdms`) planned in `M09` and polling fallback.
- **Active phase:** **Phase 3 (Depth, Integration & Operational Workflows)** is the active development phase. Phase 2 authentication, authorization, CRUD, server-side tables, charts, maps, and PDF/CSV exports are complete and preserved.

## Phase 2 to Phase 3 transition

- Phase 2 is complete across `backend/`, `frontend-react/`, and `frontend-razor/`. JSON Server and demo identity fallbacks are retired and must not be reintroduced.
- Both `frontend-react/` and `frontend-razor/` must maintain **functional parity** for applicable Phase 3 features while consuming the **same shared ASP.NET Core Web API**.
- All business rules, tariff calculations, payment verification, alert evaluation, and authorization remain centralized in the shared backend; never implement divergent frontend-specific business rules.
- Coordinate shared contract, schema, and `apiClient`/`MdmsApiClient` updates through `docs/PHASE_3_FOUNDATION_DESIGN.md` and `docs/requirements/PHASE_3_DECISIONS.md` before parallel implementation.

## Documentation responsibilities

- `docs/requirements/PHASE_3_DECISIONS.md`: Approved project-level decisions and conflict resolutions.
- `docs/PHASE_3_FOUNDATION_DESIGN.md`: Approved target Phase 3 architecture and foundation contracts.
- `docs/DATA_MODEL.md`: Currently implemented PostgreSQL / EF Core database schema.
- `docs/API_CONTRACTS.md`: Currently implemented API endpoints and contracts.
- `docs/PHASE_3_BASELINE.md`: Historical M01 readiness audit snapshot (preserved unchanged).
- `docs/requirements/MDMS_PHASE_3_EXECUTION_PLAN.md`: Authoritative task ownership, dependencies, and gates.

## Context routing and reference documents

Read only the relevant requirement sections and supporting documents for your assigned task—do not read every document or scan the entire repository.

| Focus Area | Primary References |
|---|---|
| **Phase 3 decisions & baseline** | `docs/requirements/PHASE_3_DECISIONS.md`, `docs/PHASE_3_BASELINE.md`, `docs/PHASE_3_FOUNDATION_DESIGN.md` |
| **Backend & Worker implementation** | `docs/requirements/dotnet/MDMS_DOTNET_PHASE_3_REQUIREMENTS.md`, `docs/requirements/react/PHASE_3_REQUIREMENTS.md`, `docs/BACKEND.md`, `docs/DATA_MODEL.md` |
| **React implementation** | `docs/requirements/react/PHASE_3_REQUIREMENTS.md`, `docs/requirements/react/PHASE_2_REQUIREMENTS.md`, `frontend-react/AGENTS.md` |
| **Razor implementation** | `docs/requirements/dotnet/MDMS_DOTNET_PHASE_3_REQUIREMENTS.md`, `docs/requirements/PHASE_3_DECISIONS.md`, `docs/DOTNET_MVC_SHARED_UI.md` |
| **Shared auth & security** | `docs/requirements/dotnet/MDMS_DOTNET_PHASE_2_REQUIREMENTS.md` (§§03–05), `docs/PHASE_3_FOUNDATION_DESIGN.md` |
| **API integration & contracts** | `docs/API_CONTRACTS.md`, `docs/API_CONVENTIONS.md`, `docs/PHASE_3_FOUNDATION_DESIGN.md`, `backend/README.md` |
| **UI & shared components** | `docs/DESIGN_SYSTEM.md`, `docs/COMPONENTS.md`, `docs/DOTNET_MVC_SHARED_UI.md` |
| **Task ownership & gates** | `docs/requirements/MDMS_PHASE_3_EXECUTION_PLAN.md` |
| **Local setup & baseline** | `README.md`, `backend/README.md`, `docs/PHASE_3_BASELINE.md` |

## Instruction hierarchy and conflict handling

1. **Explicit task instructions** define the assigned work and scope.
2. **Project-level Phase 3 decisions** (`docs/requirements/PHASE_3_DECISIONS.md`) resolve conflicts between the React and .NET Phase 3 briefs.
3. **Phase 3 requirements** (`MDMS_DOTNET_PHASE_3_REQUIREMENTS.md`, `PHASE_3_REQUIREMENTS.md`) govern functional scope; **Phase 2 requirements** remain applicable to retained functionality unless superseded.
4. **Unified Phase 3 execution plan** (`docs/requirements/MDMS_PHASE_3_EXECUTION_PLAN.md`) governs task IDs, ownership, dependencies, and gates.
5. **Technical documentation** (`docs/`) and application instructions (`frontend-react/AGENTS.md`) define established conventions.
6. **Existing implementation** provides the factual basis for current behavior.

If instructions, requirements, documentation, or implementation materially conflict, report the inconsistency and ask for clarification rather than silently resolving it or altering agreed shared contracts independently.

## Backend conventions

- Keep API controllers thin; place use-case orchestration and business validation in `MDMS.Application` and persistence in `MDMS.Infrastructure`.
- Reuse existing backend services (`IAuditWriter`, `DocumentExportService`, `SmtpEmailService`, `SettingsWriteService`, `AnalyticsReadService`, `DashboardReadService`) and shared `PagedQuery`/`PagedResult` contracts rather than duplicating logic.
- Background jobs and `MDMS.Worker` handlers must use system-level service boundaries rather than calling HTTP-scoped `ICurrentUserService.GetRequiredUser()`; use `ActorUserId = null` on `AuditEntry` for system-initiated actions.
- Use request/response DTOs; never expose EF Core entities directly from API endpoints.
- Use `async`/`await` for all database, HTTP, broker, and notification operations.
- Author all schema changes as EF Core migrations in `MDMS.Infrastructure/Migrations/` (Manan owns migrations).
- Return consistent validation and error responses (`ProblemDetails` / `ValidationProblemDetails`).
- Perform filtering, sorting, pagination, and aggregation server-side in PostgreSQL.
- Preserve existing entity relationships, composite owner-zone integrity, and financial records (`Bills`, `BillDays`, `PaymentTransactions`); no hard deletes of historical financial data. Follow `PHASE_3_DECISIONS.md` §6 for development-stage synthetic seed evolution vs. operational data preservation.
- Use database transactions, unique constraints, and concurrency handling where required (e.g., billing generation, payments, alert deduplication, command claiming).

## Authentication and security conventions

> [!NOTE]
> **Phase 2 Auth Baseline:** Phase 2 **M02** integrated the unified ASP.NET Core Identity schema (`User : IdentityUser<int>`), Phase 2 **M03** implemented `POST /api/auth/login`, `GET /api/auth/me`, `POST /api/auth/logout`, JWT Bearer validation, and strict `Jwt` startup validation, and Phase 2 **M04** enforced default-deny authorization (`FallbackPolicy`), named role policies (`MdmsPolicies`), database-backed per-request current-user resolution (`ICurrentUserService` / `CurrentUserService`), and resource-level scoping across all 57 business `GET` endpoints.

- **Default-deny authorization:** `AuthorizationOptions.FallbackPolicy` requires an authenticated user with a valid MDMS role (`EnterpriseAdmin`, `ZoneAdmin`, `Consumer`) on every endpoint unless `[AllowAnonymous]` is explicitly applied (`POST /api/auth/login`, `POST /api/auth/logout`, or webhook endpoints authenticated via HMAC). All Phase 3 mutation and query endpoints must apply explicit `[Authorize(Policy = ...)]` attributes and enforce resource scope in application/infrastructure services.
- **Database-backed current-user resolution:** On every authenticated request, `JwtBearerEvents.OnTokenValidated` resolves `(UserId, Status, ZoneId, Role)` from PostgreSQL once per request via `CurrentUserService`, rejects deleted/inactive accounts (`401`), rejects missing/invalid role assignments or zone-less `ZoneAdmin` accounts (`403`), synchronizes the authoritative `"role"` claim, and caches `CurrentUserContext` for the request lifetime.
- **Scope-before-query & scope-before-aggregation:** Never trust client-supplied `userId`, `role`, or `zoneId`. Services must resolve `ICurrentUserService` and apply zone/owner predicates in EF Core before filtering, searching, sorting, counting, paginating, or aggregating.

- **Unified Identity user model:** `User` in `MDMS.Domain` inherits directly from `IdentityUser<int>`, mapped to the single `Users` table with `Id` mapped to the `UserId` column, `Email` as the login username, and `PhoneNumber` mapped to `Phone`. Direct inheritance from `IdentityUser<int>` (`Microsoft.Extensions.Identity.Stores`) in `MDMS.Domain` is an accepted pragmatic architectural trade-off; keep `UserManager`, `RoleManager`, and `MdmsDbContext` within `MDMS.Infrastructure` and never expose Identity entities or internal security properties (`PasswordHash`, `SecurityStamp`, `ConcurrencyStamp`, lockout/token fields) in public DTOs or API responses.
- **Single persistent user record:** Maintain one persistent `Users` record per account. Never create a separate authentication user table, linked authentication profile, or parallel password store.
- **Authoritative Identity roles & single-role invariant:** ASP.NET Core Identity roles (`EnterpriseAdmin`, `ZoneAdmin`, `Consumer`) are the single authoritative source of role assignments. Every MDMS user must have **exactly one effective role**, enforced at both the database level (`UQ_AspNetUserRoles_UserId` unique index on `AspNetUserRoles.UserId`) and application/infrastructure level (`SingleRoleAssignmentService`).
- **MDMS account status conventions:** Retain MDMS `Status` (`Active`, `Deactivated`, `Pending`) and `UserStatusHistories` as business lifecycle data on `User`, kept distinct from Identity security lockout, email confirmation, and initial password setup.
- Use **JWT Bearer authentication** (implemented in M03; extended to all business endpoints in M04) for protected API access; validate signature, issuer, audience, expiry, and required claims (`sub` positive integer, `role` valid MDMS role) on every protected request, with a 30-second clock skew and strict `Jwt` configuration validation on startup (`Jwt:Issuer`, `Jwt:Audience`, `Jwt:SigningKey` >= 32 chars, `Jwt:AccessTokenLifetimeMinutes` > 0).
- **Current-user resolution & authentication vs. authorization:** Resolve the authenticated `UserId` exclusively from the validated `sub` JWT claim (`JwtRegisteredClaimNames.Sub`), then query PostgreSQL for current `Status == "Active"`, authoritative Identity role, and `ZoneId`/`ZoneName` (`/api/auth/me` and M04+ endpoints). Treat JWT `role` claims as authentication metadata only—never as permanently authoritative over current database state, and never trust client-supplied `userId`, `role`, or `zoneId`.
- **Stateless logout semantics:** `POST /api/auth/logout` is stateless; frontends must discard the access token and clear session state. Short-lived JWTs remain valid until `ExpiresAtUtc`, while `/api/auth/me` (and M04 endpoints) reject deactivated/deleted accounts immediately.
- Enforce role, zone, and customer authorization on the backend:
  - **Enterprise Admin:** organization-wide access subject to policy (no Add Customer action).
  - **Zone Admin:** restricted to their assigned zone.
  - **End-user:** restricted to their own records.
- No public registration. Deactivated accounts cannot authenticate or perform protected operations (enforce current account status even for already-issued tokens).
- Never trust client-supplied role, user, or zone identifiers as proof of authorization. Apply authorization scope before fetching, counting, filtering, aggregating, exporting, or modifying records.
- Never commit or log passwords, JWTs, reset tokens, signing keys, SMTP credentials, or other secrets.
- **Account provisioning decision (Project-level):** Both React and Razor use the shared ASP.NET Core Identity backend to generate secure, expiring, single-use account setup links when administrators provision accounts within their authorized scope. Users set their own password via the setup link; no plaintext, temporary, or reusable passwords are sent via email. This project-level decision intentionally follows the more secure .NET requirement (`MDMS_DOTNET_PHASE_2_REQUIREMENTS.md` §05) over `PHASE_2_REQUIREMENTS.md` §3.3 and was implemented in Phase 2 `M08`. Future agents should follow this approach and not flag the discrepancy as an unresolved blocker.

## React conventions

- **Retained Phase 1 conventions:** Feature-based folder structure (`auth`, `end-user`, `zone`, `enterprise`), centralized routing in `src/app/routes.tsx`, shared `AppLayout` and reusable UI components (`src/shared/components/`), shared Axios client (`src/services/http.ts`) and typed feature services (no raw HTTP calls inside JSX), strict TypeScript typing (avoid `any`), and existing semantic design tokens (`src/styles/globals.css`).
- **Phase 3 conventions:**
  - Configure backend base URL via `VITE_API_BASE_URL` in `src/services/http.ts` with the shared authenticated Axios client (`apiClient`: Bearer token attachment for `API_BASE_URL` only, `ProblemDetails`/`ValidationProblemDetails` normalization into `ApiError`, and single-flight `401` session invalidation excluding `/api/auth/login` and `/api/auth/logout`).
  - Use authenticated session identity (`AuthProvider`/`useAuth` validated via `GET /api/auth/me`) and enforce `RequireAuth` (with `MdmsRole` checks) and `PublicOnlyRoute` in `src/app/routes.tsx`.
  - Align feature types with backend numeric IDs and DTOs in `src/shared/types/api.ts` (`AuthUserDto`, `PagedQuery`, `PagedResult<T>`, `toDataTablePage`, `ApiError`); use server-side `/paged` endpoints and URL query state (`useSearchParams`) where required.
  - Connect live updates through the shared SignalR client (`M09`) with bounded polling fallback when disconnected; never calculate tariffs, evaluate alert rules, or verify payments in the browser.
  - Provide consistent loading, empty, error, field-validation, pending-submit, and toast feedback.

## Razor conventions

- **MVC & API boundary:** Use MVC controllers, typed ViewModels, and Razor Views. Consume the backend exclusively through the typed `HttpClient` boundary (`IMdmsApiClient` / `MdmsApiClient` for protected business calls; `IAuthApiClient` / `AuthApiClient` for `/api/auth/*` without bearer injection) configured via `ApiSettings:BaseUrl`. Never access the database directly or make raw HTTP calls inside Razor Views.
- **Cookie authentication & token storage:** Razor uses ASP.NET Core Cookie Authentication (`MDMS.Auth`, `HttpOnly`, `SameSite=Lax`, `SecurePolicy.Always` outside Development, `SlidingExpiration=false`) storing the backend JWT (`access_token`, `expires_at`) inside the Data-Protected `AuthenticationTicket`. `CookieAuthenticationEvents.OnValidatePrincipal` validates expiry and calls `GET /api/auth/me` to keep role, zone, and active status synchronized with PostgreSQL.
- **Shared authenticated `HttpClient`:** `MdmsBearerTokenHandler` retrieves `access_token` from the protected cookie ticket, verifies expiry, attaches `Authorization: Bearer <accessToken>` only to requests targeting the configured `ApiSettings:BaseUrl` origin, and signs out the local cookie session on `401 Unauthorized` (keeping JWTs out of Razor markup, URLs, and logs).
- **Current-user identity & authorization:** Inject `ICurrentUserAccessor` (`Services/Auth/ICurrentUserAccessor.cs`) to read the authenticated `UserId`, `FullName`, `Email`, `Role`, `ZoneId`, `ZoneName`, and `Status`. Default-deny `FallbackPolicy` is active; apply `[Authorize(Policy = MdmsPolicies.*)]` on protected controllers and never use demo identities or query-string `userId`/`role`/`zoneId` as the authenticated identity.
- **Antiforgery & ownership:** Use `[ValidateAntiForgeryToken]` on all state-changing `POST` actions (including `/login` and `/logout`). Manan owns auth, shared API infrastructure (`AccountController`, `Services/Auth/*`, `Services/ApiClient/*`), and Enterprise Admin workflows (`M11`–`M12`); Aroma owns Zone Admin workflows (`A04`–`A05`); Sai Varsha owns End-user and payment/notification workflows (`S03`–`S04`).
- **Shared UI & Async Tables (Mandatory):** Reuse existing layouts, partials, and `docs/DOTNET_MVC_SHARED_UI.md` contracts. All filterable, searchable, sortable, or paginated `DataTable` instances must use the shared asynchronous table mechanism (`wwwroot/js/mdms-data-table.js`, `Components/_AsyncTableRegion`, and `X-MDMS-Table-Partial: 1` controller responses). Keep table operations backend-driven, support full-page GET fallback, preserve scope/URL history state, never write page-specific async table scripts, and preserve auto-apply filter behavior without reintroducing manual Apply buttons.
- **UI & Visual Parity (Mandatory):** Replicate the exact visual design, copper/mineral palette, Geist typography, spacing, and light/dark theme behavior of `frontend-react/` using Bootstrap, Razor partials/View Components, CSS tokens, and Chart.js. Preserve existing working Razor pages and Phase 2 functionality during Phase 3 integration.

## Shared UI and design conventions

- Reference `docs/DESIGN_SYSTEM.md` and `docs/COMPONENTS.md` (React) or `docs/DOTNET_MVC_SHARED_UI.md` (Razor) before building or modifying UI.
- Reuse existing shared components and inspect their actual contracts; update `docs/COMPONENTS.md` or `docs/DOTNET_MVC_SHARED_UI.md` in the same task whenever a shared component's public API or behavior changes.
- Preserve light/dark themes, accessibility, and responsive behavior. Do not redesign existing pages as part of Phase 2 functional implementation unless required.

## Team ownership and agent workflow

`docs/requirements/MDMS_PHASE_3_EXECUTION_PLAN.md` is the authoritative source for task IDs, dependencies, gates, and ownership:

- **Manan:** Shared architecture, EF Core migrations, shared API/event/service contracts, `MDMS.Worker` & RabbitMQ, bulk meter commands, reading simulator & ingestion, billing & tariff engine, Razorpay Test Mode & payment integrity, SMS transport, SignalR infrastructure, Enterprise policies & audit, Enterprise Admin UI in both frontends, Neon migration, and deployment (`M01`–`M15`).
- **Aroma:** Automated alert engine, data/audit retention services, Dockerfiles & Docker Compose, Zone Admin UI in both frontends, and Zone/container acceptance (`A01`–`A06`).
- **Sai Varsha:** Automated notification orchestration, payment history & PDF receipts, End-user UI & Razorpay Checkout in both frontends, and End-user acceptance (`S01`–`S05`).

Every agent task must:
1. Identify its assigned task ID and verify prerequisite dependencies/gates.
2. Inspect only relevant files and contracts; respect shared-file ownership and coordinate overlapping changes.
3. Preserve teammates' work; avoid speculative implementation, unrelated refactoring, and independent changes to agreed business rules or shared interfaces.
4. Update `docs/API_CONTRACTS.md`, `docs/DATA_MODEL.md`, `docs/COMPONENTS.md`, or `docs/DOTNET_MVC_SHARED_UI.md` in the same task when relevant implemented contracts change.
5. Run applicable build, lint, type-check, and test commands; verify runtime behavior where applicable.
6. Report changed files, verification results, and blockers, and stop when assigned acceptance criteria are satisfied.

## Phase 3 scope boundaries

- Follow `docs/requirements/PHASE_3_DECISIONS.md` for all conflict resolutions (official slab tariff default + fixed-rate alternative; Razorpay Test Mode + internal mock provider; 4-rule automated alerts; in-app/email/SMS notifications; RabbitMQ + `MDMS.Worker`; SignalR + polling fallback; Docker Compose; Neon PostgreSQL deployment).
- Keep all secrets (DB connection strings, JWT signing keys, SMTP, Razorpay keys, SMS credentials, internal Worker-to-API secrets) environment-driven and outside source control.
- Never use real-money payment keys or send unsolicited messages to unverified recipients.
- Do not introduce cloud-provider-specific hosting dependencies before `M14`.

## Git, database, and security safeguards

- Do not commit, push, merge, rebase, reset, or switch branches automatically unless explicitly instructed.
- Do not perform destructive Git or database operations (dropping/resetting shared databases or rewriting migration history) without explicit approval. Use separate local databases and configured user-secrets/environment variables.
- Do not commit generated build artifacts (`node_modules/`, `dist/`, `bin/`, `obj/`), `.env` files with real keys, or temporary verification code.
- Do not modify historical reference materials (`references/`, `backend/MDMS.Infrastructure/Database/`) directly.

## OpenAPI / Swagger Documentation Standards

- Every new or modified API endpoint must have accurate OpenAPI documentation as part of the same implementation task.
- Update Swagger documentation whenever endpoint contracts, validation, authorization, filters, request schemas, or response schemas change.
- Follow the centralized OpenAPI architecture in `backend/MDMS.API/OpenApi/` (`AddMdmsOpenApi()` / `UseMdmsOpenApi()`, `MdmsOpenApiDocumentTransformer`, `MdmsOpenApiOperationTransformer`, `MdmsOpenApiSchemaTransformer`, and `MdmsEndpointDocumentationCatalog`).
- Keep Swagger-specific configuration and detailed documentation separate from controllers and business logic; controllers should only carry standard ASP.NET Core routing, authorization, binding, and `[ProducesResponseType]` metadata attributes.
- Reuse shared documentation conventions and transformers rather than duplicating per-endpoint OpenAPI boilerplate.
- Document JWT authentication, allowed roles, and resource scope restrictions (`EnterpriseAdmin`, `ZoneAdmin`, `Consumer`) accurately based on actual authorization metadata.
- Document `multipart/form-data` file uploads and binary downloads (`application/pdf`, `text/csv`, `Content-Disposition`) with proper binary OpenAPI schemas.
- Keep Swagger/OpenAPI documentation and `docs/API_CONTRACTS.md` synchronized.
- Use realistic, non-sensitive examples; never expose credentials, raw security tokens, or private data in documentation.
- Verify that new or modified endpoints appear correctly in `/openapi/v1.json` and Swagger UI (`/swagger`) and pass the OpenAPI regression tests.
- Maintain these standards throughout the lifetime of the backend.
