# MDMS --- Design System

**Version 2.2 · Phase 1 · 24 November 2026**

**Naming status:** The application name is yet to be decided. Until the team approves a name, refer to the application only as MDMS (Meter Data Management System) in documentation, UI labels, page titles and new code. The Lovable prototype name is not an approved product name.

This is the shared visual specification for End-user, Zone Admin and Enterprise across both `frontend-react/` and `frontend-razor/`. For `frontend-razor/` (ASP.NET Core MVC + Razor Views), developers and coding agents must replicate the exact same UI, layout, tokens, light/dark themes, and component visual structure as `frontend-react/` using Bootstrap, Razor partials/View Components, custom CSS tokens, and Chart.js. It is not a component API contract, screen-by-screen functional specification or architecture guide.

## 1. Authority and freedom

-   **REQUIRED:** Phase 1 brief requirements and team-approved visual rules. Follow these.
-   **REFERENCE:** verified Lovable implementation details. Preserve the visual pattern when porting or extending it; do not treat every prototype layout or behavior as a requirement.
-   **RECOMMENDED:** additions for usability, accessibility or consistency, not claims about the original prototype.
-   **FLEXIBLE:** developer decisions within the shared visual language.

The Phase 1 PDF governs functionality and scope. The team's shared stylesheet and components govern actual tokens, variants and component APIs. This document governs visual intent and new screen design. The Lovable source is a reference, not the target application architecture. If these sources conflict, follow the brief for functionality and raise visual conflicts with the shared component owner rather than introducing a local override.

**REQUIRED --- team decisions:** retain the Lovable visual identity, existing copper/mineral palette and Geist typography; support both themes equally; balance comfortable dashboards with compact management tables; use shared components and semantic tokens across all roles. Developers may choose page composition, grid proportions, content grouping, feature-specific components and internal implementation. No separate component-contract document is required: inspect the actual shared component exports and types.

## 2. Visual direction

### Design ambition

**REQUIRED --- team-approved design goal:** MDMS should feel like an enterprise energy management product designed with Apple's level of visual refinement, precision, restraint and attention to detail, while retaining its own distinctive identity. The objective is not to imitate macOS or iOS, but to apply the same principles of thoughtful design to a data-intensive operational application.

-   **Premium, not flashy:** achieve sophistication through typography, alignment, spacing, subtle depth and carefully selected colors.
-   **Intentional simplicity:** every visual element should serve a purpose; remove unnecessary decoration and visual noise.
-   **Precision:** maintain consistent alignment, proportions, iconography and numerical presentation.
-   **Distinctive identity:** use the existing copper accent and mineral palette rather than a generic enterprise dashboard aesthetic.
-   **Equal theme quality:** light and dark modes must both feel deliberately designed, not mechanically inverted.
-   **Functional elegance:** balance visual refinement with the information density required by an MDMS.
-   **Polished interactions:** use subtle, purposeful transitions and responsive feedback without distracting from the task.
-   **Cohesive experience:** all three roles should feel like different workspaces within the same carefully designed product, not independently designed applications.

When designing a new screen, prioritize clarity, consistency and visual refinement over novelty. The Lovable implementation is the primary visual reference for interpreting these principles. This ambition guides developer discretion; it does not prescribe additional component APIs, fixed page layouts or new functionality.

### Visual language

**REQUIRED:** MDMS is a quiet, premium operational interface. Warm porcelain and white surfaces in light mode; warm graphite and layered charcoal in dark mode. Copper highlights primary actions and selected elements. Mineral jade, orchid and periwinkle support charts; semantic colors communicate status. Use clear hierarchy, tabular figures, fine borders and restrained shadows. Avoid decorative gradients, neon, heavy shadows, glass-style cards, 3D charts and unrelated accent palettes. The reference header's subtle backdrop treatment is acceptable.

**FLEXIBLE:** new pages need not replicate a dashboard layout. Prefer the simplest arrangement that makes the required information and actions clear. Do not add metrics or actions merely to fill space.

## 3. Theme and tokens

**REFERENCE:** `src/styles.css` in the Lovable ZIP matches the supplied `styles.css` byte for byte. It uses Tailwind CSS v4, OKLCH semantic variables, `@theme inline` aliases and the `.dark` class. The following values are extracted directly, not estimated from screenshots. The shared stylesheet is canonical; this table is a reference snapshot, not a second implementation.

**REQUIRED:** use semantic utilities such as `bg-background`, `bg-card`, `text-foreground`, `text-muted-foreground`, `border-border`, `bg-primary`, `text-primary-foreground`. Use `var(--chart-1)` etc. for chart library properties. Do not hardcode theme colors in feature code or create per-role palettes. Changes for contrast or new shared variants belong in the shared implementation.

  --------------------------------------------------------------------------------------------------
  CSS variable                     Light (`:root`)                   Dark (`.dark`)
  -------------------------------- --------------------------------- -------------------------------
  `--radius`                       `0.75rem`                         Inherited

  `--background`                   `oklch(0.974 0.004 78)`           `oklch(0.158 0.003 60)`

  `--foreground`                   `oklch(0.205 0.008 55)`           `oklch(0.945 0.004 80)`

  `--card`                         `oklch(1 0 0)`                    `oklch(0.198 0.004 60)`

  `--card-foreground`              `oklch(0.205 0.008 55)`           `oklch(0.945 0.004 80)`

  `--popover`                      `oklch(1 0 0)`                    `oklch(0.225 0.005 60)`

  `--popover-foreground`           `oklch(0.205 0.008 55)`           `oklch(0.945 0.004 80)`

  `--primary`                      `oklch(0.629 0.164 36.8)`         `oklch(0.665 0.158 38)`

  `--primary-foreground`           `oklch(0.99 0.004 60)`            `oklch(0.99 0.004 60)`

  `--primary-soft`                 `oklch(0.629 0.164 36.8 / 10%)`   `oklch(0.665 0.158 38 / 14%)`

  `--secondary`                    `oklch(0.955 0.005 75)`           `oklch(0.24 0.005 60)`

  `--secondary-foreground`         `oklch(0.27 0.008 55)`            `oklch(0.9 0.004 80)`

  `--muted`                        `oklch(0.958 0.005 75)`           `oklch(0.235 0.004 60)`

  `--muted-foreground`             `oklch(0.49 0.009 60)`            `oklch(0.68 0.007 70)`

  `--subtle-foreground`            `oklch(0.63 0.008 65)`            `oklch(0.54 0.007 65)`

  `--accent`                       `oklch(0.948 0.006 72)`           `oklch(0.25 0.005 60)`

  `--accent-foreground`            `oklch(0.205 0.008 55)`           `oklch(0.945 0.004 80)`

  `--surface`                      `oklch(0.982 0.003 78)`           `oklch(0.178 0.004 60)`

  `--surface-hover`                `oklch(0.962 0.005 75)`           `oklch(0.228 0.005 60)`

  `--destructive`                  `oklch(0.55 0.19 22)`             `oklch(0.66 0.17 22)`

  `--destructive-foreground`       `oklch(0.99 0 0)`                 `oklch(0.99 0 0)`

  `--destructive-soft`             `oklch(0.55 0.19 22 / 9%)`        `oklch(0.66 0.17 22 / 14%)`

  `--success`                      `oklch(0.56 0.11 160)`            `oklch(0.72 0.1 160)`

  `--success-soft`                 `oklch(0.56 0.11 160 / 10%)`      `oklch(0.72 0.1 160 / 13%)`

  `--warning`                      `oklch(0.64 0.13 72)`             `oklch(0.8 0.12 80)`

  `--warning-soft`                 `oklch(0.72 0.14 78 / 14%)`       `oklch(0.8 0.12 80 / 13%)`

  `--info`                         `oklch(0.55 0.08 260)`            `oklch(0.72 0.07 262)`

  `--info-soft`                    `oklch(0.55 0.08 260 / 10%)`      `oklch(0.72 0.07 262 / 13%)`

  `--neutral-soft`                 `oklch(0.5 0.01 60 / 8%)`         `oklch(1 0 0 / 6%)`

  `--border`                       `oklch(0.91 0.005 75)`            `oklch(0.265 0.005 60)`

  `--border-strong`                `oklch(0.86 0.006 72)`            `oklch(0.32 0.006 60)`

  `--input`                        `oklch(0.9 0.006 75)`             `oklch(0.29 0.005 60)`

  `--ring`                         `oklch(0.629 0.164 36.8 / 45%)`   `oklch(0.665 0.158 38 / 50%)`

  `--chart-1`                      `oklch(0.629 0.164 36.8)`         `oklch(0.665 0.158 38)`

  `--chart-2`                      `oklch(0.6 0.075 172)`            `oklch(0.72 0.07 172)`

  `--chart-3`                      `oklch(0.6 0.07 335)`             `oklch(0.7 0.065 335)`

  `--chart-4`                      `oklch(0.6 0.075 268)`            `oklch(0.72 0.065 268)`

  `--chart-5`                      `oklch(0.85 0.006 72)`            `oklch(0.36 0.006 60)`

  `--chart-grid`                   `oklch(0.92 0.004 75)`            `oklch(0.255 0.004 60)`

  `--sidebar`                      `oklch(0.948 0.005 75)`           `oklch(0.182 0.005 55)`

  `--sidebar-foreground`           `oklch(0.27 0.008 55)`            `oklch(0.86 0.005 75)`

  `--sidebar-muted`                `oklch(0.55 0.008 60)`            `oklch(0.58 0.007 65)`

  `--sidebar-primary`              `oklch(0.629 0.164 36.8)`         `oklch(0.665 0.158 38)`

  `--sidebar-primary-foreground`   `oklch(0.99 0 0)`                 `oklch(0.99 0 0)`

  `--sidebar-accent`               `oklch(0.915 0.006 72)`           `oklch(0.235 0.006 55)`

  `--sidebar-accent-foreground`    `oklch(0.205 0.008 55)`           `oklch(0.96 0.004 80)`

  `--sidebar-border`               `oklch(0.9 0.006 72)`             `oklch(0.245 0.005 55)`

  `--sidebar-ring`                 `oklch(0.629 0.164 36.8 / 45%)`   `oklch(0.665 0.158 38 / 50%)`
  --------------------------------------------------------------------------------------------------

### Token usage

-   Canvas: `background`; panels: `card`; floating menus/dialogs: `popover`; nested areas: `surface`; hover: `surface-hover`.
-   Text: `foreground` for main content, `muted-foreground` for supporting content, `subtle-foreground` for low-emphasis labels only when contrast is adequate.
-   Primary is copper; `accent` is a neutral interaction surface, not a second brand color. Use `primary-soft` for restrained selection or emphasis.
-   Status: `success`, `warning`, `destructive`, `info`, and their soft backgrounds; `neutral-soft` for neutral states. Use sidebar-specific tokens within navigation.
-   Charts: chart-1 copper, chart-2 jade, chart-3 orchid, chart-4 periwinkle, chart-5 neutral comparison, chart-grid for gridlines.

### Surfaces and radii

**REFERENCE:** base radius 12px; derived sm/md/lg/xl/2xl radii 6/8/10/12/16px at a 16px root. `panel` applies card background, 1px border, 16px radius and card shadow. Use the shared panel style instead of rebuilding cards. Buttons and badges are pills; inputs are 8px radius. Shadows are defined centrally:

-   `shadow-card-value` light: `0 1px 0 oklch(0.3 0.01 60 / 3%), 0 1px 2px oklch(0.3 0.01 60 / 4%)`; dark: `0 1px 0 oklch(1 0 0 / 2.5%) inset, 0 1px 2px oklch(0 0 0 / 30%)`.
-   `shadow-pop-value` light: `0 12px 32px -12px oklch(0.3 0.01 60 / 18%), 0 2px 6px oklch(0.3 0.01 60 / 6%)`; dark: `0 16px 40px -12px oklch(0 0 0 / 60%), 0 0 0 1px oklch(1 0 0 / 4%)`.

### Theme behavior

**REQUIRED (brief §3.2):** one working light/dark switch, remembered across reloads, shared by all roles. Both themes must cover charts, overlays, forms, utility and auth screens.

**REFERENCE:** `src/lib/theme.tsx` uses a prototype-specific localStorage key, dark fallback, root `.dark` class and pre-paint initialization. `ThemeToggle` is a 60 × 32px pill with 26px thumb and 14px Sun/Moon icons. Use a neutral MDMS storage key in new code. Preserve the appearance and avoid a flash of the wrong theme; the provider implementation is flexible. CSS sets native `color-scheme` for both themes.

## 4. Typography, spacing and motion

**REFERENCE:** Geist (400/500/600/700), Geist Mono (400/500), with system fallbacks in the stylesheet. The Lovable root loads these fonts; ensure they are actually available in the target app. `num` applies tabular numerals, `tnum`/`ss01` and −.01em tracking. Use it for metrics, monetary values, readings and aligned numeric columns. Mono is available for identifiers when appropriate, not for general prose.

  ---------------------------------------------------------------------------------------------------
  Element                         Reference size / treatment
  ------------------------------- -------------------------------------------------------------------
  Page title                      26px base, 28px from sm; 600, tight line height, −.035em tracking

  Page subtitle                   13.5px, muted

  Chart panel title               14px, 600

  Chart description / KPI label   12.5px; KPI label 500

  KPI value                       28px, 600, line-height 1, −.03em tracking

  KPI unit                        13px, 500

  Table body / header             13px / 11.5px, header 500

  Button                          13px, 500

  Eyebrow utility                 11px/16px, 500, uppercase, .06em tracking
  ---------------------------------------------------------------------------------------------------

**REFERENCE:** typical dashboard gap 16px; KPI padding 16px; chart panel horizontal padding 20px. Use the existing Tailwind spacing scale. `transition-soft` is 200ms with `cubic-bezier(0.22, 1, 0.36, 1)`; theme cross-fade 220ms; `animate-rise` 420ms with 4px travel. Avoid unnecessary motion; do not pulse static status indicators to imply live data.

**FLEXIBLE:** section heading sizes and spacing for new screens may follow the nearest existing pattern. Do not invent a parallel typography scale. **RECOMMENDED:** respect reduced-motion preferences and avoid replaying entrance animations on every filter change.

## 5. Shared shell and navigation

**REQUIRED (brief §3.2):** one AppLayout with role-configured sidebar, active page indication, collapsibility on smaller screens, the provisional MDMS label, static unread notification count, persistent theme switch, visual-only language selector, and profile menu with Profile, Settings and Logout. Profile & Settings is one shared page. The temporary demo role switcher must allow access to all three roles; its location is flexible.

  --------------------------------------------------------------------------------------------------------------------------------------
  Role         Sidebar items (brief)
  ------------ -------------------------------------------------------------------------------------------------------------------------
  End-user     Dashboard; Bills & Payments; Meter Data; Alerts

  Zone Admin   Dashboard; Meter Management; User Management; Reports & Analytics; Alerts; Settings

  Enterprise   Dashboard; Zone Management; Meter Management; User & Role Management; Reports & Analytics; Alerts; Audit Logs; Settings
  --------------------------------------------------------------------------------------------------------------------------------------

**REFERENCE --- AppShell and PageHeader:**

  ----------------------------------------------------------------------------------------------------------------------------------
  Element                    Lovable geometry
  -------------------------- -------------------------------------------------------------------------------------------------------
  Desktop sidebar            Fixed 248px, visible from lg (1024px)

  Narrow-screen navigation   264px left drawer

  Header                     Sticky, 56px high, fine bottom border

  Main content               Max 1440px, centered; horizontal padding 16/24/32px at base/sm/lg; top 24px (28px at lg), bottom 48px

  PageHeader                 24px bottom margin, wrapping actions, 16px gap, subtitle 6px below title

  Navigation icons           Lucide, 15px, stroke 1.8; active copper indicator 2 × 16px

  Navigation groups          10.5px uppercase labels, .08em tracking

  Brand                      Reference 28px four-cell mark with copper upper-right cell; final branding undecided
  ----------------------------------------------------------------------------------------------------------------------------------

Use the shared shell rather than recreating it. Preserve active styling on detail routes as well as list routes. A desktop collapsed rail, global search, utility switcher and live system footer are not required by the brief. Do not port them as functional features just because they appear in Lovable.

## 6. Shared component visual patterns

**REQUIRED (brief §3.3):** build once and reuse StatCard, generic DataTable, StatusBadge, ChartCard + TimeRangeToggle, PageHeader, Modal + ConfirmDialog, form fields (Input, Select, Toggle, password visibility and errors), Tabs, Pagination, EmptyState, Loader/Skeleton and Toast. Use the team's implemented APIs; no prescribed prop names or internal state design here. If a component is missing, coordinate with the shared component owner rather than creating a competing implementation.

### Cards and page headers

**REFERENCE:** StatCard uses `panel`, 16px padding, 24px icon container and 14px icon. Label and icon sit above the main number, with 16px vertical separation; optional context/delta/caption below; optional footer separated by a fine border and 12px top padding. Alert tone uses a destructive-soft icon treatment rather than coloring the entire card. Use deltas only when supported by data; an increase is not automatically good.

PageHeader places title/subtitle on the left and wrapping actions on the right. Use the shared pattern on list/detail pages. **FLEXIBLE:** welcome headers and detail summaries can adapt to content; avoid redundant titles and decorative hero sections.

### Buttons, fields and selection

**REFERENCE:** shared Button is pill-shaped, default 32px high, small 28px, large 40px, icon 32px or small 28px. Copper primary, neutral outline/secondary, ghost for low emphasis, destructive for dangerous actions, link for inline navigation. Default input 36px high, 8px radius, 12px horizontal padding; 16px text on mobile and 14px from md. Tabs use a 36px muted track with 4px padding and selected neutral surface. SegmentedControl uses a muted pill track with 2px padding/gap, 24px small or 28px medium segments; selected card fill and fine ring.

**RECOMMENDED:** keep primary actions visually prominent without an arbitrary maximum count. Use visible labels, helper text and field-specific errors; placeholders are not labels. Group related fields and allow wrapping. Preserve keyboard focus, disabled/loading appearance and accessible touch targets. Dialogs use popover/card surfaces, clear titles and actions; confirm destructive intent without implying persistence. Form layout and validation timing are flexible subject to the brief.

### Tables and lists

**REFERENCE:** DataTable uses 36px sticky header, 52px regular or 44px dense rows, 16px horizontal cell padding (20px at edges), 13px body, 11.5px header, horizontal dividers, subtle hover and local horizontal overflow. Sort icons are compact; numeric columns can align right. Use the same table for zone and enterprise meter management, adding zone context where required.

**REQUIRED:** generic table supports configured columns, sorting, pagination, search, loading/empty states, row-action menu and optional selection (brief §3.3). Required page columns and filters come from the brief, not Lovable mock data. **RECOMMENDED:** place search and filters together above the table; keep pagination below; use meaningful empty and no-results messages. Row actions must be keyboard accessible. Do not hide required information without an accessible alternative. Developers choose widths, filters and responsive grouping appropriate to the data.

### Status and feedback

**REFERENCE:** StatusBadge uses a pill, inset ring, soft semantic fill, 6px optional dot, 20px small (11px text, 8px horizontal padding) or 24px medium (12px text, 10px padding). The prototype uses success/warning/danger/info/neutral/primary tones. Its meter statuses are prototype-specific and must not replace the brief's domain statuses.

**RECOMMENDED mapping:** Active/Paid → success; Deactivated → neutral; Pending/Warning → warning; Overdue/Critical → destructive; informational states → info. Use the actual domain labels and centralized mapping. Always include readable status text. Unread notifications should stand out through weight or a marker, not color alone. Loading skeletons should resemble the final layout; empty states explain the absence of data; errors explain the failure and offer retry when supported. Toasts are for truthful feedback, not simulated persistence.

## 7. Charts and data presentation

**REFERENCE:** Lovable uses Recharts and ChartPanel (target shared ChartCard). Header has 20px horizontal / 16px top padding; body 20px horizontal/bottom, 16px top; footer 20px horizontal / 12px vertical. Tooltip uses popover, border, pop shadow, 10px radius, 168px minimum width, 12px horizontal / 10px vertical padding. Use shared chart styling, not independently styled charts.

  ------------------------------------------------------------------------------------------------------------------------------------------------------------------------
  Pattern                  Lovable reference
  ------------------------ -----------------------------------------------------------------------------------------------------------------------------------------------
  Consumption line chart   Minimum plot height 300px; current copper 2px stroke; previous periwinkle 1.5px dashed stroke; 11px ticks; active dot radius 4px

  Zone comparison bars     264px plot; jade current and neutral previous; copper dashed network average where relevant; bars max 30px, radii \[4,4,1,1\]; 11--12px ticks

  Comparison treatment     `hatch` utility for previous-period bars; labeled legends and shared tooltip
  ------------------------------------------------------------------------------------------------------------------------------------------------------------------------

**REQUIRED:** chart types, periods and series follow the brief. In particular, end-user dashboard Day = hourly midnight-to-midnight, Week = daily, Month = weeks 1--5, Year = monthly. Meter Data has current/previous lines and Day/Week/Month; Zone dashboard Week/Month; Enterprise dashboard average consumption per zone bar chart. Enterprise meter management also has a consumption-by-zone chart, user management a donut with year selector, reports grouped bars with period filter. Do not copy Lovable period labels or extra series where they conflict with required data.

**RECOMMENDED:** label units and periods; use tabular numbers, subdued gridlines and clear legends. Bar charts should start at zero for magnitude comparisons. Use line styles, patterns or labels in addition to color; provide readable summaries or data alternatives. Use `kWh` for energy, `kW` for power only if relevant. Format currency in INR and use consistent Indian number/date formatting. Missing readings are not zero. **FLEXIBLE:** plot heights, legends and arrangement may adapt to available space; do not add comparison series or averages unsupported by the data.

## 8. Screen composition and responsiveness

**REFERENCE:** customer dashboard KPI grid is one column at base, two from sm (640px), four from xl (1280px), with 16px gaps. Chart and actions use an 8:4 split at xl. These are reference patterns, not universal grid rules. The zone comparison chart stacks its summary below the plot until xl, where the summary is 220px wide.

**REQUIRED:** all three roles share the visual system and retain their required content and scope. End-user dashboard has four required KPIs; Zone Admin and Enterprise each have three. Use the brief for exact metrics, navigation and fields. Zone Admin sees one zone; Enterprise sees all zones; End-user sees own data. Do not invent a different shell for each role.

**FLEXIBLE:** new detail pages, reports, settings, auth and utility screens can use appropriate card groupings, grids, tabs and form layouts. Authentication and utility pages need not use the signed-in sidebar. Keep them visually related through the same fonts, tokens, buttons and fields. No registration page. Preserve the required auth flow and utility states.

**RECOMMENDED:** let cards wrap, keep main content shrinkable, avoid page-level horizontal overflow, allow complex tables to scroll locally, and ensure chart legends and actions remain usable on narrow screens. Use actual shared breakpoints rather than inventing per-page breakpoint systems. Test desktop, narrow mobile and both themes; 375px, 768px and 1440px are useful sample widths, not mandatory fixed layouts.

## 9. Accessibility and necessary corrections

**RECOMMENDED engineering baseline (not verified Lovable compliance):** target WCAG 2.2 AA. Check rendered normal text contrast (4.5:1), large text (3:1), meaningful non-text controls and focus indicators (3:1 where applicable). The existing copper/white pair, subtle labels, status tones and low-opacity rings need verification; do not assume they pass. Correct failures centrally with the shared component owner, preserving the palette's character.

-   Use semantic headings, landmarks, labeled fields, accessible names for icon-only controls and visible keyboard focus. Ensure menus, drawers and dialogs manage focus and can be dismissed by keyboard.
-   Make sortable headers announce sort state; use accessible row actions; implement keyboard behavior appropriate to tabs or segmented controls.
-   Provide non-color status cues and accessible chart summaries/data alternatives. The prototype removes Recharts outlines; do not suppress focus on interactive chart elements without a visible replacement.
-   Support zoom, text wrapping and adequate target size/spacing (WCAG 2.2 AA minimum target size 24 CSS px or applicable exceptions). Larger touch targets are useful on mobile.
-   Respect reduced motion, announce validation/errors where appropriate and avoid animation that suggests static data is live.

These are necessary quality recommendations, not additional business features or mandatory component API choices.

## 10. Phase 1 guardrails

**REQUIRED (brief §§3--4):** GET-only JSON Server data; forms validate without saving; no real authentication, role enforcement, emails, payments, maps, import/export, translations, automatic alerts or live data. The brief explicitly requires simulated auth confirmation screens; they are UI flow demonstrations, not actual email delivery or password updates. Bill details Print must work; Download PDF and Pay now may be visible but inactive. Quick actions and required Add/Generate report buttons should navigate/open the specified screens, not perform backend mutations.

Do not carry over Lovable's extra live telemetry, forecast, fleet-health metrics, utility switching, unsupported export/import or additional navigation items merely because they exist in the prototype. Preserve its visual patterns while replacing content with the brief's required content. Use accurate snapshot timestamps and data-source labels rather than fake live indicators.

## 11. Coding-agent instructions and review

**REQUIRED:** before implementing a screen, read the Phase 1 brief, this document, the current shared stylesheet and relevant shared components. Inspect Lovable source when a visual pattern is unclear. Follow actual component types and exports; do not invent props or depend on a separate proposed contract. Use shared components and semantic tokens; do not introduce a new UI library, palette, shell or duplicate shared component without team agreement. Keep feature-specific logic and layout local. Raise missing shared variants or source conflicts instead of silently overriding them.

**FLEXIBLE:** component owners determine internal implementation, state management and APIs within the project architecture. Once a shared API exists, consumers use it consistently. Feature developers choose appropriate composition for screens not present in Lovable. No approval is needed for ordinary page layout choices that follow this system.

### Review checklist

-   [ ] Required content, navigation and scope match the Phase 1 brief.
-   [ ] Existing shared components, tokens and typography are used; no independent visual system.
-   [ ] Both themes, narrow-screen behavior, chart/table readability and overlays are checked.
-   [ ] Loading, empty, error, disabled and validation states are appropriate to the screen.
-   [ ] Keyboard access, labels, contrast and reduced motion have been considered.
-   [ ] No unsupported functionality or misleading data/persistence claims.

**RECOMMENDED:** keep a small development-only component showcase if useful; actual shared code is the living API reference. Update this document only when visual rules change, not whenever a prop changes.

## Source notes

-   `MDMS Project - Phase 1.pdf`, especially §§3.1--3.8 and §4: functional scope, shared layout, reusable components and required pages.
-   Lovable reference ZIP, archive commit `e40929b8c99aa6e90127614762b453c6ab21dac2`: `src/styles.css`, `prototype shared component directory (`AppShell`,`Logo`,`StatCard`,`ChartPanel`,`DataTable`,`StatusBadge`,`SegmentedControl`,`ThemeToggle`)`, `src/components/ui/`, `src/components/dashboard/{ConsumptionChart,ZoneConsumptionChart}.tsx`, `src/routes/customer.tsx`, `src/routes/__root.tsx`, `src/lib/theme.tsx`.
-   Supplied `styles.css`: matches the archive stylesheet. Measurements are static source observations assuming a 16px root and default Tailwind spacing, not browser measurements. No rendered accessibility audit is claimed.
-   Team decisions in this conversation: Apple-inspired craftsmanship without platform imitation, Lovable visual direction, existing palette and typography, balanced density, strict shared visual language with flexible page composition, shared component code as the implementation contract.
