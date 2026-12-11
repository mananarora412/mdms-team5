# MDMS Shared Reusable Component Library

This document provides the canonical API contracts, prop types, behavioral expectations, and usage examples for the shared reusable UI components in the React frontend.

The ASP.NET Core MVC/Razor frontend has a separate implementation using Razor partials and ViewModels. Its contracts, composition examples and ownership rules are documented in [`DOTNET_MVC_SHARED_UI.md`](DOTNET_MVC_SHARED_UI.md); do not treat the React exports below as Razor APIs.

All components are located in `src/shared/components/` and can be imported directly from the barrel export:

## Enterprise display configuration (M10.3)

Authenticated React clients load `GET /api/auth/context` through `AuthProvider`. `src/shared/i18n/enterpriseConfig.ts` stores live time zone, currency, date format and defaults. Shared formatters in `src/shared/i18n/format.ts` use these settings:

```ts
formatLocalizedDateTime(apiUtcTimestamp); // configured enterprise time zone
formatLocalizedDate(apiDateOnly);          // configured date format and time zone
formatLocalizedCurrency(amount);          // enterprise currency, display only
formatLocalizedCurrency(bill.totalAmount, bill.currency); // preserve bill currency snapshot
```

The supported date formats are `dd/MM/yyyy`, `MM/dd/yyyy` and `yyyy-MM-dd`; missing/invalid time zones use `Asia/Kolkata`, missing currency uses `INR`, and missing date format uses `dd/MM/yyyy`. Use `formatLocalizedDateTime` for displayed API instants (including command history and account creation dates); browser-default date formatting bypasses enterprise settings. API timestamps remain ISO UTC; never persist localized strings or convert currency in a frontend.
```tsx
import {
  Button,
  Input,
  PasswordInput,
  Label,
  Select,
  Checkbox,
  Switch,
  PageHeader,
  StatCard,
  StatusBadge,
  ChartCard,
  TimeRangeToggle,
  DataTable,
  PaginationBar,
  EmptyState,
  Loader,
  Skeleton,
  Modal,
  ConfirmDialog,
  Tabs,
  Toaster,
  toast,
} from "@/shared/components"; // or relative: "../shared/components"
```

---

## 1. Component Inventory

| Component | Source File | Purpose & When to Use | Dependencies |
|---|---|---|---|
| **Button** | `src/shared/components/ui/button.tsx` | Standard interactive button with primary, destructive, outline, secondary, ghost, and link variants. Supports `asChild`. | `@radix-ui/react-slot`, `class-variance-authority` |
| **Label** | `src/shared/components/ui/label.tsx` | Accessible form label with disabled-peer styling. | `@radix-ui/react-label` |
| **Input** | `src/shared/components/ui/input.tsx` | Standard text input with integrated validation error styling (`error` prop or `aria-invalid`). | `cn` |
| **PasswordInput** | `src/shared/components/ui/password-input.tsx` | Password entry field with accessible show/hide toggle and validation error support. | `Input`, `lucide-react` |
| **Select** | `src/shared/components/ui/select.tsx` | Dropdown select menu with error styling, scrolling, and custom option rendering. | `@radix-ui/react-select`, `lucide-react` |
| **Checkbox** | `src/shared/components/ui/checkbox.tsx` | Checkbox control supporting checked, unchecked, and indeterminate states. | `@radix-ui/react-checkbox`, `lucide-react` |
| **Switch** | `src/shared/components/ui/switch.tsx` | Accessible toggle switch for binary preferences or settings. | `@radix-ui/react-switch` |
| **DropdownMenu** | `src/shared/components/ui/dropdown-menu.tsx` | Reusable popup action menu for row actions, profile menus, and options. | `@radix-ui/react-dropdown-menu`, `lucide-react` |
| **PageHeader** | `src/shared/components/PageHeader.tsx` | Standardized page title, optional eyebrow, subtitle/description, and responsive action container. | `cn` |
| **StatCard** | `src/shared/components/StatCard.tsx` | Metric cards with value, unit, icon, delta direction/color, optional caption or footer link. | `lucide-react`, `cn` |
| **StatusBadge** | `src/shared/components/StatusBadge.tsx` | Status pill supporting Active, Deactivated, Pending, Paid, Overdue, Critical, and Warning with optional pulsing indicator. | `class-variance-authority`, `cn` |
| **ChartCard** | `src/shared/components/ChartCard.tsx` | Backend-agnostic chart container with title, description, actions slot, and footer. | `cn` |
| **TimeRangeToggle** | `src/shared/components/TimeRangeToggle.tsx` | Segmented time period selector (Day, Week, Month, Year, or custom periods). | `SegmentedControl`, `cn` |
| **DataTable** | `src/shared/components/DataTable.tsx` | Generic tabular data display with sorting, pagination, search, filter slots, row actions, row selection, and loading/empty states. | `Button`, `Checkbox`, `Input`, `PaginationBar`, `Skeleton`, `EmptyState`, `DropdownMenu` |
| **MeterTable** | `src/shared/components/MeterTable.tsx` | Reusable smart meter table built on `DataTable` with Meter ID, Owner, optional Zone column, Status, Last Reading, status/zone filters, and row actions. | `DataTable`, `StatusBadge`, `Select`, `lucide-react` |
| **PaginationBar** | `src/shared/components/ui/pagination.tsx` | Full pagination navigation bar with previous/next controls, page links, ellipsis, and record summary. | `Button`, `lucide-react` |
| **EmptyState** | `src/shared/components/EmptyState.tsx` | Visual placeholder when no data, results, or alerts are available. | `lucide-react`, `cn` |
| **Loader** | `src/shared/components/Loader.tsx` | Lightweight animated loading spinner with optional label and center alignment. | `lucide-react` |
| **Skeleton** | `src/shared/components/ui/skeleton.tsx` | Accessible pulse placeholder for loading card/table layouts. | `cn` |
| **Modal** | `src/shared/components/Modal.tsx` | Controlled dialog modal for forms, detailed views, and user inputs. | `Dialog` primitive |
| **ConfirmDialog** | `src/shared/components/ConfirmDialog.tsx` | Alert dialog with confirmation/cancellation buttons and loading prevention. | `AlertDialog` primitive, `Button` |
| **Tabs** | `src/shared/components/ui/tabs.tsx` | Accessible tabbed navigation and content container. | `@radix-ui/react-tabs` |
- `Toaster` / `toast` | `src/shared/components/ui/sonner.tsx` | Notification system styled with semantic tokens for light and dark modes (mounted globally in `App.tsx`). | `sonner` |

### Auth & Layout Contexts (M05)

- **`AuthProvider` / `useAuth`** (`src/features/auth/context/AuthProvider.tsx`, `src/features/auth/context/useAuth.ts`):
  - Provides `{ user, role, userId, zoneId, isAuthenticated, isInitializing, sessionError, login, logout, refreshSession, clearSessionError }`.
  - Restores persisted `{ accessToken, expiresAtUtc }` (`sessionStorage` by default, `localStorage` when `rememberMe` is checked) and validates against `GET /api/auth/me` before protected routes render.
- **`RequireAuth` / `PublicOnlyRoute`** (`src/features/auth/components/RouteGuards.tsx`):
  - `RequireAuth({ allowedRoles?: MdmsRole[] })` gates protected routes, preserves safe internal `from` return URLs, and redirects wrong-role access to `/access-denied`.
  - `PublicOnlyRoute` redirects already-authenticated users from `/login`, `/forgot-password`, and `/reset-password/:token` to their safe return path or role dashboard.
- **`RoleLayout`** (`src/app/RoleLayout.tsx`):
  - Consumes `useAuth()` for the authenticated user's role, display name, zone title, and logout handler (Phase 1 `getActiveRole()` / demo profile fallback removed).
- **`ZoneProvider` / `useZone`** (`src/features/zone/context/ZoneProvider.tsx`):
  - Derives `zoneId` from `useAuth().user?.zoneId` (or optional `initialZoneId`) and loads zone details via `apiClient.get<Zone>('/api/zones/{id}')`.

---

## 2. Component Contracts

### Button
- **Import:** `import { Button, type ButtonProps } from "@/shared/components";`
- **Props:**
  - `variant?: "default" | "destructive" | "outline" | "secondary" | "ghost" | "link"` (default: `"default"`)
  - `size?: "default" | "sm" | "lg" | "icon" | "icon-sm"` (default: `"default"`)
  - `asChild?: boolean` (default: `false` — renders Radix Slot for composing links or custom tags)
  - Standard HTML button attributes (`disabled`, `onClick`, `type`, etc.)

### Input & PasswordInput
- **Input Props:**
  - `error?: boolean | string` — When truthy, applies `border-destructive text-destructive focus-visible:ring-destructive`.
  - Standard HTML input attributes.
- **PasswordInput Props:**
  - Inherits all `InputProps` except `type` (handled internally).
  - `showToggle?: boolean` (default: `true`) — Renders the Eye / EyeOff toggle button.

### Select
- **Subcomponents:** `Select`, `SelectTrigger`, `SelectValue`, `SelectContent`, `SelectItem`, `SelectGroup`, `SelectLabel`, `SelectSeparator`.
- **SelectTrigger Props:**
  - `error?: boolean | string` — Highlights trigger border in `border-destructive`.
- **Behavior:** Controlled (`value`, `onValueChange`) or uncontrolled (`defaultValue`).

### Checkbox & Switch
- **Checkbox:**
  - `checked?: boolean | "indeterminate"`
  - `onCheckedChange?: (checked: boolean | "indeterminate") => void`
  - Renders a checkmark when checked, a minus icon when indeterminate.
- **Switch:**
  - `checked?: boolean`, `onCheckedChange?: (checked: boolean) => void`
  - `defaultChecked?: boolean`

### PageHeader
- **Props:**
  - `title: ReactNode` (required)
  - `subtitle?: ReactNode` (or `description?: ReactNode`)
  - `eyebrow?: ReactNode` (optional upper category text, styled with `.eyebrow`)
  - `actions?: ReactNode` (action buttons, aligned right with responsive wrapping)
  - `className?: string`

### StatCard
- **Props:**
  - `label: string` (required)
  - `value: ReactNode` (required)
  - `unit?: string`
  - `icon?: LucideIcon`
  - `delta?: { value: string; direction: "up" | "down"; positive?: boolean; label?: string }`
  - `caption?: ReactNode` (or `hint?: ReactNode`)
  - `link?: ReactNode` (or `footer?: ReactNode`)
  - `tone?: "default" | "alert"` (default: `"default"`)
  - `onClick?: () => void`

### StatusBadge
- **Props:**
  - `status?: string` (e.g. `"Active" | "Deactivated" | "Pending" | "Paid" | "Overdue" | "Critical" | "Warning"`)
  - `tone?: "success" | "warning" | "danger" | "info" | "neutral" | "primary"`
  - `size?: "sm" | "md"` (default: `"sm"`)
  - `dot?: boolean` (default: `true`)
  - `pulse?: boolean` (defaults to `true` for `"Critical"` status)
  - `children?: ReactNode` (defaults to `status`)

### ChartCard & TimeRangeToggle
- **ChartCard Props:**
  - `title: string` (required)
  - `description?: ReactNode`
  - `controls?: ReactNode` (or `actions?: ReactNode`)
  - `children: ReactNode` (chart container slot)
  - `footer?: ReactNode`
- **TimeRangeToggle Props:**
  - `value: T` (required, where `T extends string`, default `"Day" | "Week" | "Month" | "Year"`)
  - `onChange: (value: T) => void` (required)
  - `options?: readonly T[]` (default: `["Day", "Week", "Month", "Year"]`)
  - `size?: "sm" | "md"` (default: `"sm"`)

### Modal & ConfirmDialog
- **Modal Props:**
  - `open?: boolean`, `onOpenChange?: (open: boolean) => void`
  - `title?: ReactNode`, `description?: ReactNode`
  - `children?: ReactNode`, `footer?: ReactNode`
  - `size?: "sm" | "md" | "lg" | "xl"` (default: `"md"`)
  - `trigger?: ReactNode`
- **ConfirmDialog Props:**
  - `open?: boolean`, `onOpenChange?: (open: boolean) => void`
  - `title: ReactNode`, `description: ReactNode`
  - `confirmText?: string` (default: `"Confirm"`)
  - `cancelText?: string` (default: `"Cancel"`)
  - `variant?: "default" | "destructive"` (default: `"default"`)
  - `onConfirm: () => void`, `onCancel?: () => void`
  - `loading?: boolean` (disables actions and renders spinner)

### MeterTable
- **Import:** `import { MeterTable, type MeterTableProps, type MeterTableRow, type MeterFilterOption } from "@/shared/components";`
- **Purpose:** Domain-focused reusable meter management table built on `DataTable`. Shared by Zone Admin (`showZoneColumn={false}`) and Enterprise (`showZoneColumn={true}` with `zoneOptions` and `onZoneFilterChange`).
- **Required Props:**
  - `rows: T[]` (where `T extends MeterTableRow`: `meterId`, `meterNumber`, `ownerUserId`, `ownerName`, `zoneId`, `zoneName?`, `status`, `lastReading`, `tariffCategory?`)
  - `searchValue: string`, `onSearchChange: (value: string) => void`
  - `statusFilter: string`, `onStatusFilterChange: (value: string) => void`
  - `currentPage: number`, `pageSize: number`, `totalRecords: number`, `onPageChange: (page: number) => void`
- **Optional Props:**
  - `showZoneColumn?: boolean` (default: `false`)
  - `zoneFilter?: string`, `onZoneFilterChange?: (value: string) => void`, `zoneOptions?: MeterFilterOption[]` (renders a zone `<Select>` filter when `onZoneFilterChange` and `zoneOptions` are provided)
  - `statusOptions?: MeterFilterOption[]` (defaults to All statuses / Active / Deactivated)
  - `sortColumn?: string | null`, `sortDirection?: "asc" | "desc" | null`, `onSortChange?: (columnKey: string, direction: "asc" | "desc" | null) => void`
  - `onViewDetails?: (meter: T) => void`, `onEdit?: (meter: T) => void`, `onToggleStatus?: (meter: T) => void`, `onRowClick?: (meter: T) => void`
  - `selectable?: boolean`, `selectedKeys?: string[]`, `onSelectionChange?: (selectedKeys: string[]) => void`
  - `loading?: boolean`, `empty?: ReactNode`, `toolbar?: ReactNode`, `dense?: boolean`, `className?: string`
- **Integration Constraints:** Purely presentational; all data fetching, owner/zone name resolution, navigation, and modal/dialog state remain in the feature page.

---

## 3. Usage Examples

### PageHeader with Actions
```tsx
import { Button, PageHeader } from "@/shared/components";
import { Plus, Download } from "lucide-react";

export function MetersHeader() {
  return (
    <PageHeader
      eyebrow="OPERATIONS"
      title="Meter Management"
      subtitle="Monitor smart meter status, telemetry sync, and distribution zones."
      actions={
        <>
          <Button variant="outline" size="sm">
            <Download className="mr-1.5 size-3.5" /> Export
          </Button>
          <Button size="sm">
            <Plus className="mr-1.5 size-3.5" /> Register Meter
          </Button>
        </>
      }
    />
  );
}
```

### StatCard & StatusBadge
```tsx
import { StatCard, StatusBadge } from "@/shared/components";
import { Zap, AlertTriangle } from "lucide-react";

export function OverviewMetrics() {
  return (
    <div className="grid grid-cols-1 md:grid-cols-2 gap-4">
      <StatCard
        label="Total Active Load"
        value="1,428"
        unit="MW"
        icon={Zap}
        delta={{ value: "+2.4%", direction: "up", positive: true, label: "vs yesterday" }}
      />
      <StatCard
        label="Critical Alerts"
        value="3"
        icon={AlertTriangle}
        tone="alert"
        delta={{ value: "+1", direction: "up", positive: false }}
        caption={<StatusBadge status="Critical" size="sm" />}
      />
    </div>
  );
}
```

### ChartCard with TimeRangeToggle
```tsx
import { useState } from "react";
import { ChartCard, TimeRangeToggle, type TimeRange } from "@/shared/components";

export function ConsumptionSection() {
  const [range, setRange] = useState<TimeRange>("Month");

  return (
    <ChartCard
      title="Energy Consumption Trends"
      description="Aggregated hourly and daily consumption readings across regional feeders."
      controls={<TimeRangeToggle value={range} onChange={setRange} />}
    >
      <div className="h-64 flex items-center justify-center text-muted-foreground">
        {/* Render Recharts line/bar chart here */}
        Active range: {range}
      </div>
    </ChartCard>
  );
}
```

### Form Controls with Validation Errors
```tsx
import { useState } from "react";
import { Input, PasswordInput, Label, Button } from "@/shared/components";

export function LoginForm() {
  const [email, setEmail] = useState("");
  const [password, setPassword] = useState("");
  const [error, setError] = useState<string | null>(null);

  const handleSubmit = (e: React.FormEvent) => {
    e.preventDefault();
    if (!email.includes("@")) {
      setError("Please enter a valid email address.");
    } else {
      setError(null);
    }
  };

  return (
    <form onSubmit={handleSubmit} className="space-y-4 max-w-sm">
      <div className="space-y-1.5">
        <Label htmlFor="email">Email address</Label>
        <Input
          id="email"
          type="email"
          value={email}
          onChange={(e) => setEmail(e.target.value)}
          error={Boolean(error)}
        />
        {error && <p className="text-xs text-destructive">{error}</p>}
      </div>

      <div className="space-y-1.5">
        <Label htmlFor="pwd">Password</Label>
        <PasswordInput
          id="pwd"
          value={password}
          onChange={(e) => setPassword(e.target.value)}
        />
      </div>

      <Button type="submit" className="w-full">Sign in</Button>
    </form>
  );
}
```

### Modal and ConfirmDialog
```tsx
import { useState } from "react";
import { Button, Modal, ConfirmDialog, toast } from "@/shared/components";

export function ActionDialogs() {
  const [modalOpen, setModalOpen] = useState(false);
  const [confirmOpen, setConfirmOpen] = useState(false);

  return (
    <>
      <Button onClick={() => setModalOpen(true)}>Open Edit Modal</Button>
      <Button variant="destructive" onClick={() => setConfirmOpen(true)}>Delete Record</Button>

      <Modal
        open={modalOpen}
        onOpenChange={setModalOpen}
        title="Edit Configuration"
        description="Update distribution parameters."
        footer={
          <Button onClick={() => { setModalOpen(false); toast.success("Saved"); }}>
            Save changes
          </Button>
        }
      >
        <p className="text-sm text-muted-foreground">Modal content goes here.</p>
      </Modal>

      <ConfirmDialog
        open={confirmOpen}
        onOpenChange={setConfirmOpen}
        title="Delete Customer Record?"
        description="This action cannot be undone and will delete all associated meters."
        variant="destructive"
        confirmText="Delete"
        onConfirm={() => {
          setConfirmOpen(false);
          toast.error("Customer deleted");
        }}
      />
    </>
  );
}
```

---

## 4. DataTable Integration Contract

`DataTable` is a generic, backend-independent presentation component. It renders structured data with Apple-inspired refinement and consistent density.

### Architectural Boundaries
- **DataTable Responsibilities:**
  - Table layout, borders, scrolling, density (`dense` or regular).
  - Column header rendering with sorting indicators.
  - Column alignment and responsive visibility (`hideBelow`).
  - Search input display and change delegation.
  - Custom filter/toolbar slot presentation.
  - Selection management (all visible rows, individual checkboxes).
  - Row action dropdown display.
  - Loading skeleton rows and empty state fallback.
- **Feature Page Responsibilities:**
  - Managing query state (`search`, `sortColumn`, `sortDirection`, `currentPage`, `pageSize`, `filters`).
  - Debouncing search inputs where appropriate.
  - Calling typed feature services (e.g. `meterService.getMeters(...)`).
  - Resetting pagination to page 1 when filters or search queries change.
  - Triggering row actions, navigations, or mutations.

### DataTable Props & Configuration
```tsx
export interface Column<T> {
  key: string;
  header: ReactNode;
  cell: (row: T, index: number) => ReactNode;
  align?: "left" | "right" | "center";
  width?: string;
  sortable?: boolean;
  sortValue?: (row: T) => number | string; // Used for local sorting
  className?: string;
  hideBelow?: "sm" | "md" | "lg";
}

export interface RowActionItem {
  label: ReactNode;
  icon?: LucideIcon | ReactNode;
  onClick: () => void;
  disabled?: boolean;
  variant?: "default" | "destructive";
  separator?: boolean;
}

export interface DataTableProps<T> {
  columns: Column<T>[];
  rows: T[];
  getRowKey: (row: T) => string;

  // Density & layout
  dense?: boolean;
  className?: string;
  footer?: ReactNode;
  onRowClick?: (row: T) => void;

  // Controlled Sorting
  sortColumn?: string | null;
  sortDirection?: "asc" | "desc" | null;
  onSortChange?: (columnKey: string, direction: "asc" | "desc" | null) => void;

  // Controlled Pagination
  currentPage?: number;
  pageSize?: number;
  totalRecords?: number;
  onPageChange?: (page: number) => void;
  showPagination?: boolean;

  // Search & Filter Toolbar
  searchValue?: string;
  onSearchChange?: (value: string) => void;
  searchPlaceholder?: string;
  toolbar?: ReactNode;
  filters?: ReactNode;

  // Row Selection
  selectable?: boolean;
  selectedKeys?: string[];
  onSelectionChange?: (selectedKeys: string[]) => void;

  // Row Actions
  rowActions?: (row: T) => RowActionItem[];
  rowActionsLabel?: string;

  // States
  loading?: boolean;
  loadingRowCount?: number;
  empty?: ReactNode;
}
```

### Complete DataTable Usage Example (Feature Page Pattern)
```tsx
import { useState } from "react";
import {
  DataTable,
  StatusBadge,
  Button,
  type Column,
  type RowActionItem,
  toast,
} from "@/shared/components";
import { Eye, Power, Trash2, Filter } from "lucide-react";

interface MeterRow {
  id: string;
  serialNumber: string;
  consumerName: string;
  zone: string;
  status: "Active" | "Warning" | "Critical" | "Deactivated";
  consumption: number;
}

export function MeterManagementTable() {
  // 1. Manage state in the feature page
  const [search, setSearch] = useState("");
  const [sortColumn, setSortColumn] = useState<string | null>("serialNumber");
  const [sortDir, setSortDir] = useState<"asc" | "desc" | null>("asc");
  const [currentPage, setCurrentPage] = useState(1);
  const [selectedIds, setSelectedIds] = useState<string[]>([]);
  const [isLoading, setIsLoading] = useState(false);

  const pageSize = 10;
  const totalRecords = 42; // Controlled from server response

  // 2. Define generic column configuration
  const columns: Column<MeterRow>[] = [
    {
      key: "serialNumber",
      header: "Serial Number",
      cell: (row) => <span className="font-mono font-medium">{row.serialNumber}</span>,
      sortable: true,
      width: "180px",
    },
    {
      key: "consumerName",
      header: "Consumer",
      cell: (row) => row.consumerName,
      sortable: true,
    },
    {
      key: "zone",
      header: "Zone",
      cell: (row) => row.zone,
      hideBelow: "md",
    },
    {
      key: "status",
      header: "Status",
      cell: (row) => <StatusBadge status={row.status} />,
      sortable: true,
      align: "center",
      width: "120px",
    },
    {
      key: "consumption",
      header: "Consumption",
      cell: (row) => <span className="num font-medium">{row.consumption.toFixed(1)} kWh</span>,
      sortable: true,
      align: "right",
    },
  ];

  // 3. Define configurable row actions
  const getRowActions = (row: MeterRow): RowActionItem[] => [
    {
      label: "View details",
      icon: Eye,
      onClick: () => toast.info(`Viewing ${row.serialNumber}`),
    },
    {
      label: "Toggle power",
      icon: Power,
      onClick: () => toast.success(`Power toggled for ${row.serialNumber}`),
    },
    {
      label: "Remove meter",
      icon: Trash2,
      variant: "destructive",
      separator: true,
      onClick: () => toast.error(`Removing ${row.serialNumber}`),
    },
  ];

  const sampleRows: MeterRow[] = [
    { id: "1", serialNumber: "MTR-1001", consumerName: "Aarav Sharma", zone: "North", status: "Active", consumption: 340.2 },
    { id: "2", serialNumber: "MTR-1002", consumerName: "Diya Patel", zone: "South", status: "Warning", consumption: 512.8 },
  ];

  return (
    <DataTable<MeterRow>
      columns={columns}
      rows={sampleRows}
      getRowKey={(row) => row.id}
      selectable
      selectedKeys={selectedIds}
      onSelectionChange={setSelectedIds}
      sortColumn={sortColumn}
      sortDirection={sortDir}
      onSortChange={(col, dir) => {
        setSortColumn(col);
        setSortDir(dir);
        // Trigger server fetch with new sort criteria
      }}
      searchValue={search}
      onSearchChange={(val) => {
        setSearch(val);
        setCurrentPage(1); // Reset page on query change
      }}
      searchPlaceholder="Search meters..."
      toolbar={
        <Button variant="outline" size="sm" className="h-8 text-xs">
          <Filter className="mr-1.5 size-3" /> Filter Status
        </Button>
      }
      rowActions={getRowActions}
      currentPage={currentPage}
      pageSize={pageSize}
      totalRecords={totalRecords}
      onPageChange={setCurrentPage}
      loading={isLoading}
    />
  );
}
```

---

## 5. Shared Component Usage Guidelines

1. **Always reuse existing shared components:**
   - Review this document before creating new UI controls.
   - Do not implement custom buttons, badges, tables, or modals within feature directories.
2. **Keep domain logic outside shared components:**
   - Shared components must remain purely presentational and backend-agnostic.
   - API calls, Axios instances, validation rules, and mutations belong in feature services and hooks (`src/features/...`).
3. **Use semantic design tokens exclusively:**
   - Style with `bg-background`, `bg-card`, `text-foreground`, `text-muted-foreground`, `border-border`, and `bg-primary`.
   - Never hardcode HEX colors, RGB values, or custom role-specific palettes.
4. **Preserve accessible standards:**
   - Provide `aria-label` on icon-only buttons.
   - Associate form labels with inputs using `id` and `htmlFor`.
   - Use `error` props or `aria-invalid` to announce validation errors.
5. **Update this document on contract changes:**
   - When extending or updating props of any shared component, update this specification so teammates and agents stay coordinated.

---

## 6. Shared SignalR Real-Time Infrastructure (`M09.3`)

- **Location:** `frontend-react/src/shared/realtime/` (`RealtimeProvider.tsx`, `useRealtimeInvalidation.ts`, `realtimeContext.ts`, `index.ts`) and `frontend-react/src/shared/types/realtime.ts`.
- **Lifecycle & Auth:** `RealtimeProvider` is mounted inside `AuthProvider` in `App.tsx`. It creates one `@microsoft/signalr` `HubConnection` per authenticated session (`API_BASE_URL` + `VITE_SIGNALR_HUB_PATH` default `/hubs/mdms`) using `accessTokenFactory: () => getStoredAccessToken() ?? ""`, handles React StrictMode cleanup safely, and stops immediately on logout/session expiry.
- **Polling Fallback & Reconnect Recovery:** When `connectionState !== "connected"`, `useRealtimeInvalidation` runs bounded polling (`VITE_SIGNALR_POLL_INTERVAL_MS`, default `10000`ms, min `5000`ms) and stops polling once SignalR connects. On reconnect, subscribers automatically refetch to recover missed events.
- **Live Session Validation (M10.3):** While connected, the provider invokes the authenticated `ValidateSession` hub method every 30 seconds. This checks current database status and inactivity timeout without counting as user activity. A failed validation closes the connection; reconnect handshakes are validated again.
- **Feature-Owner Usage (`M11`/`M12`, `A04`/`A05`, `S03`/`S04`):**
  ```tsx
  useRealtimeInvalidation({
    eventTypes: [RealtimeEventTypes.CommandStatusChanged, RealtimeEventTypes.AlertCreated],
    onInvalidate: refreshCurrentPageDataSilently, // preserves filters, sort, pagination
    debounceMs: 500,
  });
  ```

### Permission-aware controls

- **React:** `src/shared/components/PermissionButton.tsx` accepts one of the 12 existing permission keys and reads `AuthProvider`'s `/api/auth/me`-backed `effectivePermissions`. Missing/loading grants fail closed. It keeps the control visible, uses native `disabled`, and provides the localized `common.permissionDenied` tooltip on hover and keyboard focus via a focusable wrapper.
- **Razor:** `wwwroot/js/mdms-permissions.js` applies `data-mdms-permission="<key>"` to rendered and asynchronously inserted controls. Denied native controls are disabled and wrapped for keyboard-accessible tooltip behavior; denied links and form submissions are blocked in capture phase. It does not replace server authorization.
- **Propagation:** `PermissionsChanged` carries invalidation only. React refetches `/api/auth/me` on the event and reconnect, and every 30 seconds/on focus as a missed-event fallback. Razor refetches `/permissions/current` on the event/reconnect, every 15 seconds, and on focus; its observer applies changes to async table content. Both obtain effective permissions from the backend rather than trusting event payloads.
