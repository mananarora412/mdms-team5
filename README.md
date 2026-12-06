# MDMS — Meter Data Management System

MDMS is a monorepo containing the React frontend, the ASP.NET Core MVC (Razor Views) frontend, and the shared ASP.NET Core Web API backend powered by **PostgreSQL** and **EF Core (Npgsql)**.

## Repository structure

```text
MDMS/
├── backend/                  # Shared ASP.NET Core Web API (MDMS.Domain, MDMS.Application, MDMS.Infrastructure, MDMS.API)
├── frontend-react/           # Vite + React + TypeScript frontend (Phase 1 baseline uses JSON Server; Phase 2 migrates to shared API)
├── frontend-razor/           # ASP.NET Core MVC + Razor Views frontend (MDMS.Web)
├── docs/                     # Shared requirements, design system, data model, execution plans
├── references/               # Reference components and original backend source (read-only)
├── AGENTS.md                 # Monorepo agent instructions
├── README.md                 # Setup and run instructions
└── .gitignore                # Monorepo ignore rules
```

## Prerequisites

- **.NET 10 SDK** (`10.0.x`) and EF Core CLI (`dotnet tool install --global dotnet-ef` if not already installed)
- **PostgreSQL** (local binaries, native installation, or Docker) with a database named `MDMS_DB`
- **Node.js** (LTS) and **npm** (for `frontend-react/`)

## Development ports

| Application | URL | Notes |
|---|---|---|
| React Frontend (`frontend-react/`) | `http://localhost:5173` | Vite dev server |
| JSON Server (`frontend-react/`) | `http://localhost:3000` | Mock REST API (`db.json`) |
| Razor Frontend (`frontend-razor/MDMS.Web/`) | `http://localhost:5180` (HTTP), `https://localhost:7180` (HTTPS) | ASP.NET Core MVC |
| Shared Backend API (`backend/MDMS.API/`) | `http://localhost:5175` (HTTP), `https://localhost:7218` (HTTPS) | PostgreSQL + Npgsql |

## Database setup (PostgreSQL)

1. Ensure PostgreSQL is running and create an empty database named `MDMS_DB` (for example via pgAdmin 4, `createdb MDMS_DB`, or `CREATE DATABASE "MDMS_DB";`).
2. Configure `ConnectionStrings:DefaultConnection` and the local development seed password (`Seed:DefaultPassword`, used by `--seed` to initialize ASP.NET Core Identity accounts without committing credentials) in `backend/MDMS.API` using **.NET User Secrets** (or environment variables):

```bash
cd backend/MDMS.API
dotnet user-secrets init
dotnet user-secrets set "ConnectionStrings:DefaultConnection" "Host=localhost;Port=5432;Database=MDMS_DB;Username=postgres;Password=<your-password>"
dotnet user-secrets set "Seed:DefaultPassword" "<your-local-dev-password>"
```

For deployment or managed PostgreSQL (e.g., Neon), use environment variables (`ConnectionStrings__DefaultConnection` and, in non-Production seeding, `Seed__DefaultPassword`):

```powershell
$env:ConnectionStrings__DefaultConnection="Host=<host>;Port=5432;Database=<db>;Username=<user>;Password=<password>;SslMode=Require"
$env:Seed__DefaultPassword="<your-local-dev-password>"
```

3. Apply EF Core migrations from the repository root (includes unified ASP.NET Core Identity schema `IntegrateUnifiedIdentityAndPhase2Schema`):

```bash
dotnet ef database update --project backend/MDMS.Infrastructure/MDMS.Infrastructure.csproj --startup-project backend/MDMS.API/MDMS.API.csproj
```

4. Populate and verify development seed data (idempotent; does not reset existing user passwords; disabled in Production):

```bash
dotnet run --project backend/MDMS.API/MDMS.API.csproj -- --seed
dotnet run --project backend/MDMS.API/MDMS.API.csproj -- --verify-seed
```

To reset and recreate a **local development** database from scratch (never run against shared/staging/production databases):

```bash
dotnet ef database drop --project backend/MDMS.Infrastructure/MDMS.Infrastructure.csproj --startup-project backend/MDMS.API/MDMS.API.csproj --force
dotnet ef database update --project backend/MDMS.Infrastructure/MDMS.Infrastructure.csproj --startup-project backend/MDMS.API/MDMS.API.csproj
dotnet run --project backend/MDMS.API/MDMS.API.csproj -- --seed
dotnet run --project backend/MDMS.API/MDMS.API.csproj -- --verify-seed
```

Seeded development accounts (use the password you configured in `Seed:DefaultPassword`):
- `EnterpriseAdmin`: `vikram.kulkarni@example.com` (`UserId=53`, `ZoneId=null`)
- `ZoneAdmin` (Mangalore/Udupi/Surathkal/Mulki): `raghavendra.kamath@example.com` (`1`), `meenakshi.bhat@example.com` (`14`), `prashanth.hegde@example.com` (`27`), `deepika.alva@example.com` (`40`)
- `Consumer` (default demo): `ananya.shenoy@example.com` (`UserId=2`, `ZoneId=1`)

## Running the applications

### Enterprise zone map keys

- **React:** To use Google Maps, set `VITE_GOOGLE_MAPS_API_KEY` in the ignored `frontend-react/.env.local` file and restart Vite. A Maps Demo Key can be used for local prototyping without billing. If no usable Google key is present, React shows the zone markers on an OpenStreetMap/Leaflet fallback; Google Maps is still required to meet the React brief's provider requirement.
- **Razor:** Optionally set `GoogleMaps:ApiKey` in local User Secrets (run `dotnet user-secrets init --project frontend-razor/MDMS.Web/MDMS.Web.csproj`, then `dotnet user-secrets set "GoogleMaps:ApiKey" "<restricted-browser-key>" --project frontend-razor/MDMS.Web/MDMS.Web.csproj`) or set the environment variable `GoogleMaps__ApiKey`. If no key is configured or Google Maps fails to load, Razor uses Leaflet with OpenStreetMap tiles and attribution.
- Both maps use the authenticated `GET /api/dashboards/enterprise/map` response. Zones without valid coordinates are listed without fabricated markers.

### 1. Shared Backend (`backend/MDMS.API/`)

```bash
cd backend/MDMS.API
dotnet build
dotnet run --launch-profile http
```

- HTTP: `http://localhost:5175` (HTTPS `https://localhost:7218` / HSTS enforced outside Development)
- OpenAPI (Development): `http://localhost:5175/openapi/v1.json` (documents the `Bearer` JWT scheme on protected endpoints such as `GET /api/auth/me`)
- CORS: Configured via `Cors:AllowedOrigins` (Development defaults to `http://localhost:5173` and `http://127.0.0.1:5173`).
- **Required JWT Configuration (M03+):** `Jwt:Issuer`, `Jwt:Audience`, `Jwt:AccessTokenLifetimeMinutes` (default `60` in `appsettings.json`), and `Jwt:SigningKey` (at least 32 characters; **mandatory** on API startup). Configure `Jwt:SigningKey` via User Secrets or environment variables (never commit signing keys; `Smtp:*` is for M08):

```bash
cd backend/MDMS.API
dotnet user-secrets set "Jwt:SigningKey" "$(openssl rand -base64 48)"
# Or specify your own >= 32-character secret:
# dotnet user-secrets set "Jwt:SigningKey" "<at-least-32-character-secret>"
```

Or via environment variable:

```powershell
$env:Jwt__SigningKey="<at-least-32-character-secret>"
```

- **Testing Authentication (`login`, `/me`, `logout`):**
  1. Sign in via `POST http://localhost:5175/api/auth/login` with JSON `{ "email": "vikram.kulkarni@example.com", "password": "<Seed:DefaultPassword>" }` (or `raghavendra.kamath@example.com` / `ananya.shenoy@example.com`).
  2. Copy `accessToken` from the response and call `GET http://localhost:5175/api/auth/me` with header `Authorization: Bearer <accessToken>`.
  3. **Token expiry & logout:** Access tokens expire after `Jwt:AccessTokenLifetimeMinutes` (default `60` minutes). `POST /api/auth/logout` returns `200 OK` and instructs clients to discard the token; stateless JWTs remain valid until expiry unless the account is deactivated/deleted in PostgreSQL.

- **Authorization & Resource Scoping (M04+):** All 57 business `GET` endpoints and `/api/auth/me` require `Authorization: Bearer <accessToken>` under a default-deny `FallbackPolicy` (`POST /api/auth/login` and `POST /api/auth/logout` remain anonymous). Each request resolves current `Status`, Identity role, and `ZoneId` from PostgreSQL once per request (`CurrentUserService`) and enforces zone/owner scoping before filtering, pagination, or aggregation. Unauthenticated frontend requests receive `401 Unauthorized` until React (`M05`) and Razor (`M06`) integrate Bearer authentication.

- Run backend tests:

```bash
dotnet test backend/MDMS.Tests/MDMS.Tests.csproj
```

See [backend/README.md](backend/README.md) for architecture details and [docs/API_CONTRACTS.md](docs/API_CONTRACTS.md) for the full endpoint inventory and handoff format.

### 2. Razor Frontend (`frontend-razor/MDMS.Web/`)

```bash
cd frontend-razor/MDMS.Web
dotnet build
dotnet run --launch-profile http
```

The backend API base URL is configured in `frontend-razor/MDMS.Web/appsettings.json` under `ApiSettings:BaseUrl` (default: `http://localhost:5175`).

The MVC frontend (`frontend-razor/MDMS.Web/`) has no direct database connection and communicates with PostgreSQL exclusively through the shared Backend API (`IMdmsApiClient` with `MdmsBearerTokenHandler`, and `IAuthApiClient` for `/api/auth/*`).

- **Cookie authentication & session behavior (M06+):** Signing in at `/login` (`AccountController`) posts credentials to `POST /api/auth/login` and stores the returned JWT (`access_token`, `expires_at`) inside the encrypted `HttpOnly` `MDMS.Auth` cookie (`SameSite=Lax`, `SecurePolicy=Always` outside Development, `SlidingExpiration=false`, `ExpiresUtc` pinned to backend `ExpiresAtUtc`). `OnValidatePrincipal` verifies session status via `GET /api/auth/me`, and `POST /logout` (antiforgery-protected) calls `POST /api/auth/logout` best-effort and clears the local cookie.
- **Auth testing:** Start `MDMS.API` (`http://localhost:5175`) with `Jwt:SigningKey` configured, then start `MDMS.Web` (`http://localhost:5180`). Visit `/login`, sign in with any seeded account above, verify role dashboard redirect (`/Enterprise/Dashboard`, `/Zone/Dashboard`, `/user/dashboard`), verify `/Enterprise/Dashboard` rejects `Consumer`/`ZoneAdmin` with `/access-denied`, and verify unauthenticated requests redirect to `/login`.
- **Remaining Phase 1 / M08 dependencies:** Forgot-password, reset-password, and account-setup completion await backend **M08** endpoints; full feature CRUD/table migration continues under `A01`–`A07` and `S04`–`S08`. See [docs/API_CONTRACTS.md](docs/API_CONTRACTS.md) and [docs/requirements/MDMS_Phase_2_Execution_Plan.md](docs/requirements/MDMS_Phase_2_Execution_Plan.md).

### 3. React Frontend & JSON Server (`frontend-react/`)

In Phase 2 (`M05+`), `frontend-react/` authenticates against the shared `.NET` API (`VITE_API_BASE_URL=http://localhost:5175`, configured in [frontend-react/.env.example](frontend-react/.env.example)) using `apiClient` (`src/services/http.ts`) and `AuthProvider`.

- **Session persistence & security trade-off:** Access tokens (`{ accessToken, expiresAtUtc }`, no passwords or sensitive profile fields) are stored in `sessionStorage` by default, or `localStorage` when "Remember me" is checked, and validated via `GET /api/auth/me` on refresh. Because Web Storage is accessible to same-origin JavaScript, it is exposed to XSS if a script-injection flaw exists; MDMS mitigates this with short-lived JWTs (60 min), strict `GET /api/auth/me` validation, and avoiding `dangerouslySetInnerHTML`.
- **Remaining Phase 1 / M08 dependencies:** Unmigrated feature services temporarily use `legacyJsonServerClient` (`http://localhost:3000`, never sends JWTs) until `A01` and `S04`–`S08` migrate them to `apiClient`. Forgot-password, reset-password, and account-setup flows await backend **M08** endpoints.

```bash
cd frontend-react
npm install
npm run dev      # Vite dev server on http://localhost:5173 (connects to backend on http://localhost:5175)
# Optional for unmigrated Phase 1 feature screens until A01/S04-S08 complete:
# npm run server # JSON Server on http://localhost:3000
```

Other React verification scripts (run inside `frontend-react/`):

```bash
npm run build                        # Type-check and production build
npm run lint                         # ESLint check
node scripts/generate-data.mjs       # Regenerate db.json seed data
node scripts/validate-data.mjs       # Validate db.json seed data
```

## Current integration status & Phase 2 transition

- **Phase 1 baseline (`phase1-baseline`)**: Backend runs PostgreSQL + Npgsql with 2 applied EF Core migrations (`InitialCreate`, `CompletePhase1Schema`), idempotent `MdmsDbSeeder`, 14 read controllers (54 GET endpoints, including `/paged`, dashboards, analytics, and reports). Razor has Enterprise, Zone, and account/utility views; React runs against JSON Server (`db.json`).
- **Phase 2 target architecture (active)**: ASP.NET Core Identity + JWT Bearer API security, role/zone/customer authorization, CRUD/write endpoints, CSV import/export, PDF/CSV reports, dynamic analytics, Enterprise map, and persisted notifications across both frontends without JSON Server or demo identity fallbacks.
- **Key Phase 2 references**:
  - [docs/PHASE_2_BASELINE.md](docs/PHASE_2_BASELINE.md) — Verified baseline state, checks, and immediate blockers
  - [docs/requirements/MDMS_Phase_2_Execution_Plan.md](docs/requirements/MDMS_Phase_2_Execution_Plan.md) — Task ownership, dependencies, and gates
  - [docs/requirements/dotnet/MDMS_DOTNET_PHASE_2_REQUIREMENTS.md](docs/requirements/dotnet/MDMS_DOTNET_PHASE_2_REQUIREMENTS.md) — Backend & Razor Phase 2 requirements
  - [docs/requirements/react/PHASE_2_REQUIREMENTS.md](docs/requirements/react/PHASE_2_REQUIREMENTS.md) — React Phase 2 requirements

## Common setup issues

- **`ConnectionStrings:DefaultConnection` is not configured**: Run `dotnet user-secrets set "ConnectionStrings:DefaultConnection" "..."` inside `backend/MDMS.API`.
- **`OptionsValidationException: Jwt configuration is invalid` on API startup**: `Jwt:SigningKey` is intentionally empty in `appsettings.json` and must be set in .NET User Secrets (`dotnet user-secrets set "Jwt:SigningKey" "$(openssl rand -base64 48)" --project backend/MDMS.API/MDMS.API.csproj`) or `$env:Jwt__SigningKey`. Also pass `--launch-profile http` when running `MDMS.API` so it listens on `http://localhost:5175` (matching `VITE_API_BASE_URL`).
- **`Seed:DefaultPassword` missing or rejected during `--seed`**: `Seed:DefaultPassword` is a separate local app password (not your PostgreSQL password) for seeded demo accounts and must be at least 8 characters with 1 uppercase (`A-Z`), 1 lowercase (`a-z`), and 1 digit (`0-9`).
- **Build failed with `MSB3021` DLL file lock**: Stop any running `MDMS.API` or `MDMS.Web` terminal (`Ctrl+C`) before running `dotnet ef database update` or `--seed`.
- **PostgreSQL connection refused on `localhost:5432`**: Ensure your local PostgreSQL service/server is started and `MDMS_DB` exists.
- **`dotnet ef` not found**: Install the global tool with `dotnet tool install --global dotnet-ef`.
