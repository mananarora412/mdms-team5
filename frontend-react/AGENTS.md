# AGENTS.md — MDMS

## Project and scope

MDMS (Meter Data Management System) is a Vite + React + TypeScript application for three roles: End-user, Zone Admin and Enterprise. Use `MDMS` throughout as the application name.

**Active phase: Phase 3 (Depth and Integration).** Phase 3 builds live reading updates (SignalR with polling fallback), official slab & fixed-rate billing views, Razorpay Test Mode & mock checkout with PDF receipts, bulk meter commands, automated alerts, notification delivery, enterprise policy/audit completeness, automated Vitest UI tests, and deployment on top of the Phase 2 JWT-secured ASP.NET Core Web API (`VITE_API_BASE_URL`). Both `frontend-react/` and `frontend-razor/` share the same backend and must maintain functional parity.

## Required context

| Reference (relative to `frontend-react/`)        | Use                                                                                                                                         |
|-------------------------------------------------|---------------------------------------------------------------------------------------------------------------------------------------------|
| `../AGENTS.md`                                  | Monorepo-wide Phase 3 architecture, security rules, ownership, and workflow.                                                                |
| `../docs/requirements/PHASE_3_DECISIONS.md`     | Authoritative Phase 3 project decisions, tariff/payment conflict resolutions, and technical constraints.                                    |
| `../docs/PHASE_3_FOUNDATION_DESIGN.md`          | Shared Phase 3 API contracts, DTOs, SignalR invalidation payloads, and handoff specifications.                                              |
| `../docs/requirements/react/PHASE_3_REQUIREMENTS.md` | Phase 3 functional requirements, official tariff, payments, live data, alerts, quality/Vitest, and evaluation criteria.                 |
| `../docs/requirements/react/PHASE_2_REQUIREMENTS.md` | Retained Phase 2 behaviour, authentication, and server-side table requirements.                                                         |
| `../docs/requirements/MDMS_PHASE_3_EXECUTION_PLAN.md` | Authoritative task IDs, dependencies, and handoff gates.                                                                                |
| `../docs/DESIGN_SYSTEM.md`                      | Visual direction, UI conventions, component patterns, responsiveness and accessibility.                                                     |
| `../docs/COMPONENTS.md`                         | Shared reusable component API contracts, props, types, usage patterns and DataTable integration guidelines.                                 |
| `src/styles/globals.css`                        | Semantic design tokens, Tailwind CSS v4 theme mappings and shared utilities.                                                                |

Before implementing a task:

- Read the relevant requirements sections, including applicable common requirements (§§1, 3.1–3.3, 4 and 5). Use §§3.4–3.8 for the assigned screens and §8 for evaluation criteria.
- For UI work, read the relevant design system sections, including visual direction and review guidance, and inspect the imported global stylesheet.
- Inspect existing relevant shared components, layout, types, services and data before creating or changing them. Their actual exports and props are the implementation contract; do not assume unavailable components or invent their APIs.
- Inspect only the configuration and neighboring code needed for the task. If a reference has moved, locate it once. Do not scan the entire repository or unrelated features.

The requirements govern scope and behavior; the design system governs visual intent; the imported stylesheet governs token values. Raise material conflicts rather than silently changing these sources.

## Implementation conventions

- Follow the feature-based structure in the brief: `auth`, `end-user`, `zone` and `enterprise`, with components, pages, services and types. Keep genuinely reusable code shared.
- Centralize routes in `src/app/routes.tsx` using `createBrowserRouter`, `RouterProvider`, nested layouts, lazy-loaded pages and an error element.
- Use one shared `AppLayout` with role-configured navigation, a persistent theme switch and the shared Profile and Settings page.
- Use the named `apiClient` from `src/services/http.ts` (`VITE_API_BASE_URL`) and typed feature service functions for all backend endpoints. Never make raw HTTP calls inside JSX or fall back to JSON Server/mock data when a secured backend request fails.
- Use `useAuth()` (`AuthProvider`) for authenticated user identity (`user.userId`, `user.role`, `user.zoneId`, `user.zoneName`, `logout`) and `RequireAuth` / `PublicOnlyRoute` in `src/app/routes.tsx`. Never hardcode demo user IDs, roles, or zones, and never log tokens, Razorpay secrets, or credentials.
- Reuse shared backend contracts in `src/shared/types/api.ts`: numeric `EntityId`/`LongEntityId`, `MdmsRole` (`"EnterpriseAdmin" | "ZoneAdmin" | "Consumer"`), `PagedQuery`/`PagedResult<T>`, `toDataTablePage`, `toPagedQueryParams`, and `ApiError`/`isApiError` (`ProblemDetails`/`ValidationProblemDetails`).
- **Backend-centralized business logic:** Do not implement client-side tariff arithmetic, alert rule evaluation, or payment verification; consume authoritative backend responses and SignalR invalidations (`M09`) with bounded polling fallback.
- Reuse existing shared components and dependencies (`DataTable`, `ChartCard`, `LocationPickerMap`, `chartContext.ts`, `sonner`). Add only dependencies necessary for the assigned task (e.g., SignalR client, Vitest/Testing Library). Avoid unrelated refactors and speculative abstractions.
- Whenever a shared component is created or its public API or behavior is modified, update `docs/COMPONENTS.md` as part of the same task. Document its purpose, import path, props, types, usage patterns, relevant behavior and integration constraints. Keep the documentation concise and consistent with the actual implementation.

## UI consistency

- Follow the Apple-inspired refinement, precision and restraint described in the design system, without imitating Apple products. All three roles should feel like one product.
- Preserve the approved visual language in both light and dark modes. Use semantic utilities such as `bg-background`, `bg-card`, `text-foreground`, `border-border` and chart CSS variables. Reuse existing utilities such as `panel`, `num` and `eyebrow`. Do not hardcode theme colors or create separate role palettes.
- Reuse the shared components required by §3.3 wherever applicable. Inspect their actual APIs. If a required shared component or variant is missing, coordinate with its owner rather than creating a competing implementation.
- Keep feature-specific composition and responsive arrangements flexible within the design system. Do not add unnecessary metrics, actions or decorative UI.
- Ensure applicable loading, empty and error states, form validation, keyboard focus and responsive behavior. Coordinate global token or shared component changes with teammates.

## Data consistency

- In Phase 3, consume the shared authenticated `.NET` API (`VITE_API_BASE_URL`) using typed DTOs and numeric domain IDs; derive role/zone scope from the authenticated session (`AuthContext` / `me`), not client-side demo IDs.
- Each meter belongs to exactly one customer and one zone; customers may own multiple meters. Keep IDs, relationships, statuses, and displayed totals consistent with the backend.
- Use server-side `/paged` endpoints for search, filtering, sorting and pagination, preserving URL query state (`useSearchParams`) where required. Do not fetch all records merely to filter them in the browser.
- Coordinate changes to shared API client (`src/services/http.ts`), SignalR client (`M09`), auth session, and data contracts with Manan before editing; do not independently change agreed shared interfaces.

## Team workflow and execution

- Work within the assigned task and role. Preserve teammates' changes and coordinate modifications to shared code, configuration and data.
- Follow §5 of the requirements: task branches, no direct work on `main`, small clear commits, pull requests and teammate review.
- Once sufficient context is available, implement directly. Make low-risk decisions independently; ask only when a material ambiguity or shared dependency blocks progress.
- Do not expand the task into a repository-wide audit, unrelated cleanup or additional documentation.

## Completion

Verify the changed behavior against the relevant requirements and design system. For UI changes, check both themes and smaller screens where possible. Run applicable existing build, lint, type-check and test commands. Review the diff and remove temporary verification code.

Fix task-related failures; report unrelated failures rather than expanding scope. Stop once the assigned acceptance criteria and relevant checks are complete.

Report concisely what changed, verification results (passed, failed or not run), and any remaining blockers or shared changes requiring coordination.

Ensure `docs/COMPONENTS.md` is updated for any new or modified shared component contracts before completing the task.
