# MDMS — Meter Data Management System

MDMS (Meter Data Management System) is a full-stack monorepo for managing smart electricity meters, consumption telemetry, monthly billing, operational alerts, zones, user accounts, and audit logs.

The repository provides two independent frontend applications—a **React** single-page application and an **ASP.NET Core MVC (Razor Views)** web application—both consuming a single shared **ASP.NET Core Web API** backend backed by **PostgreSQL** and **Entity Framework Core**.

---

## 1. Project Overview

MDMS models utility operations across three role-scoped portals:

- **Consumer (`Consumer` / End-user):** Views personal meter readings, consumption charts, monthly bills with daily breakdowns and PDF downloads, notifications/alerts, and account preferences.
- **Zone Admin (`ZoneAdmin`):** Manages meters, consumers, operational alerts, usage reports, CSV bulk imports, and tariff/threshold settings within a single assigned zone.
- **Enterprise Admin (`EnterpriseAdmin`):** Oversees all zones, zone administrators, meters, consumers, cross-zone reports, alerts, audit logs, and organization-wide settings.

Both `frontend-react/` and `frontend-razor/MDMS.Web/` implement feature parity against the shared `backend/MDMS.API/` service. Either frontend can be run and used independently as long as the backend API and PostgreSQL database are running.

---

## 2. Key Features

### Authentication & Security
- Unified **ASP.NET Core Identity** user store with **JWT Bearer** authentication (`POST /api/auth/login`, `GET /api/auth/me`, `POST /api/auth/logout`).
- Default-deny API authorization with role-based policies (`EnterpriseAdmin`, `ZoneAdmin`, `Consumer`) and per-request database-backed scope resolution.
- Invite-only account provisioning: administrators create accounts and issue expiring, single-use setup links via SMTP (with a simulated email fallback in Development).
- Forgot-password and password-reset flows (`POST /api/auth/forgot-password`, `POST /api/auth/reset-password`).
- User profile management, password changes, theme preference (`light` / `dark`), preferred language, and configurable idle auto-logout timeout.

### End-User (Consumer)
- Consumption summary dashboard with active meter overview and recent billing status.
- Interactive meter reading history and time-series charts (`kWh`).
- Monthly bills list, daily consumption/cost breakdown, and server-generated **PDF bill export** (`QuestPDF`).
- Personal notifications and alert feed, plus email/SMS notification preferences.

### Zone Admin
- Zone-scoped KPI dashboard and consumption analytics.
- Meter management: create, update, soft-deactivate, CSV export, and transactional CSV bulk import (template download, preview validation, confirm).
- Customer management: create, update, soft-deactivate, resend setup links, and transactional CSV bulk import.
- Operational alert triage (`Open`, `Acknowledged`, `Resolved`).
- Zone usage and meter usage reports with **CSV** and **PDF** export.
- Zone-level tariff and alert threshold settings.

### Enterprise Admin
- Organization-wide dashboard with zone-by-zone consumption comparison and an interactive **Enterprise Zone Map** (Google Maps with automatic OpenStreetMap/Leaflet fallback).
- Zone lifecycle management (create, edit, soft-deactivate, and assign/manage Zone Admins).
- Cross-zone meter and user oversight.
- Enterprise reports (zone comparison, zone usage, meter usage) in **CSV** and **PDF** formats.
- Organization-wide alert management, immutable audit log viewer with **CSV/PDF** export, and enterprise settings (currency, tariffs, thresholds).

### Internationalization & UI
- Full UI localization in **English (`en`)**, **Kannada (`kn`)**, and **Hindi (`hi`)**.
- Persistent light and dark themes across both frontends.

---

## 3. System Architecture

The backend follows a four-layer Clean/Layered Architecture (`MDMS.Domain` -> `MDMS.Application` -> `MDMS.Infrastructure` -> `MDMS.API`), isolating domain entities and application interfaces from EF Core persistence and ASP.NET Core transport concerns.

```mermaid
flowchart LR
    React["React SPA (Vite :5173)"] -->|HTTPS/HTTP + Bearer JWT| Api["Shared Backend (MDMS.API :5175 / :7218)"]
    Razor["Razor MVC (MDMS.Web :5180 / :7180)"] -->|HttpClient + Bearer JWT| Api
    Browser["Browser"] -->|Cookie MDMS.Auth| Razor
    Api --> App["MDMS.Application + MDMS.Domain"]
    Api --> Infra["MDMS.Infrastructure (EF Core + Identity)"]
    Infra --> Db[("PostgreSQL (MDMS_DB)")]
```

### Authentication & Authorization Flow

- **Shared API (`MDMS.API`):** Enforces a default-deny `FallbackPolicy`. On every protected request, `JwtBearerEvents.OnTokenValidated` validates the JWT signature, issuer, audience, and lifetime, then resolves the user's current `Status`, Identity role, and `ZoneId` from PostgreSQL via `CurrentUserService`. Deactivated or deleted accounts are rejected immediately even if a token has not yet expired.
- **React (`frontend-react/`):** Authenticates via Axios (`src/services/http.ts`), stores the short-lived access token in `sessionStorage` (or `localStorage` when "Remember me" is selected), attaches `Authorization: Bearer <token>` to API requests, and validates the active session on startup via `GET /api/auth/me`.
- **Razor (`frontend-razor/MDMS.Web/`):** Has no direct database access. `AccountController` exchanges credentials with `POST /api/auth/login` and stores the returned JWT inside an encrypted `HttpOnly` cookie (`MDMS.Auth`). `MdmsBearerTokenHandler` attaches the Bearer token on outgoing `IMdmsApiClient` requests, and `OnValidatePrincipal` keeps the cookie synchronized with `GET /api/auth/me`.

---

## 4. Technology Stack

| Layer | Technologies & Verified Versions |
|---|---|
| **Backend Runtime & API** | .NET 10 (`net10.0`), ASP.NET Core Web API, `Microsoft.AspNetCore.OpenApi` (`10.0.14`), `Swashbuckle.AspNetCore.SwaggerUI` (`11.0.1`) |
| **Database & ORM** | PostgreSQL, Entity Framework Core (`Npgsql.EntityFrameworkCore.PostgreSQL` `10.0.0`, `Microsoft.EntityFrameworkCore.Design` `10.0.0`) |
| **Auth & Security** | ASP.NET Core Identity (`10.0.0`), JWT Bearer (`Microsoft.AspNetCore.Authentication.JwtBearer` `10.0.0`), Cookie Auth (`MDMS.Web`) |
| **PDF & File Export** | `QuestPDF` (`2026.9.2`, `LicenseType.Community`), server-side CSV export & bulk CSV import |
| **React Frontend** | React (`19.3.1`), TypeScript (`~6.0.3`), Vite (`8.3.6`), React Router (`7.18.6`), Axios (`1.21.1`), Tailwind CSS (`4.3.5`), Radix UI, Recharts (`3.11.3`), Lucide React (`1.83.0`), Sonner (`2.0.8`), `i18next` (`27.2.11`), `react-i18next` (`18.0.3`) |
| **Razor Frontend** | ASP.NET Core MVC / Razor Views (`net10.0`), Bootstrap (`5.3.9`), Chart.js (`4.4.7`), `IStringLocalizer` (`.resx`), Geist & Geist Mono fonts |
| **Mapping** | Google Maps JavaScript API (optional key) with Leaflet / OpenStreetMap fallback |
| **Testing** | xUnit (`2.9.3`), `Microsoft.AspNetCore.Mvc.Testing` (`10.0.0`), `coverlet.collector` (`6.0.4`) |

---

## 5. Repository Structure

```text
MDMS/
├── backend/
│   ├── MDMS.Domain/              # Domain entities, constants, and core relationships
│   ├── MDMS.Application/         # DTOs, service/query interfaces, configuration options
│   ├── MDMS.Infrastructure/      # MdmsDbContext, Npgsql config, EF Core Migrations, Seeder, Services
│   ├── MDMS.API/                 # REST controllers, JWT/CORS middleware, OpenAPI/Swagger setup
│   └── MDMS.Tests/               # xUnit integration, authorization, and OpenAPI regression tests
├── frontend-react/               # Vite + React + TypeScript SPA
│   ├── scripts/                  # i18n parity validation script (check-i18n.mjs)
│   └── src/                      # app/, features/ (auth, end-user, zone, enterprise-admin), services/, shared/, styles/
├── frontend-razor/
│   ├── MDMS.Web/                 # ASP.NET Core MVC + Razor Views web application
│   └── scripts/                  # i18n parity validation script (check-i18n.mjs)
├── docs/                         # Requirements, API contracts, design system, data model, i18n, UI guides
├── references/                   # Historical reference materials (read-only)
├── AGENTS.md                     # Monorepo engineering and workflow conventions
└── README.md                     # Repository overview and setup guide
```

---

## 6. Prerequisites

- **.NET 10 SDK** (`10.0.x`)
- **EF Core CLI** (required for applying/resetting migrations):
  ```bash
  dotnet tool install --global dotnet-ef
  ```
- **PostgreSQL** (local installation or Docker container) with an empty database named `MDMS_DB`
- **Node.js** (LTS) and **npm** (required for `frontend-react/` and for running the i18n parity check scripts)

---

## 7. Getting Started

> **Independence:** `frontend-react/` and `frontend-razor/MDMS.Web/` are independent clients. You only need to run the shared `MDMS.API` backend (plus PostgreSQL) and whichever frontend you want to use.

### 1. Clone the Repository

```bash
git clone <repository-url>
cd MDMS
```

### 2. Configure PostgreSQL & Backend Secrets

1. Start PostgreSQL and create an empty database named `MDMS_DB`:
   ```sql
   CREATE DATABASE "MDMS_DB";
   ```
2. Configure the database connection string, required JWT signing key (minimum 32 characters), and local development seed password using **.NET User Secrets** inside `backend/MDMS.API`:

   ```bash
   cd backend/MDMS.API
   dotnet user-secrets init
   dotnet user-secrets set "ConnectionStrings:DefaultConnection" "Host=localhost;Port=5432;Database=MDMS_DB;Username=postgres;Password=<your-postgres-password>"
   dotnet user-secrets set "Jwt:SigningKey" "<at-least-32-character-random-secret>"
   dotnet user-secrets set "Seed:DefaultPassword" "<your-local-dev-password>"
   ```

   > `Seed:DefaultPassword` is used only when seeding local development accounts and must be at least 8 characters with 1 uppercase letter, 1 lowercase letter, and 1 digit.
   >
   > Alternatively, you can supply these via environment variables (`ConnectionStrings__DefaultConnection`, `Jwt__SigningKey`, `Seed__DefaultPassword`).

3. **Optional — SMTP Email (Account Setup & Password Reset):**
   If `Smtp:Host` and `Smtp:SenderEmail` are left empty in Development, `SmtpEmailService` uses a simulated fallback (`EmailDeliveryStatus: "SimulatedInDevelopment"`). To test real email delivery (for example, via Gmail SMTP with a 16-character App Password), set `Smtp:Host`, `Smtp:Port` (`587`), `Smtp:UseSsl` (`true`), `Smtp:SenderEmail`, `Smtp:SenderName`, `Smtp:Username`, and `Smtp:Password` in User Secrets. See [backend/README.md](backend/README.md) for details.

### 3. Apply Migrations & Seed Development Data

Run from the **repository root** (`MDMS/`):

```bash
dotnet ef database update --project backend/MDMS.Infrastructure/MDMS.Infrastructure.csproj --startup-project backend/MDMS.API/MDMS.API.csproj
dotnet run --project backend/MDMS.API/MDMS.API.csproj -- --seed
dotnet run --project backend/MDMS.API/MDMS.API.csproj -- --verify-seed
```

### 4. Start the Shared Backend API

Run from `backend/MDMS.API/`:

```bash
cd backend/MDMS.API
dotnet run --launch-profile http
```

- **HTTP:** `http://localhost:5175` (used by default by both frontends)
- **HTTPS (with `--launch-profile https`):** `https://localhost:7218`
- **Swagger UI (Development):** `http://localhost:5175/swagger`
- **OpenAPI v1 JSON (Development):** `http://localhost:5175/openapi/v1.json`

### 5. Start the React Frontend (Optional)

Run from `frontend-react/`:

```bash
cd frontend-react
npm install
```

Create a local environment file if you need to customize the API URL or Google Maps key:

```bash
cp .env.example .env.local
```

Default values in `.env.example` point to `VITE_API_BASE_URL=http://localhost:5175`. Optionally set `VITE_GOOGLE_MAPS_API_KEY` in `.env.local` for Google Maps (if omitted, the Enterprise Zone Map falls back to OpenStreetMap/Leaflet).

Start the Vite dev server:

```bash
npm run dev
```

- **React App URL:** `http://localhost:5173`

### 6. Start the Razor Frontend (Optional)

`frontend-razor/MDMS.Web/appsettings.json` points `ApiSettings:BaseUrl` to `http://localhost:5175` by default. Optionally configure `GoogleMaps:ApiKey` via User Secrets or `GoogleMaps__ApiKey` (falls back to Leaflet/OpenStreetMap if omitted).

Run from `frontend-razor/MDMS.Web/`:

```bash
cd frontend-razor/MDMS.Web
dotnet run --launch-profile http
```

- **Razor App URL (HTTP):** `http://localhost:5180`
- **Razor App URL (HTTPS with `--launch-profile https`):** `https://localhost:7180`

---

## 8. Development Database

### Migration Workflow

- Schema changes live in `backend/MDMS.Infrastructure/Migrations/` (`InitialCreate`, `CompletePhase1Schema`, `IntegrateUnifiedIdentityAndPhase2Schema`, `AddUserPreferencesAndSessionActivity`).
- Apply pending migrations from the repository root:
  ```bash
  dotnet ef database update --project backend/MDMS.Infrastructure/MDMS.Infrastructure.csproj --startup-project backend/MDMS.API/MDMS.API.csproj
  ```

### Seeding & Verification

- `--seed` runs `MdmsDbSeeder.SeedAsync`, which is idempotent (it does not overwrite existing user passwords) and is **disabled when `ASPNETCORE_ENVIRONMENT=Production`**.
- `--verify-seed` runs `MdmsSeedValidator.ValidateAsync` to verify entity counts and relational integrity:
  - `4` Zones (Mangalore, Udupi, Surathkal, Mulki)
  - `54` Users (1 Enterprise Admin, 4 Zone Admins, 49 Consumers, including `mananarora1350@gmail.com`)
  - `61` Meters, `702` Bills, `21,358` BillDays, `55,725` MeterReadings, `27` Alerts, `30` Notifications, `53` AuditLogs

### Seeded Development Accounts

All seeded accounts use the local password you configured in `Seed:DefaultPassword`:

| Role | Name | Email | `UserId` | `ZoneId` |
|---|---|---|---|---|
| `EnterpriseAdmin` | Vikramaditya Kulkarni | `vikram.kulkarni@example.com` | `54` | `null` |
| `ZoneAdmin` (Mangalore) | Raghavendra Kamath | `raghavendra.kamath@example.com` | `1` | `1` |
| `ZoneAdmin` (Udupi) | Meenakshi Bhat | `meenakshi.bhat@example.com` | `14` | `2` |
| `ZoneAdmin` (Surathkal) | Prashanth Hegde | `prashanth.hegde@example.com` | `27` | `3` |
| `ZoneAdmin` (Mulki) | Deepika Alva | `deepika.alva@example.com` | `40` | `4` |
| `Consumer` (Default Demo) | Ananya Shenoy | `ananya.shenoy@example.com` | `2` | `1` |

### Resetting the Local Database

> **Warning (Destructive Operation):** `dotnet ef database drop --force` permanently deletes all data in the target database. Never run this command against shared, staging, or production databases.

Stop any running `MDMS.API` or `MDMS.Web` processes first to avoid file-lock build errors, then run from the repository root:

```bash
dotnet ef database drop --project backend/MDMS.Infrastructure/MDMS.Infrastructure.csproj --startup-project backend/MDMS.API/MDMS.API.csproj --force
dotnet ef database update --project backend/MDMS.Infrastructure/MDMS.Infrastructure.csproj --startup-project backend/MDMS.API/MDMS.API.csproj
dotnet run --project backend/MDMS.API/MDMS.API.csproj -- --seed
dotnet run --project backend/MDMS.API/MDMS.API.csproj -- --verify-seed
```

---

## 9. Available Commands

| Category | Working Directory | Command | Purpose |
|---|---|---|---|
| **Run Backend** | `backend/MDMS.API` | `dotnet run --launch-profile http` | Start API on `http://localhost:5175` |
| **Run React** | `frontend-react` | `npm run dev` | Start Vite dev server on `http://localhost:5173` |
| **Run Razor** | `frontend-razor/MDMS.Web` | `dotnet run --launch-profile http` | Start MVC app on `http://localhost:5180` |
| **Build Backend** | `backend/MDMS.API` | `dotnet build` | Build backend API and dependencies |
| **Build React** | `frontend-react` | `npm run build` | Type-check (`tsc -b`) and production Vite build |
| **Build Razor** | `frontend-razor/MDMS.Web` | `dotnet build` | Build Razor MVC application |
| **Test Backend** | Repository root | `dotnet test backend/MDMS.Tests/MDMS.Tests.csproj` | Run xUnit integration & OpenAPI tests |
| **Lint React** | `frontend-react` | `npm run lint` | Run ESLint checks |
| **Apply Migrations** | Repository root | `dotnet ef database update --project backend/MDMS.Infrastructure/MDMS.Infrastructure.csproj --startup-project backend/MDMS.API/MDMS.API.csproj` | Apply EF Core migrations to `MDMS_DB` |
| **Seed Database** | Repository root | `dotnet run --project backend/MDMS.API/MDMS.API.csproj -- --seed` | Populate development seed data |
| **Verify Seed** | Repository root | `dotnet run --project backend/MDMS.API/MDMS.API.csproj -- --verify-seed` | Validate seed counts and integrity |
| **i18n Check (React)** | `frontend-react` | `npm run check:i18n` | Verify translation key parity (`en`, `kn`, `hi`) |
| **i18n Check (Razor)** | Repository root | `node frontend-razor/scripts/check-i18n.mjs` | Verify `.resx` translation key parity (`en`, `kn`, `hi`) |

---

## 10. Internationalization

Both frontends support **English (`en`)**, **Kannada (`kn`)**, and **Hindi (`hi`)**, with English configured as the fallback locale and regional formatting mapped to `en-IN`, `kn-IN`, and `hi-IN`.

| Aspect | `frontend-react` | `frontend-razor` (`MDMS.Web`) |
|---|---|---|
| **Mechanism** | `i18next` + `react-i18next` | ASP.NET Core `IStringLocalizer<SharedResource>` |
| **Persistence** | `localStorage` (`mdms-language`) | `MDMS.Culture` cookie (`CookieRequestCultureProvider`) |
| **Resource Files** | `frontend-react/src/shared/i18n/locales/{en,kn,hi}.ts` | `frontend-razor/MDMS.Web/Resources/SharedResource.{en,kn,hi}.resx` |
| **Validation** | `npm run check:i18n` | `node frontend-razor/scripts/check-i18n.mjs` |

For key naming conventions, pluralization rules, and instructions for adding new strings or languages, see [docs/I18N.md](docs/I18N.md).

---

## 11. Project Documentation

- [AGENTS.md](AGENTS.md) — Monorepo conventions, layering rules, security invariants, and workflow guidelines
- [backend/README.md](backend/README.md) — Detailed backend setup, SMTP configuration, Swagger/OpenAPI usage, and read API reference
- [frontend-react/AGENTS.md](frontend-react/AGENTS.md) — React-specific architecture and coding conventions
- [docs/BACKEND.md](docs/BACKEND.md) — Backend architecture, PostgreSQL/EF Core conventions, and integrity rules
- [docs/DATA_MODEL.md](docs/DATA_MODEL.md) — Database schema, entities, and relationships
- [docs/API_CONTRACTS.md](docs/API_CONTRACTS.md) — Endpoint inventory and request/response contracts
- [docs/API_CONVENTIONS.md](docs/API_CONVENTIONS.md) — Paging, filtering, sorting, and error response (`ProblemDetails`) conventions
- [docs/DESIGN_SYSTEM.md](docs/DESIGN_SYSTEM.md) — Typography, color tokens, spacing, and theme specifications
- [docs/COMPONENTS.md](docs/COMPONENTS.md) — Shared React UI component contracts
- [docs/DOTNET_MVC_SHARED_UI.md](docs/DOTNET_MVC_SHARED_UI.md) — Shared Razor partials, View Components, and async table contracts
- [docs/I18N.md](docs/I18N.md) — Internationalization architecture and translation guide
- [docs/requirements/dotnet/MDMS_DOTNET_PHASE_1_REQUIREMENTS.md](docs/requirements/dotnet/MDMS_DOTNET_PHASE_1_REQUIREMENTS.md) — .NET & Razor Phase 1 requirements
- [docs/requirements/dotnet/MDMS_DOTNET_PHASE_2_REQUIREMENTS.md](docs/requirements/dotnet/MDMS_DOTNET_PHASE_2_REQUIREMENTS.md) — .NET & Razor Phase 2 requirements
- [docs/requirements/react/PHASE_1_REQUIREMENTS.md](docs/requirements/react/PHASE_1_REQUIREMENTS.md) — React Phase 1 requirements
- [docs/requirements/react/PHASE_2_REQUIREMENTS.md](docs/requirements/react/PHASE_2_REQUIREMENTS.md) — React Phase 2 requirements

---

## 12. Development Guidelines

- **Backend layering:** Keep controllers in `MDMS.API` thin; place business logic and validation in `MDMS.Application` and EF Core persistence in `MDMS.Infrastructure`. Never expose EF Core entities directly from API endpoints.
- **Authorization & scoping:** Never trust client-supplied `userId`, `role`, or `zoneId`. Enforce authorization scope in PostgreSQL queries before filtering, counting, sorting, or aggregating.
- **Razor API boundary:** `MDMS.Web` must have no direct database access and must communicate exclusively through `IMdmsApiClient` and `IAuthApiClient`. Use `[ValidateAntiForgeryToken]` on state-changing `POST` actions and reuse the shared async table mechanism (`mdms-data-table.js`).
- **Shared UI & i18n parity:** Reuse existing shared components documented in [docs/COMPONENTS.md](docs/COMPONENTS.md) and [docs/DOTNET_MVC_SHARED_UI.md](docs/DOTNET_MVC_SHARED_UI.md), preserve light/dark theme tokens from [docs/DESIGN_SYSTEM.md](docs/DESIGN_SYSTEM.md), and keep `en`, `kn`, and `hi` translation keys synchronized.
- **Secrets & generated artifacts:** Never commit connection strings, JWT signing keys, SMTP passwords, `.env.local` files, or build artifacts (`bin/`, `obj/`, `node_modules/`, `dist/`).

Refer to [AGENTS.md](AGENTS.md) for the complete set of engineering standards and workflow rules.
