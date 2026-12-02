# AGENTS.md — MDMS

## Project and scope

MDMS (Meter Data Management System) is a Vite + React + TypeScript application for three roles: End-user, Zone Admin and Enterprise. The application name is undecided; use MDMS throughout.

Work only on Phase 1: Foundation and Navigation. Use JSON Server for read-only data (GET). Forms validate without persisting changes. Authentication is screens and validation only; retain the temporary role switcher. Implement only behavior required by the Phase 1 brief. Do not implement a backend or database integration in this phase.

## Required context

| Reference (relative to `frontend-react/`)        | Use                                                                                                                                         |
|-------------------------------------------------|---------------------------------------------------------------------------------------------------------------------------------------------|
| `../docs/requirements/react/PHASE_1_REQUIREMENTS.md` | Functional requirements, routes, architecture, shared components, data rules and Git workflow.                                         |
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
- Use the shared Axios instance in `src/services/http.ts` and typed feature service functions. No Axios calls inside JSX. Type data shapes and props; avoid `any`.
- Reuse the existing dependencies and conventions. Add only dependencies necessary for the assigned task. Avoid unrelated refactors and speculative abstractions.
- Whenever a shared component is created or its public API or behavior is modified, update `docs/COMPONENTS.md` as part of the same task. Document its purpose, import path, props, types, usage patterns, relevant behavior and integration constraints. Keep the documentation concise and consistent with the actual implementation.

## UI consistency

- Follow the Apple-inspired refinement, precision and restraint described in the design system, without imitating Apple products. All three roles should feel like one product.
- Preserve the approved visual language in both light and dark modes. Use semantic utilities such as `bg-background`, `bg-card`, `text-foreground`, `border-border` and chart CSS variables. Reuse existing utilities such as `panel`, `num` and `eyebrow`. Do not hardcode theme colors or create separate role palettes.
- Reuse the shared components required by §3.3 wherever applicable. Inspect their actual APIs. If a required shared component or variant is missing, coordinate with its owner rather than creating a competing implementation.
- Keep feature-specific composition and responsive arrangements flexible within the design system. Do not add unnecessary metrics, actions or decorative UI.
- Ensure applicable loading, empty and error states, form validation, keyboard focus and responsive behavior. Coordinate global token or shared component changes with teammates.

## Data consistency

- Use one coordinated JSON Server dataset and shared types. Follow §4 for collections, minimum data quantities and the data generation script.
- Respect role-specific data scope: End-user sees own data, Zone Admin sees its zone, Enterprise sees all zones. This is data selection, not authorization.
- Each meter belongs to exactly one customer and one zone; customers may own multiple meters. Keep IDs, relationships, statuses and displayed totals consistent across roles.
- Use the installed JSON Server version's filtering, sorting and pagination options. Do not fetch all records merely to filter them in the browser.
- Coordinate changes to shared data contracts and services; do not create independent per-role datasets.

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
