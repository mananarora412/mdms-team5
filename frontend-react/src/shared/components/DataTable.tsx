import {
  ArrowDown,
  ArrowUp,
  ChevronsUpDown,
  MoreHorizontal,
  Search as SearchIcon,
  X,
  type LucideIcon,
} from "lucide-react";
import { isValidElement, useMemo, useState, type ReactNode } from "react";
import { useTranslation } from "react-i18next";

import { cn } from "../utils/cn";
import { EmptyState } from "./EmptyState";
import { Button } from "./ui/button";
import { Checkbox } from "./ui/checkbox";
import {
  DropdownMenu,
  DropdownMenuContent,
  DropdownMenuItem,
  DropdownMenuSeparator,
  DropdownMenuTrigger,
} from "./ui/dropdown-menu";
import { Input } from "./ui/input";
import { PaginationBar } from "./ui/pagination";
import { Skeleton } from "./ui/skeleton";

export interface Column<T> {
  key: string;
  header: ReactNode;
  cell: (row: T, index: number) => ReactNode;
  align?: "left" | "right" | "center";
  width?: string;
  sortable?: boolean;
  sortValue?: (row: T) => number | string;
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
  tableClassName?: string;
  footer?: ReactNode;
  onRowClick?: (row: T) => void;

  // Sorting
  sortColumn?: string | null;
  sortDirection?: "asc" | "desc" | null;
  onSortChange?: (columnKey: string, direction: "asc" | "desc" | null) => void;

  // Pagination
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

const hideClass = {
  sm: "hidden sm:table-cell",
  md: "hidden md:table-cell",
  lg: "hidden lg:table-cell",
} as const;

export function DataTable<T>({
  columns,
  rows,
  getRowKey,
  dense = false,
  className,
  tableClassName,
  footer,
  onRowClick,

  // Sorting
  sortColumn: externalSortColumn,
  sortDirection: externalSortDirection,
  onSortChange,

  // Pagination
  currentPage = 1,
  pageSize,
  totalRecords,
  onPageChange,
  showPagination = true,

  // Search & Toolbar
  searchValue,
  onSearchChange,
  searchPlaceholder,
  toolbar,
  filters,

  // Row Selection
  selectable = false,
  selectedKeys: externalSelectedKeys,
  onSelectionChange,

  // Row Actions
  rowActions,
  rowActionsLabel,

  // States
  loading = false,
  loadingRowCount = 5,
  empty,
}: DataTableProps<T>) {
  const { t } = useTranslation();
  const resolvedSearchPlaceholder = searchPlaceholder ?? t("table.searchPlaceholder");
  const resolvedRowActionsLabel = rowActionsLabel ?? t("table.actions");
  // Uncontrolled internal sorting when external is not provided
  const [internalSort, setInternalSort] = useState<{
    key: string;
    dir: "asc" | "desc";
  } | null>(null);
  const [internalPage, setInternalPage] = useState(1);
  const [prevRows, setPrevRows] = useState(rows);

  const activeSortColumn =
    externalSortColumn !== undefined
      ? externalSortColumn
      : (internalSort?.key ?? null);
  const activeSortDir =
    externalSortDirection !== undefined
      ? externalSortDirection
      : (internalSort?.dir ?? null);

  // Reset local pagination when the dataset changes (e.g. search or filters).
  if (prevRows !== rows) {
    setPrevRows(rows);
    if (!onPageChange) {
      setInternalPage(1);
    }
  }

  // Use the external page when pagination is controlled; otherwise use local state.
  const activePage = onPageChange ? currentPage : internalPage;

  const handleSortToggle = (col: Column<T>) => {
    if (!col.sortable && !col.sortValue) return;

    let nextDir: "asc" | "desc" | null = "asc";
    if (activeSortColumn === col.key) {
      if (activeSortDir === "asc") nextDir = "desc";
      else if (activeSortDir === "desc") nextDir = null;
      else nextDir = "asc";
    }

    if (onSortChange) {
      onSortChange(col.key, nextDir);
    } else {
      setInternalSort(nextDir ? { key: col.key, dir: nextDir } : null);
    }
  };

  // Local sorting if no external handler
  const sortedRows = useMemo(() => {
    if (onSortChange || !activeSortColumn || !activeSortDir) {
      return rows;
    }
    const targetCol = columns.find((c) => c.key === activeSortColumn);
    if (!targetCol?.sortValue) {
      return rows;
    }
    const getter = targetCol.sortValue;
    return [...rows].sort((a, b) => {
      const va = getter(a);
      const vb = getter(b);
      if (va < vb) return activeSortDir === "asc" ? -1 : 1;
      if (va > vb) return activeSortDir === "asc" ? 1 : -1;
      return 0;
    });
  }, [rows, onSortChange, activeSortColumn, activeSortDir, columns]);

  // Local pagination if pageSize is provided without external onPageChange
  const displayRows = useMemo(() => {
    if (onPageChange || !pageSize) {
      return sortedRows;
    }
    const start = (activePage - 1) * pageSize;
    return sortedRows.slice(start, start + pageSize);
  }, [sortedRows, onPageChange, pageSize, activePage]);

  // Row Selection state
  const [internalSelectedKeys, setInternalSelectedKeys] = useState<string[]>(
    [],
  );
  const selectedKeys = externalSelectedKeys ?? internalSelectedKeys;

  const updateSelection = (keys: string[]) => {
    if (onSelectionChange) {
      onSelectionChange(keys);
    } else {
      setInternalSelectedKeys(keys);
    }
  };

  const visibleRowKeys = useMemo(
    () => displayRows.map((r) => getRowKey(r)),
    [displayRows, getRowKey],
  );

  const allVisibleSelected =
    visibleRowKeys.length > 0 &&
    visibleRowKeys.every((k) => selectedKeys.includes(k));
  const someVisibleSelected =
    visibleRowKeys.some((k) => selectedKeys.includes(k)) && !allVisibleSelected;

  const handleSelectAll = () => {
    if (allVisibleSelected) {
      updateSelection(selectedKeys.filter((k) => !visibleRowKeys.includes(k)));
    } else {
      const combined = Array.from(
        new Set([...selectedKeys, ...visibleRowKeys]),
      );
      updateSelection(combined);
    }
  };

  const handleRowSelect = (key: string, e: React.MouseEvent) => {
    e.stopPropagation();
    if (selectedKeys.includes(key)) {
      updateSelection(selectedKeys.filter((k) => k !== key));
    } else {
      updateSelection([...selectedKeys, key]);
    }
  };

  // Pagination calculations
  const totalCount = totalRecords !== undefined ? totalRecords : rows.length;
  const calculatedTotalPages = pageSize ? Math.ceil(totalCount / pageSize) : 1;

  const hasToolbar = Boolean(
    onSearchChange ||
    toolbar ||
    filters ||
    (selectable && selectedKeys.length > 0),
  );

  const colSpan = columns.length + (selectable ? 1 : 0) + (rowActions ? 1 : 0);

  return (
    <div
      className={cn(
        "panel flex flex-col overflow-hidden animate-rise",
        className,
      )}
    >
      {/* Optional Toolbar / Search / Filter Header */}
      {hasToolbar && (
        <div className="flex flex-wrap items-center justify-between gap-3 border-b border-border bg-card px-4 py-3 sm:px-5">
          <div className="flex flex-1 flex-wrap items-center gap-2.5 min-w-[200px]">
            {onSearchChange && (
              <div className="relative w-full max-w-xs">
                <SearchIcon className="absolute left-2.5 top-1/2 size-3.5 -translate-y-1/2 text-muted-foreground" />
                <Input
                  type="text"
                  value={searchValue ?? ""}
                  onChange={(e) => onSearchChange(e.target.value)}
                  placeholder={resolvedSearchPlaceholder}
                  className="h-8 pl-8 pr-7 text-xs bg-surface"
                />
                {searchValue && (
                  <button
                    type="button"
                    onClick={() => onSearchChange("")}
                    className="absolute right-2 top-1/2 -translate-y-1/2 text-muted-foreground hover:text-foreground"
                    aria-label={t("table.clearSearch")}
                  >
                    <X className="size-3" />
                  </button>
                )}
              </div>
            )}
            {toolbar}
            {filters}
          </div>

          {selectable && selectedKeys.length > 0 && (
            <div className="num flex items-center gap-2 text-xs font-medium text-primary">
              <span>{t("table.selectedCount", { count: selectedKeys.length })}</span>
              <Button
                variant="ghost"
                size="sm"
                onClick={() => updateSelection([])}
                className="h-6 px-2 text-[11px]"
              >
                {t("common.clear")}
              </Button>
            </div>
          )}
        </div>
      )}

      {/* Table Container */}
      <div className="w-full overflow-x-auto">
        <table
          className={cn(
            "w-full border-separate border-spacing-0 text-[13px]",
            tableClassName,
          )}
        >
          <thead>
            <tr>
              {/* Select All Checkbox Column */}
              {selectable && (
                <th
                  scope="col"
                  className="sticky top-0 z-[1] h-9 w-10 border-b border-border bg-surface pl-5 pr-2 text-left"
                >
                  <Checkbox
                    checked={
                      allVisibleSelected
                        ? true
                        : someVisibleSelected
                          ? "indeterminate"
                          : false
                    }
                    onCheckedChange={handleSelectAll}
                    aria-label={t("table.selectAllRows")}
                  />
                </th>
              )}

              {/* Data Columns */}
              {columns.map((c, colIndex) => {
                const isSortable = Boolean(c.sortable || c.sortValue);
                const active = activeSortColumn === c.key;
                const Icon = !active
                  ? ChevronsUpDown
                  : activeSortDir === "asc"
                    ? ArrowUp
                    : ArrowDown;

                const isFirstCol = !selectable && colIndex === 0;
                const isLastCol =
                  !rowActions && colIndex === columns.length - 1;

                return (
                  <th
                    key={c.key}
                    scope="col"
                    aria-sort={
                      active
                        ? activeSortDir === "asc"
                          ? "ascending"
                          : "descending"
                        : undefined
                    }
                    style={c.width ? { width: c.width } : undefined}
                    className={cn(
                      "sticky top-0 z-[1] h-9 border-b border-border bg-surface px-4 text-[11.5px] font-medium text-subtle-foreground",
                      isFirstCol && "pl-5",
                      isLastCol && "pr-5",
                      c.align === "right"
                        ? "text-right"
                        : c.align === "center"
                          ? "text-center"
                          : "text-left",
                      c.hideBelow && hideClass[c.hideBelow],
                      c.className,
                    )}
                  >
                    {isSortable ? (
                      <button
                        type="button"
                        onClick={() => handleSortToggle(c)}
                        className={cn(
                          "inline-flex cursor-pointer items-center gap-1 rounded transition-soft hover:text-foreground",
                          active && "text-foreground font-semibold",
                          c.align === "right" && "flex-row-reverse",
                        )}
                        aria-label={t("table.sortBy", {
                          column: typeof c.header === "string" ? c.header : c.key,
                        })}
                      >
                        <span>{c.header}</span>
                        <Icon
                          className={cn("size-3", !active && "opacity-50")}
                        />
                      </button>
                    ) : (
                      c.header
                    )}
                  </th>
                );
              })}

              {/* Row Actions Header */}
              {rowActions && (
                <th
                  scope="col"
                  className="sticky top-0 z-[1] h-9 w-12 border-b border-border bg-surface px-4 pr-5 text-right text-[11.5px] font-medium text-subtle-foreground"
                >
                  <span className="sr-only">{resolvedRowActionsLabel}</span>
                </th>
              )}
            </tr>
          </thead>

          <tbody>
            {loading ? (
              // Loading Skeleton Rows
              Array.from({ length: loadingRowCount }).map((_, rIdx) => (
                <tr key={`loading-row-${rIdx}`} className="h-[52px]">
                  {selectable && (
                    <td className="border-b border-border pl-5 pr-2 align-middle">
                      <Skeleton className="size-4 rounded-sm" />
                    </td>
                  )}
                  {columns.map((col, cIdx) => (
                    <td
                      key={`skeleton-cell-${rIdx}-${col.key}`}
                      className={cn(
                        "border-b border-border px-4 align-middle",
                        !selectable && cIdx === 0 && "pl-5",
                        !rowActions && cIdx === columns.length - 1 && "pr-5",
                        col.hideBelow && hideClass[col.hideBelow],
                      )}
                    >
                      <Skeleton className="h-4 w-3/4 rounded" />
                    </td>
                  ))}
                  {rowActions && (
                    <td className="border-b border-border px-4 pr-5 align-middle text-right">
                      <Skeleton className="ml-auto size-6 rounded-full" />
                    </td>
                  )}
                </tr>
              ))
            ) : displayRows.length === 0 ? (
              // Empty State
              <tr>
                <td colSpan={colSpan} className="px-5 py-12 text-center">
                  {empty ?? (
                    <EmptyState
                      title={t("table.emptyTitle")}
                      description={t("table.emptyDescription")}
                    />
                  )}
                </td>
              </tr>
            ) : (
              // Data Rows
              displayRows.map((row, rowIdx) => {
                const key = getRowKey(row);
                const isSelected = selectedKeys.includes(key);

                return (
                  <tr
                    key={key}
                    onClick={onRowClick ? () => onRowClick(row) : undefined}
                    className={cn(
                      "group/row transition-soft hover:bg-surface-hover",
                      isSelected && "bg-surface-hover/80",
                      onRowClick && "cursor-pointer",
                    )}
                  >
                    {/* Row Checkbox */}
                    {selectable && (
                      <td className="border-b border-border pl-5 pr-2 align-middle group-last/row:border-b-0">
                        <Checkbox
                          checked={isSelected}
                          onClick={(e: React.MouseEvent) =>
                            handleRowSelect(key, e)
                          }
                          aria-label={t("table.selectRow", { key })}
                        />
                      </td>
                    )}

                    {/* Data Cells */}
                    {columns.map((c, colIndex) => {
                      const isFirstCol = !selectable && colIndex === 0;
                      const isLastCol =
                        !rowActions && colIndex === columns.length - 1;

                      return (
                        <td
                          key={c.key}
                          className={cn(
                            "border-b border-border px-4 align-middle group-last/row:border-b-0",
                            dense ? "h-11" : "h-[52px]",
                            isFirstCol && "pl-5",
                            isLastCol && "pr-5",
                            c.align === "right"
                              ? "text-right"
                              : c.align === "center"
                                ? "text-center"
                                : "text-left",
                            c.hideBelow && hideClass[c.hideBelow],
                            c.className,
                          )}
                        >
                          {c.cell(row, rowIdx)}
                        </td>
                      );
                    })}

                    {/* Row Actions Menu */}
                    {rowActions && (
                      <td className="border-b border-border px-4 pr-5 align-middle text-right group-last/row:border-b-0">
                        <div
                          className="flex justify-end"
                          onClick={(e) => e.stopPropagation()}
                        >
                          <DropdownMenu>
                            <DropdownMenuTrigger asChild>
                              <Button
                                variant="ghost"
                                size="icon-sm"
                                className="size-7 text-muted-foreground hover:text-foreground"
                                aria-label={t("table.rowActions")}
                              >
                                <MoreHorizontal className="size-4" />
                              </Button>
                            </DropdownMenuTrigger>
                            <DropdownMenuContent align="end" className="w-44">
                              {rowActions(row).map((action, actionIdx) => {
                                const isComponentIcon =
                                  typeof action.icon === "function" ||
                                  (typeof action.icon === "object" &&
                                    action.icon !== null &&
                                    !isValidElement(action.icon) &&
                                    "$$typeof" in action.icon);
                                const ActionIcon = isComponentIcon
                                  ? (action.icon as LucideIcon)
                                  : null;

                                return (
                                  <div key={`action-${actionIdx}`}>
                                    {action.separator && (
                                      <DropdownMenuSeparator />
                                    )}
                                    <DropdownMenuItem
                                      disabled={action.disabled}
                                      onClick={action.onClick}
                                      className={cn(
                                        "cursor-pointer text-xs",
                                        action.variant === "destructive" &&
                                          "text-destructive focus:bg-destructive-soft focus:text-destructive",
                                      )}
                                    >
                                      {ActionIcon ? (
                                        <ActionIcon className="mr-2 size-3.5" />
                                      ) : (
                                        isValidElement(action.icon) && (
                                          <span className="mr-2 inline-flex">
                                            {action.icon}
                                          </span>
                                        )
                                      )}
                                      {action.label}
                                    </DropdownMenuItem>
                                  </div>
                                );
                              })}
                            </DropdownMenuContent>
                          </DropdownMenu>
                        </div>
                      </td>
                    )}
                  </tr>
                );
              })
            )}
          </tbody>
        </table>
      </div>

      {footer}

      {/* Pagination Footer */}
      {showPagination && pageSize && calculatedTotalPages > 0 && (
        <div className="border-t border-border">
          <PaginationBar
            currentPage={activePage}
            totalPages={calculatedTotalPages}
            totalRecords={totalCount}
            pageSize={pageSize}
            onPageChange={(page) => {
              if (onPageChange) {
                onPageChange(page);
              } else {
                setInternalPage(page);
              }
            }}
          />
        </div>
      )}
    </div>
  );
}
