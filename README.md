# MDMS — Meter Data Management System

MDMS is a monorepo containing the React frontend, the ASP.NET Core MVC (Razor Views) frontend, and the reserved directory for the shared ASP.NET Core Web API backend (SQL Server + EF Core).

## Repository structure

```text
MDMS/
├── backend/          # Shared ASP.NET Core Web API backend (reserved for Task 2)
├── frontend-react/   # Vite + React + TypeScript frontend (JSON Server for Phase 1)
├── frontend-razor/   # ASP.NET Core MVC + Razor Views frontend (MDMS.Web)
├── docs/             # Requirements, design system, data model, execution plans
├── references/       # Reference components and existing backend source
├── AGENTS.md         # Monorepo agent instructions
├── README.md         # Setup and run instructions
└── .gitignore        # Monorepo ignore rules
```

## Development ports

| Application | URL | Notes |
|---|---|---|
| React Frontend (`frontend-react/`) | `http://localhost:5173` | Vite dev server |
| JSON Server (`frontend-react/`) | `http://localhost:3000` | Mock REST API (`db.json`) |
| Razor Frontend (`frontend-razor/MDMS.Web/`) | `http://localhost:5180` (HTTP), `https://localhost:7180` (HTTPS) | ASP.NET Core MVC |
| Shared Backend API (`backend/`, Task 2) | `http://localhost:5175` (HTTP), `https://localhost:7218` (HTTPS) | Configured in `ApiSettings:BaseUrl` |

## Running the applications

### 1. React Frontend & JSON Server (`frontend-react/`)

```bash
cd frontend-react
npm install
```

Start JSON Server (terminal 1):

```bash
npm run server
```

Start React dev server (terminal 2):

```bash
npm run dev
```

Other useful React commands (run inside `frontend-react/`):

```bash
npm run build                        # Type-check and production build
npm run lint                         # ESLint check
node scripts/generate-data.mjs       # Regenerate db.json seed data
node scripts/validate-data.mjs       # Validate db.json seed data
```

### 2. Razor Frontend (`frontend-razor/MDMS.Web/`)

```bash
cd frontend-razor/MDMS.Web
dotnet build
dotnet run --launch-profile http
```

The backend API base URL is configured in `frontend-razor/MDMS.Web/appsettings.json` and `appsettings.Development.json` under `ApiSettings:BaseUrl` (default: `http://localhost:5175`).

### 3. Shared Backend (`backend/MDMS.API/`)

```bash
cd backend/MDMS.API
dotnet user-secrets set "ConnectionStrings:DefaultConnection" "<your-sql-server-connection-string>"
dotnet build
dotnet run --launch-profile http
```

See [backend/README.md](backend/README.md) for architecture details, configuration, and API endpoints.
