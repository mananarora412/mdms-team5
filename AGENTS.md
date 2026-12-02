# AGENTS.md — MDMS Monorepo

## Project and scope

MDMS (Meter Data Management System) is a monorepo containing three independently runnable applications for three roles: End-user, Zone Admin, and Enterprise. The application name is undecided; use `MDMS` throughout.

```text
MDMS/
├── backend/          # Shared ASP.NET Core Web API backend (MDMS.Domain, MDMS.Application, MDMS.Infrastructure, MDMS.API)
├── frontend-react/   # Existing Vite + React + TypeScript frontend (JSON Server for Phase 1)
├── frontend-razor/   # ASP.NET Core MVC + Razor Views frontend (consumes shared backend via typed HttpClient)
├── docs/             # Shared requirements, design system, data model and execution plans
└── references/       # Reference materials and existing backend source (do not modify directly)
```

## Required context

| Reference (repository-relative)                                | Use                                                                 |
|----------------------------------------------------------------|---------------------------------------------------------------------|
| `docs/requirements/dotnet/MDMS_DOTNET_PHASE_1_REQUIREMENTS.md` | .NET Phase 1 functional requirements, architecture and UI rules.    |
| `docs/requirements/dotnet/DOTNET_PHASE_1_TEAM_EXECUTION_PLAN.md` | Team ownership, task ordering and monorepo coordination rules.    |
| `docs/requirements/react/PHASE_1_REQUIREMENTS.md`              | React Phase 1 functional requirements and conventions.              |
| `docs/requirements/react/PHASE_2_REQUIREMENTS.md`              | React Phase 2 requirements (do not implement during Phase 1 tasks). |
| `docs/DESIGN_SYSTEM.md`                                        | Visual direction, UI conventions, responsiveness and accessibility. |
| `docs/COMPONENTS.md`                                           | Shared React component contracts and integration guidelines.        |
| `docs/DATA_MODEL.md`                                           | Shared domain entities and relationships.                           |
| `frontend-react/AGENTS.md`                                     | React-specific implementation, UI, and data conventions.            |

Note: The team uses **PostgreSQL** (with Npgsql and EF Core) and a **monorepo** structure, aligning with the .NET Phase 1 brief while preserving the monorepo folder layout.

## Application boundaries and ports

- **`frontend-react/`** (`http://localhost:5173`) + **JSON Server** (`http://localhost:3000`): Continue using JSON Server for read-only data until React Phase 2. Follow `frontend-react/AGENTS.md` for all React work.
- **`frontend-razor/`** (`http://localhost:5180` HTTP / `https://localhost:7180` HTTPS): ASP.NET Core MVC + Razor Views. Must have no direct database dependency; reads business data through typed `HttpClient` services configured via `ApiSettings:BaseUrl` (`http://localhost:5175` by default).
- **`backend/`** (`http://localhost:5175` HTTP / `https://localhost:7218` HTTPS): Shared ASP.NET Core Web API with layered architecture (`MDMS.Domain`, `MDMS.Application`, `MDMS.Infrastructure`, `MDMS.API`) using EF Core and **PostgreSQL** (`Npgsql.EntityFrameworkCore.PostgreSQL`). Keep `references/existing-backend/` and `backend/MDMS.Infrastructure/Database/` SQL Server scripts untouched as reference sources. See `backend/README.md` for API coverage, migrations, seeding, and configuration.

## PostgreSQL & Phase 1 conventions

- EF Core migrations in `backend/MDMS.Infrastructure/Migrations/` are the authoritative schema mechanism.
- Use `DateTime` with `DateTimeKind.Utc` for `timestamp with time zone` (`timestamptz`) columns and `DateOnly` for `date` columns.
- Configure `ConnectionStrings:DefaultConnection` via .NET User Secrets locally or `ConnectionStrings__DefaultConnection` in deployment environments (including `SslMode=Require` for managed cloud PostgreSQL). Never commit credentials.
- Development seed data (`MdmsDbSeeder`) is invoked explicitly via `dotnet run --project backend/MDMS.API -- --seed` (non-Production only) and must not run automatically in Production.
- Phase 1 remains read-only for UI/API business workflows; do not implement Phase 2 CRUD, real authentication, or React Phase 2 API migration during Phase 1 tasks.

## Engineering and workflow conventions

- Work within the assigned task, application boundary, and branch. Avoid unrelated cross-app refactors.
- Keep secrets, connection strings, and local overrides out of source control.
- Do not commit generated artifacts (`node_modules/`, `dist/`, `bin/`, `obj/`).
- Verify builds, lint/type checks, and startup commands for any application you modify before completing a task.
