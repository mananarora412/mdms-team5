# MVC shared layout and UI contracts

This document describes the shared UI in `frontend-razor/MDMS.Web`. It complements the React component contracts in `COMPONENTS.md`; it does not change the React app.

## Ownership and scope

- Aroma owns these shared MVC partials, role navigation, theme behavior and shell integration. Coordinate edits to the shared Razor layout, CSS, JavaScript and ViewModels before changing them.
- Role-page owners compose these partials and provide typed ViewModels. They own their page-specific controllers, data selection, and validation rules.
- The shell's role selector is a development preview only. It does not authenticate users or authorize requests. Preview page links currently route to a placeholder until the responsible feature is implemented.
- Keep all business data read-only. A validated form or confirmation dialog is a preview and must not imply that a change was saved.

## Application shell

`Views/Shared/_Layout.cshtml` selects a role-aware shell when the controller sets `ViewData["RoleNavigation"]` to a `RoleNavigationViewModel`. Provide `DemoUserId` as well so Profile, notification and preview links retain the selected identity. `RoleNavigationCatalog.Create(identity, activeKey)` maps API roles (`Consumer`, `ZoneAdmin`, `EnterpriseAdmin`) to grouped navigation, sidebar icon keys, labels and active page. Unknown roles do not receive role navigation. The groups, link labels, badges and role-specific notification previews follow `frontend-react/src/shared/layout/navConfig.ts`.

Navigation links point to `Home/RolePreview?userId={id}&page={key}` by default until page owners set `Controller` and `Action` on `NavigationItemViewModel` (Enterprise Admin links route to `EnterpriseController` placeholders; Zone Admin and End-user links still use `Home/RolePreview`). The profile route uses the same shell. The role preview does not enforce access.

The MVC shell follows the React geometry (fixed 248px desktop rail, 264px narrow-screen drawer, 56px sticky content header, centered 1440px page area), Geist typography, copper/mineral palette and matching light/dark tokens. The header has a persistent light/dark switch (`localStorage` key `mdms-theme`), role-specific static notification preview/count, EN/HI/KN language preview and a profile menu with shared Profile and Settings plus Logout. The language selection is a visual preview and does not translate page content. On narrow screens the sidebar opens as a focus-managed drawer and closes with its backdrop or Escape. `data-time-range` controls dispatch a `mdms:timerangechange` event; a future Chart.js page can subscribe and reload its data. `window.mdmsToast(message)` displays short, text-only status feedback.

## Shared Razor partials

Partials live in `Views/Shared/Components/` and use the strongly typed ViewModels from `MDMS.Web.ViewModels` (`ViewModels/SharedUiViewModels.cs`). Render with `<partial name="Components/_PageHeader" model="headerModel" />` from a page. The common page-level contracts are:

| Partial | ViewModel | Contract |
|---|---|---|
| `_PageHeader` | `PageHeaderViewModel` | Title, optional subtitle/eyebrow and an optional action URL/label. |
| `_StatCard` | `StatCardViewModel` | Label, value, optional hint and link. Values should come from the API/ViewModel. |
| `_StatusBadge` | `StatusBadgeViewModel` | Semantic variant derived from a status label; unknown labels use neutral. |
| `_DataTable` | `DataTableViewModel` | Typed columns, rows/cells/actions, optional GET search, sortable links, selection preview, empty/loading state and pagination. Controllers supply URLs and server-filtered rows. |
| `_Pagination` | `PaginationViewModel` | Previous/next and page links supplied by the controller; no client-side record filtering. |
| `_ChartCard` | `ChartCardViewModel` | Accessible canvas container, optional time-range control, and optional `ChartConfigViewModel` (`Chart`). Serializes `data-mdms-chart` for automatic Chart.js rendering via `wwwroot/js/mdms-charts.js` (`window.mdmsCharts`), which reads the light/dark CSS tokens and updates on theme changes. |
| `_TimeRangeToggle` | `TimeRangeToggleViewModel` | Day/Week/Month/Year buttons; updates selection and emits `mdms:timerangechange`. |
| `_FormField`, `_SelectField`, `_ToggleField` | Corresponding field ViewModels | Accessible labels, optional help/error text and required/disabled state. Bind MVC validation errors to the ViewModel; forms must not persist in Phase 1. |
| `_Tabs` | `TabsViewModel` | Accessible navigation tabs backed by page URLs. |
| `_Modal`, `_ConfirmDialog` | `ModalViewModel` | Native accessible `<dialog>` content. Open with a button carrying `data-dialog-target="dialog-id"`; a confirm action is only a preview unless explicitly part of the read-only brief. |
| `_Loader`, `_Skeleton` | `_Loader` has no model; `SkeletonViewModel` | Loading feedback for async page states. |
| `_EmptyState`, `_ErrorState` | Corresponding state ViewModels | Explain empty/error state and optionally link to retry or navigation. |

For DataTable, dictionary keys in every row's `Cells` must match column `Key`. `Status` on a cell renders a `StatusBadge`; otherwise its `Text` is HTML-encoded text. `SearchAction`, `SortUrl`, and pagination URLs must preserve active filters and use backend-supported query parameters. `Selectable` only renders checkboxes; it does not imply a bulk operation.

## Examples

```cshtml
@{ var header = new PageHeaderViewModel("Meters", "Meters assigned to your zone", "Zone Admin"); }
<partial name="Components/_PageHeader" model="@header" />
<div class="stat-grid">
    @foreach (var card in Model.SummaryCards)
    {
        <partial name="Components/_StatCard" model="card" />
    }
</div>
<partial name="Components/_DataTable" model="Model.MetersTable" />
```

```html
<button class="button button-secondary" type="button" data-dialog-target="confirm-preview">Preview action</button>
```

Use the MVC project's Bootstrap classes where useful, while custom styles use the shared copper/mineral semantic CSS variables. Do not add role-specific palettes. Check both themes, keyboard operation and narrow layouts when composing a page.
