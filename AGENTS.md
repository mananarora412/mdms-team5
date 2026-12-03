# AGENTS.md — MDMS Monorepo

## Project overview and application boundaries

MDMS (Meter Data Management System) is a monorepo for three roles: **End-user**, **Zone Admin**, and **Enterprise**. Use `MDMS` throughout as the application name.

```text
MDMS/
├── backend/          # Shared ASP.NET Core Web API (MDMS.Domain, MDMS.Application, MDMS.Infrastructure, MDMS.API)
├── frontend-react/   # Existing Vite + React + TypeScript frontend (JSON Server for Phase 1)
├── frontend-razor/   # Scaffolded ASP.NET Core MVC + Razor Views frontend (MDMS.Web)
├── docs/             # Shared technical documentation, requirements, design system, data model, execution plans
└── references/       # Historical UI/component reference materials (read-only)
```

- **`backend/`** (`http://localhost:5175` / `https://localhost:7218`): Shared ASP.NET Core Web API using PostgreSQL, Npgsql, and EF Core. Currently provides read-only GET endpoints over the baseline schema and seed data.
- **`frontend-razor/`** (`http://localhost:5180` / `https://localhost:7180`): ASP.NET Core MVC + Razor Views (currently at the foundation/scaffolding stage). Must have no direct database dependency; consumes the shared backend exclusively through typed `HttpClient` services configured via `ApiSettings:BaseUrl`.
  - **UI & Visual Parity (Mandatory):** `frontend-razor/` must replicate the exact same UI, visual design, layout, component structure, copper/mineral palette, Geist typography, spacing, and light/dark theme behavior as `frontend-react/` (implemented with Bootstrap, Razor Partial Views/View Components, CSS tokens, and Chart.js rather than React runtime components). Always inspect `frontend-react/` pages/components and `docs/DESIGN_SYSTEM.md` as the visual source of truth before building Razor views.
  - **Shared Asynchronous DataTable Standard (Mandatory):** All filterable, searchable, sortable, or paginated `DataTable` instances in `frontend-razor/` must use the shared asynchronous table mechanism (`wwwroot/js/mdms-data-table.js`, `Components/_AsyncTableRegion`, and `X-MDMS-Table-Partial: 1` controller responses). Keep all table operations backend-driven via `IMdmsApiClient`, support both normal full-page GET fallback and partial responses in MVC controllers without duplicating business logic, preserve `userId`, scope parameters, and browser history URL state, never implement page-specific async table scripts, and keep page-level filters (such as Reports zone/period or Users year selectors) as normal full-page navigation. See `docs/DOTNET_MVC_SHARED_UI.md` for the full contract.
- **`frontend-react/`** (`http://localhost:5173`) + **JSON Server** (`http://localhost:3000`): Continues using JSON Server (`db.json`) for read-only data until its Phase 2 API migration is explicitly undertaken.
- **Phase 1 scope**: Business workflows remain read-only. Do not implement Phase 2 CRUD persistence, real authentication/authorization, or React Phase 2 API migration during Phase 1 tasks.

## Context routing and reference documents

Read only the documents and sections relevant to your assigned task. Use existing documentation before performing broad codebase exploration, and inspect actual implementation when documentation is insufficient or inconsistent.

| Document | Purpose |
|---|---|
| `docs/API_CONVENTIONS.md` | Shared Phase 1 backend read API conventions (routes, paging, errors, scoping, dates) |
| `docs/BACKEND.md` | Backend architecture, PostgreSQL/EF Core conventions, owner-zone constraint, seeding, and verification |
| `docs/DATA_MODEL.md` | Domain entities, relationships, enums, demo identities, and React Phase 1 seed contract |
| `docs/DESIGN_SYSTEM.md` | Visual direction, styling, responsiveness, and UI conventions |
| `docs/COMPONENTS.md` | Shared reusable React component contracts and usage guidance |
| `docs/DOTNET_MVC_SHARED_UI.md` | Shared Razor layout, partial ViewModels, behavior, composition and ownership |
| `docs/requirements/dotnet/MDMS_DOTNET_PHASE_1_REQUIREMENTS.md` | .NET Phase 1 functional requirements and architectural rules |
| `docs/requirements/dotnet/DOTNET_PHASE_1_TEAM_EXECUTION_PLAN.md` | .NET Phase 1 team ownership, task ordering, and coordination |
| `docs/requirements/react/PHASE_1_REQUIREMENTS.md` | React Phase 1 functional requirements and conventions |
| `docs/requirements/react/PHASE_2_REQUIREMENTS.md` | React Phase 2 requirements (do not implement during Phase 1) |
| `frontend-react/AGENTS.md` | React-specific implementation, UI, and data conventions |
| `README.md` | Monorepo setup, PostgreSQL initialization, and application run commands |
| `backend/README.md` | Backend setup, connection configuration, migrations, seeding, and read route inventory |

## Instruction hierarchy

1. **Explicit task instructions** define the assigned work and scope.
2. **Applicable requirements** define expected functionality and constraints.
3. **Execution plans** define team ownership and coordination.
4. **Technical documentation** (`docs/`) defines established implementation conventions.
5. **Application-specific instructions** (`frontend-react/AGENTS.md`) supplement repository-wide rules.
6. **Existing implementation** provides the factual basis for current technical behavior.

If instructions, requirements, documentation, or implementation materially conflict, report the inconsistency and ask for clarification rather than silently changing requirements or expanding scope.

## Task scope and parallel development

- Work strictly within your assigned task, application boundary, branch, and ownership.
- Inspect the current Git branch and working tree before making changes; preserve existing user and developer work.
- Avoid unrelated refactoring, formatting changes, dependency upgrades, or speculative abstractions.
- Reuse established components, utilities, contracts, and patterns; introduce new dependencies only when justified.
- Coordinate changes to shared database schemas, API contracts, DTOs, reusable components, and cross-application interfaces.
- Identify dependencies on another teammate's assigned work rather than taking it over silently.
- Preserve existing functionality and compatibility unless changes are explicitly required.

## Git, database, and security safeguards

- Do not commit, push, merge, or switch branches automatically unless explicitly instructed.
- Do not perform destructive Git operations or destructive database operations (dropping/resetting databases or rewriting shared migration history) without explicit approval.
- Never commit or expose actual credentials, connection strings containing secrets, tokens, or sensitive local configuration in code, logs, reports, or documentation.
- Do not commit generated build artifacts (`node_modules/`, `dist/`, `bin/`, `obj/`) or temporary files.
- Do not modify historical reference materials (`references/`, `backend/MDMS.Infrastructure/Database/`) directly.

## Documentation and shared context maintenance

The `docs/` directory is the shared technical knowledge base for all developers and coding agents. Maintaining accurate documentation is part of implementation and the definition of done, not an optional follow-up.

- Read relevant existing documentation before implementing changes.
- Update affected documentation in the same task whenever documented behavior, contracts, schemas, or conventions change.
- Create a new focused document under `docs/` only when a distinct technical responsibility or reusable body of knowledge is not adequately covered by existing documents; update the reference index in `AGENTS.md` whenever documentation is created, renamed, moved, or removed.
- Prefer updating existing documents over creating redundant files; avoid duplicate, speculative, or contradictory content.
- Keep detailed setup and run instructions in README files, and clearly distinguish implemented functionality from planned functionality and known limitations.
- Preserve original assignment requirements and historical reference materials.

## Verification and task completion

Before completing a task:

- Review changed files for correctness and unintended scope expansion.
- Run relevant builds, lint checks, type checks, and runtime/API/migration/seed verification for affected applications.
- Check compatibility with dependent contracts and confirm no secrets, generated artifacts, or temporary files were introduced.
- Update relevant documentation as part of task completion.

Report only directly observed results and distinguish newly introduced issues from pre-existing failures. Completion reports should concisely cover:

- Implemented changes and significant decisions.
- Verification commands executed and actual results.
- Relevant schema, contract, or architectural changes.
- Documentation created or updated.
- Known limitations, assumptions, blockers, and out-of-scope follow-up work.
