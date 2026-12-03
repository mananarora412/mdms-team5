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

## Typed API integration (`IMdmsApiClient`)

`frontend-razor/MDMS.Web` consumes the shared backend exclusively through `IMdmsApiClient` (`Services/ApiClient/IMdmsApiClient.cs` and `Services/ApiClient/MdmsApiClient.cs`), configured via `ApiSettings:BaseUrl`. All methods return `Task<ApiReadResult<T>>` (`IsSuccess`, `Value`, `ErrorMessage`) and accept an optional `CancellationToken`.

### Paginated and detail client methods (M4 Groups 1–3)

| Client method | Backend endpoint | Query / parameters | Response type |
|---|---|---|---|
| `GetZonesPagedAsync(query?, ct)` | `GET /api/zones/paged` | `ZonePagedApiQuery` (`Status`, paging/search/sort) | `PagedApiResponse<ZoneListItemApiResponse>` |
| `GetZoneDetailsAsync(zoneId, ct)` | `GET /api/zones/{id}/details` | `int zoneId` | `ZoneDetailApiResponse` |
| `GetUsersPagedAsync(query?, ct)` | `GET /api/users/paged` | `UserPagedApiQuery` (`ZoneId`, `Role`, `Status`) | `PagedApiResponse<UserListItemApiResponse>` |
| `GetUserDetailsAsync(userId, ct)` | `GET /api/users/{id}/details` | `int userId` | `UserDetailApiResponse` |
| `GetMetersPagedAsync(query?, ct)` | `GET /api/meters/paged` | `MeterPagedApiQuery` (`ZoneId`, `UserId`, `Status`, `TariffCategory`) | `PagedApiResponse<MeterListItemApiResponse>` |
| `GetMeterDetailsAsync(meterId, zoneId?, userId?, ct)` | `GET /api/meters/{id}/details` | `int meterId`, optional `zoneId`, `userId` | `MeterDetailApiResponse` |
| `GetBillsPagedAsync(query?, ct)` | `GET /api/bills/paged` | `BillPagedApiQuery` (`UserId`, `ZoneId`, `Status`, `From`, `To`) | `PagedApiResponse<BillListItemApiResponse>` |
| `GetBillDetailsAsync(billId, userId?, zoneId?, ct)` | `GET /api/bills/{id}/details` | `int billId`, optional `userId`, `zoneId` | `BillDetailApiResponse` |
| `GetMeterReadingsPagedAsync(query?, ct)` | `GET /api/meterreadings/paged` | `MeterReadingPagedApiQuery` (`MeterId`, `UserId`, `ZoneId`, `Source`, `From`, `To`) | `PagedApiResponse<MeterReadingListItemApiResponse>` |
| `GetAlertsPagedAsync(query?, ct)` | `GET /api/alerts/paged` | `AlertPagedApiQuery` (`ZoneId`, `MeterId`, `Severity`, `Status`, `From`, `To`) | `PagedApiResponse<AlertListItemApiResponse>` |
| `GetNotificationsPagedAsync(query?, ct)` | `GET /api/notifications/paged` | `NotificationPagedApiQuery` (`UserId`, `Type`, `IsRead`, `From`, `To`) | `PagedApiResponse<NotificationListItemApiResponse>` |
| `GetAuditLogsPagedAsync(query?, ct)` | `GET /api/auditlogs/paged` | `AuditLogPagedApiQuery` (`UserId`, `Status`, `Action`, `From`, `To`) | `PagedApiResponse<AuditLogListItemApiResponse>` |
| `GetZoneSettingsDetailsAsync(ct)` | `GET /api/zonesettings/details` | — | `IReadOnlyList<ZoneSettingDetailApiResponse>` |
| `GetZoneSettingDetailsByZoneAsync(zoneId, ct)` | `GET /api/zonesettings/zone/{zoneId}/details` | `int zoneId` | `ZoneSettingDetailApiResponse` |
| `GetUserNotificationPreferencesAsync(userId, ct)` | `GET /api/users/{userId}/notification-preferences` | `int userId` | `UserNotificationPreferenceApiResponse` |

### Query contracts & paginated response structure

- All query models inherit `PagedApiQuery` (`Page = 1`, `PageSize = 10`, `Search`, `SortBy`, `SortDir`) in `Services/ApiClient/ApiQueryContracts.cs`.
- Query strings are built via `ApiQueryBuilder`, which omits null/whitespace values, trims strings, URL-encodes parameters, formats `DateOnly` as `yyyy-MM-dd`, formats `bool` as `true`/`false`, and uses `CultureInfo.InvariantCulture`.
- `PagedApiResponse<T>` exposes `Items` (`IReadOnlyList<T>`), `Page`, `PageSize`, `TotalCount`, `TotalPages`, `HasPrevious`, and `HasNext`.
- Existing baseline methods (`GetZonesAsync`, `GetEnterpriseDashboardAsync`, `GetConsumptionAnalyticsAsync`, `GetUserStatusAnalyticsAsync`, `GetZoneComparisonReportAsync`, `GetEnterpriseSettingsAsync`, etc.) remain unchanged.

### Error-handling conventions

- `MdmsApiClient` never throws transport or JSON exceptions to callers (except caller-initiated `CancellationToken` cancellation).
- HTTP `400` extracts `ValidationProblemDetails.errors` messages into `ErrorMessage`; HTTP `404` extracts `{ "message": ... }` (or falls back to a friendly not-found message); HTTP `5xx` extracts `message`/`detail`/`title` or reports `HTTP {statusCode}`.
- Network failures (`HttpRequestException`), timeouts (`OperationCanceledException` when not caller-cancelled), and malformed JSON (`JsonException`) return `ApiReadResult<T>.Failure(...)` with user-safe messages.

### Usage examples

```csharp
// Paginated list request
var metersResult = await apiClient.GetMetersPagedAsync(
    new MeterPagedApiQuery
    {
        ZoneId = 1,
        Status = "Active",
        Search = "KA-MNG",
        Page = 1,
        PageSize = 10,
        SortBy = "meterNumber",
        SortDir = "asc"
    },
    cancellationToken);

// Scoped detail request
var billResult = await apiClient.GetBillDetailsAsync(
    billId: 10,
    userId: 2,
    cancellationToken: cancellationToken);
```

## Backend-driven `DataTable` pattern

Reference implementation: `EnterpriseController.Zones` (`Views/Enterprise/Zones.cshtml`) and `EnterpriseController.ZoneDetails` (`Views/Enterprise/ZoneDetails.cshtml`).

- **Query parameter handling:** Bind `userId`, `search`, filter parameters (`status`, `role`), `sortBy`, `sortDir`, `page` (normalized `>= 1`), and `pageSize` (allowlisted `10`, `25`, `50`) from GET query strings.
- **API query mapping:** Map normalized MVC parameters directly into `*PagedApiQuery` (`ZonePagedApiQuery`, `MeterPagedApiQuery`, `UserPagedApiQuery`) and call `IMdmsApiClient.Get*PagedAsync(...)`. Never fetch unpaged lists to filter or sort in memory.
- **Pagination metadata mapping:** Build `PaginationViewModel` from `PagedApiResponse<T>` (`Page`, `PageSize`, `TotalCount`, `TotalPages`, `HasPrevious`, `HasNext`) with `Url.Action(...)` links that preserve `userId`, active filters, `sortBy`, `sortDir`, and `pageSize`.
- **Filter and sort state preservation:**
  - Filter `<form method="get">` includes hidden inputs for `userId`, `sortBy`, `sortDir` (and `tab`, `returnUrl` on tabbed pages), omitting `page` so filter/page-size changes reset to `page=1`.
  - Column `SortUrl` links set `page=1` and toggle `sortDir` (`asc` ↔ `desc`) when clicking the active column.
  - Row `View` links pass `returnUrl` (validated with `Url.IsLocalUrl`) so `Back to Zone Management` restores the originating list state.
- **Row action URLs & reusable three-dot menu:** `_DataTable` renders row actions inside a compact, right-aligned three-dot overflow menu (`.row-action-menu`) positioned with `position: fixed` in `site.js` so menus never clip inside `.table-wrap` and flip upward near the bottom of the viewport. Configure items via `DataTableActionViewModel`:
  - Navigation link: `new("View", viewUrl, Icon: "eye")`
  - Modal / confirmation trigger: `new("Edit", "#", DialogTarget: "zone-form-modal", Icon: "pencil", DataAttributes: ...)`
  - Destructive or separated action: `new("Deactivate", "#", Variant: "destructive", DialogTarget: "zone-status-confirm-dialog", Icon: "power", SeparatorBefore: true, DataAttributes: ...)`
  - Available sprite icons in `_Layout.cshtml`: `eye`, `pencil`, `power`, `more-horizontal` (plus shell icons `grid`, `file`, `gauge`, `bell`, `users`, `chart`, `shield`, `settings`, `map`, `scroll`). Only one menu stays open at a time; clicking an action, clicking outside, scrolling, or pressing `Escape` closes it.
- **Error & empty states:** Render `_ErrorState` (with a Retry link preserving parameters) when `ApiReadResult<T>.IsSuccess` is `false`; let `_DataTable` render `_EmptyState` when `Rows.Count == 0` on a successful response.
- **Theme-aware select dropdowns:** `site.js` progressively enhances every `<select class="form-select">` into an accessible `.mdms-select` combobox/listbox popover (`position: fixed`, keyboard Arrow/Escape navigation, light/dark tokens) while keeping the underlying `<select>` synced for form submission, model binding, and `change` events. When setting `.value` programmatically in page scripts, dispatch `new CustomEvent("mdms:selectsync")` on the `<select>` element.
- **Explicit chart segment colors:** `ChartDatasetViewModel` supports optional `PointColorTokens` (e.g., `["--chart-2", "--chart-1", "--chart-3"]`) so doughnut charts can map statuses to explicit CSS tokens regardless of dataset order.
