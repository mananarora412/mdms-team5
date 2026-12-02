# MDMS — Meter Data Management System

MDMS is a monorepo containing the React frontend, the ASP.NET Core MVC (Razor Views) frontend, and the shared ASP.NET Core Web API backend powered by **PostgreSQL** and **EF Core (Npgsql)**.

## Repository structure

```text
MDMS/
├── backend/                  # Shared ASP.NET Core Web API (MDMS.Domain, MDMS.Application, MDMS.Infrastructure, MDMS.API)
├── frontend-react/           # Vite + React + TypeScript frontend (continues using JSON Server until React Phase 2)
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
2. Configure `ConnectionStrings:DefaultConnection` in `backend/MDMS.API` using **.NET User Secrets** (recommended for local development; never commit credentials):

```bash
cd backend/MDMS.API
dotnet user-secrets init
dotnet user-secrets set "ConnectionStrings:DefaultConnection" "Host=localhost;Port=5432;Database=MDMS_DB;Username=postgres;Password=<your-password>"
```

For deployment or managed PostgreSQL (e.g., Neon), use the `ConnectionStrings__DefaultConnection` environment variable with SSL enabled:

```powershell
$env:ConnectionStrings__DefaultConnection="Host=<host>;Port=5432;Database=<db>;Username=<user>;Password=<password>;SslMode=Require"
```

3. Apply EF Core migrations from the repository root:

```bash
dotnet ef database update --project backend/MDMS.Infrastructure/MDMS.Infrastructure.csproj --startup-project backend/MDMS.API/MDMS.API.csproj
```

4. Populate development seed data (idempotent; skipped if `mdms.demo.*@example.com` users already exist; disabled in Production):

```bash
dotnet run --project backend/MDMS.API/MDMS.API.csproj -- --seed
```

## Running the applications

### 1. Shared Backend (`backend/MDMS.API/`)

```bash
cd backend/MDMS.API
dotnet build
dotnet run --launch-profile http
```

- HTTP: `http://localhost:5175`
- OpenAPI (Development): `http://localhost:5175/openapi/v1.json`

See [backend/README.md](backend/README.md) for architecture details, endpoint inventory, and schema/seed notes.

### 2. Razor Frontend (`frontend-razor/MDMS.Web/`)

```bash
cd frontend-razor/MDMS.Web
dotnet build
dotnet run --launch-profile http
```

The backend API base URL is configured in `frontend-razor/MDMS.Web/appsettings.json` under `ApiSettings:BaseUrl` (default: `http://localhost:5175`).

The MVC home page is the current foundation/reference page: it loads zones and demo identities through the typed `IMdmsApiClient` (`GET /api/zones` and `GET /api/users`). Selecting an identity opens a development-only role preview; it is navigation, not authentication or access control. The shared Profile route is a read-only placeholder for the profile batch. The MVC frontend has no database connection and communicates with PostgreSQL only through the Backend API.

### 3. React Frontend & JSON Server (`frontend-react/`)

`frontend-react/` continues using JSON Server (`db.json`) for read-only data until React Phase 2.

```bash
cd frontend-react
npm install
npm run server   # Terminal 1: JSON Server on http://localhost:3000
npm run dev      # Terminal 2: Vite dev server on http://localhost:5173
```

Other React verification scripts (run inside `frontend-react/`):

```bash
npm run build                        # Type-check and production build
npm run lint                         # ESLint check
node scripts/generate-data.mjs       # Regenerate db.json seed data
node scripts/validate-data.mjs       # Validate db.json seed data
```

## Current integration status & known limitations

- **Backend**: Migrated to PostgreSQL + Npgsql, EF Core `InitialCreate` migration and idempotent `MdmsDbSeeder` verified against `MDMS_DB`, all 11 read controllers (32 GET endpoints) verified.
- **Known gaps (tracked for Phase 1 follow-up)**:
  - Schema/seed gaps: notification preferences, reading notes/source, historical user status data for the year selector, and full multi-meter/multi-month `MeterReadings` coverage.
  - API gaps: dashboard, analytics, report, and filtered/paged endpoints.
  - React lint: `frontend-react/src/shared/components/DataTable.tsx` has 1 pre-existing `react-hooks/set-state-in-effect` lint error.

## Common setup issues

- **`ConnectionStrings:DefaultConnection` is not configured**: Run `dotnet user-secrets set "ConnectionStrings:DefaultConnection" "..."` inside `backend/MDMS.API`.
- **PostgreSQL connection refused on `localhost:5432`**: Ensure your local PostgreSQL service/server is started and `MDMS_DB` exists.
- **`dotnet ef` not found**: Install the global tool with `dotnet tool install --global dotnet-ef`.
