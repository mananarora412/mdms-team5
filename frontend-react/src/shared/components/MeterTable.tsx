import { Eye, Pencil, Power, PowerOff } from "lucide-react";
import { useMemo, type ReactNode } from "react";

import { DataTable, type Column, type RowActionItem } from "./DataTable";
import { StatusBadge } from "./StatusBadge";
import {
  Select,
  SelectContent,
  SelectItem,
  SelectTrigger,
  SelectValue,
} from "./ui/select";

export interface MeterTableRow {
  meterId: number;
  meterNumber: string;
  ownerUserId: number;
  ownerName: string;
  zoneId: number;
  zoneName?: string;
  status: string;
  lastReading: number;
  tariffCategory?: string;
  address?: string;
  installedDate?: string;
  lastSynced?: string;
}

export interface MeterFilterOption {
  value: string;
  label: string;
}

export interface MeterTableProps<T extends MeterTableRow = MeterTableRow> {
  rows: T[];
  loading?: boolean;
  empty?: ReactNode;
  dense?: boolean;
  className?: string;

  // Zone column & filter (used by Enterprise; omitted for Zone Admin)
  showZoneColumn?: boolean;
  zoneFilter?: string;
  onZoneFilterChange?: (value: string) => void;
  zoneOptions?: MeterFilterOption[];

  // Search & status filter
  searchValue: string;
  onSearchChange: (value: string) => void;
  searchPlaceholder?: string;
  statusFilter: string;
  onStatusFilterChange: (value: string) => void;
  statusOptions?: MeterFilterOption[];
  toolbar?: ReactNode;

  // Sorting
  sortColumn?: string | null;
  sortDirection?: "asc" | "desc" | null;
  onSortChange?: (columnKey: string, direction: "asc" | "desc" | null) => void;

  // Pagination
  currentPage: number;
  pageSize: number;
  totalRecords: number;
  onPageChange: (page: number) => void;

  // Row Selection
  selectable?: boolean;
  selectedKeys?: string[];
  onSelectionChange?: (selectedKeys: string[]) => void;

  // Row interactions & actions
  onRowClick?: (meter: T) => void;
  onViewDetails?: (meter: T) => void;
  onEdit?: (meter: T) => void;
  onToggleStatus?: (meter: T) => void;
}

const DEFAULT_STATUS_OPTIONS: MeterFilterOption[] = [
  { value: "all", label: "All statuses" },
  { value: "Active", label: "Active" },
  { value: "Deactivated", label: "Deactivated" },
];

export function MeterTable<T extends MeterTableRow = MeterTableRow>({
  rows,
  loading = false,
  empty,
  dense = false,
  className,

  showZoneColumn = false,
  zoneFilter = "all",
  onZoneFilterChange,
  zoneOptions,

  searchValue,
  onSearchChange,
  searchPlaceholder = "Search by meter ID or owner...",
  statusFilter,
  onStatusFilterChange,
  statusOptions = DEFAULT_STATUS_OPTIONS,
  toolbar,

  sortColumn,
  sortDirection,
  onSortChange,

  currentPage,
  pageSize,
  totalRecords,
  onPageChange,

  selectable = false,
  selectedKeys,
  onSelectionChange,

  onRowClick,
  onViewDetails,
  onEdit,
  onToggleStatus,
}: MeterTableProps<T>) {
  const columns = useMemo<Column<T>[]>(() => {
    const baseColumns: Column<T>[] = [
      {
        key: "meterNumber",
        header: "Meter ID",
        sortable: true,
        width: "160px",
        cell: (row) => (
          <div className="flex flex-col">
            <span className="font-mono font-medium text-foreground">
              {row.meterNumber}
            </span>
            {row.tariffCategory && (
              <span className="text-[11px] text-muted-foreground">
                {row.tariffCategory}
              </span>
            )}
          </div>
        ),
      },
      {
        key: "ownerName",
        header: "Owner",
        sortable: true,
        cell: (row) => (
          <span className="font-medium text-foreground">{row.ownerName}</span>
        ),
      },
    ];

    if (showZoneColumn) {
      baseColumns.push({
        key: "zoneName",
        header: "Zone",
        sortable: true,
        hideBelow: "md",
        cell: (row) => (
          <span className="text-muted-foreground">{row.zoneName ?? "—"}</span>
        ),
      });
    }

    baseColumns.push(
      {
        key: "status",
        header: "Status",
        sortable: true,
        align: "center",
        width: "140px",
        cell: (row) => <StatusBadge status={row.status} />,
      },
      {
        key: "lastReading",
        header: "Last Reading",
        sortable: true,
        align: "right",
        width: "160px",
        cell: (row) => (
          <span className="num font-medium text-foreground">
            {row.lastReading.toLocaleString(undefined, {
              minimumFractionDigits: 2,
              maximumFractionDigits: 2,
            })}{" "}
            <span className="text-xs font-normal text-muted-foreground">
              kWh
            </span>
          </span>
        ),
      },
    );

    return baseColumns;
  }, [showZoneColumn]);

  const hasRowActions = Boolean(onViewDetails || onEdit || onToggleStatus);

  const getRowActions = useMemo(() => {
    if (!hasRowActions) return undefined;

    return (row: T): RowActionItem[] => {
      const actions: RowActionItem[] = [];

      if (onViewDetails) {
        actions.push({
          label: "View details",
          icon: Eye,
          onClick: () => onViewDetails(row),
        });
      }

      if (onEdit) {
        actions.push({
          label: "Edit",
          icon: Pencil,
          onClick: () => onEdit(row),
        });
      }

      if (onToggleStatus) {
        const isActive = row.status === "Active";
        actions.push({
          label: isActive ? "Deactivate" : "Activate",
          icon: isActive ? PowerOff : Power,
          variant: isActive ? "destructive" : "default",
          separator: actions.length > 0,
          onClick: () => onToggleStatus(row),
        });
      }

      return actions;
    };
  }, [hasRowActions, onViewDetails, onEdit, onToggleStatus]);

  const filtersNode = (
    <div className="flex flex-wrap items-center gap-2">
      <Select value={statusFilter} onValueChange={onStatusFilterChange}>
        <SelectTrigger
          aria-label="Filter by meter status"
          className="h-8 w-[148px] bg-surface text-xs"
        >
          <SelectValue placeholder="All statuses" />
        </SelectTrigger>
        <SelectContent>
          {statusOptions.map((option) => (
            <SelectItem key={option.value} value={option.value} className="text-xs">
              {option.label}
            </SelectItem>
          ))}
        </SelectContent>
      </Select>

      {onZoneFilterChange && zoneOptions && zoneOptions.length > 0 && (
        <Select value={zoneFilter} onValueChange={onZoneFilterChange}>
          <SelectTrigger
            aria-label="Filter by zone"
            className="h-8 w-[160px] bg-surface text-xs"
          >
            <SelectValue placeholder="All zones" />
          </SelectTrigger>
          <SelectContent>
            {zoneOptions.map((option) => (
              <SelectItem key={option.value} value={option.value} className="text-xs">
                {option.label}
              </SelectItem>
            ))}
          </SelectContent>
        </Select>
      )}
    </div>
  );

  return (
    <DataTable<T>
      columns={columns}
      rows={rows}
      getRowKey={(row) => String(row.meterId)}
      dense={dense}
      className={className}
      sortColumn={sortColumn}
      sortDirection={sortDirection}
      onSortChange={onSortChange}
      currentPage={currentPage}
      pageSize={pageSize}
      totalRecords={totalRecords}
      onPageChange={onPageChange}
      searchValue={searchValue}
      onSearchChange={onSearchChange}
      searchPlaceholder={searchPlaceholder}
      filters={filtersNode}
      toolbar={toolbar}
      selectable={selectable}
      selectedKeys={selectedKeys}
      onSelectionChange={onSelectionChange}
      rowActions={getRowActions}
      onRowClick={onRowClick}
      loading={loading}
      loadingRowCount={pageSize}
      empty={empty}
    />
  );
}
