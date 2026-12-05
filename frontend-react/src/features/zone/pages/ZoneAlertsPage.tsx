import { useCallback, useEffect, useMemo, useState } from "react";
import { useSearchParams } from "react-router-dom";
import { ShieldAlert, X } from "lucide-react";
import {
  Button,
  DataTable,
  EmptyState,
  PageHeader,
  Select,
  SelectContent,
  SelectItem,
  SelectTrigger,
  SelectValue,
  StatusBadge,
  type BadgeTone,
  type Column,
} from "../../../shared/components";
import { useZone } from "../context/zoneContext";
import { getZoneAlertsPage } from "../services/zoneAlertService";
import type {
  AlertSeverityFilter,
  AlertSortColumn,
  AlertSortDirection,
  AlertStatusFilter,
} from "../types/alert";
import type { ZoneAlert } from "../types/zone";

const PAGE_SIZE = 10;

const SEVERITY_OPTIONS: { value: AlertSeverityFilter; label: string }[] = [
  { value: "all", label: "All severities" },
  { value: "Critical", label: "Critical" },
  { value: "Warning", label: "Warning" },
  { value: "Info", label: "Info" },
];

const STATUS_OPTIONS: { value: AlertStatusFilter; label: string }[] = [
  { value: "all", label: "All statuses" },
  { value: "Open", label: "Open" },
  { value: "Acknowledged", label: "Acknowledged" },
  { value: "Resolved", label: "Resolved" },
];

const SEVERITY_TONE_MAP: Record<string, BadgeTone> = {
  Critical: "danger",
  Warning: "warning",
  Info: "info",
};

const STATUS_TONE_MAP: Record<string, BadgeTone> = {
  Open: "warning",
  Acknowledged: "info",
  Resolved: "success",
};

const DATE_TIME_FORMATTER = new Intl.DateTimeFormat("en-US", {
  month: "short",
  day: "numeric",
  year: "numeric",
  hour: "numeric",
  minute: "2-digit",
});

function formatAlertTimestamp(isoTimestamp: string): string {
  const parsed = new Date(isoTimestamp);
  if (Number.isNaN(parsed.getTime())) {
    return isoTimestamp;
  }
  return DATE_TIME_FORMATTER.format(parsed);
}

export default function ZoneAlertsPage() {
  const {
    zoneId,
    zone,
    isLoading: isZoneLoading,
    error: zoneError,
    refresh: refreshZone,
  } = useZone();

  const [searchParams, setSearchParams] = useSearchParams();
  const [rows, setRows] = useState<ZoneAlert[]>([]);
  const [totalRecords, setTotalRecords] = useState(0);
  const [totalZoneAlerts, setTotalZoneAlerts] = useState(0);
  const [settledQueryKey, setSettledQueryKey] = useState<string | null>(null);
  const [error, setError] = useState<string | null>(null);
  const [reloadTick, setReloadTick] = useState(0);

  // Filter, sort, and pagination state persisted in URL query params (most recent first by default).
  const rawSeverity = searchParams.get("severity");
  const severityFilter: AlertSeverityFilter =
    rawSeverity === "Critical" || rawSeverity === "Warning" || rawSeverity === "Info"
      ? rawSeverity
      : "all";
  const rawStatus = searchParams.get("status");
  const statusFilter: AlertStatusFilter =
    rawStatus === "Open" || rawStatus === "Acknowledged" || rawStatus === "Resolved"
      ? rawStatus
      : "all";
  const rawSort = searchParams.get("sortBy");
  const sortColumn: AlertSortColumn | null =
    rawSort === "alertId" ||
    rawSort === "title" ||
    rawSort === "zoneName" ||
    rawSort === "severity" ||
    rawSort === "status" ||
    rawSort === "createdAt"
      ? rawSort
      : rawSort === "none"
        ? null
        : "createdAt";
  const rawDirection = searchParams.get("sortDir");
  const sortDirection: AlertSortDirection | null =
    sortColumn === null
      ? null
      : rawDirection === "asc" || rawDirection === "desc"
        ? rawDirection
        : "desc";
  const parsedPage = Number(searchParams.get("page"));
  const currentPage = Number.isInteger(parsedPage) && parsedPage > 0 ? parsedPage : 1;

  const updateTableParams = useCallback(
    (updates: Record<string, string | null>, replace = false) => {
      const next = new URLSearchParams(searchParams);
      for (const [key, value] of Object.entries(updates)) {
        if (value) next.set(key, value);
        else next.delete(key);
      }
      if (next.toString() !== searchParams.toString()) {
        setSearchParams(next, { replace });
      }
    },
    [searchParams, setSearchParams],
  );

  const queryKey = JSON.stringify({
    zoneId,
    severityFilter,
    statusFilter,
    sortColumn,
    sortDirection,
    currentPage,
    reloadTick,
  });

  useEffect(() => {
    if (!zoneId) return;
    let active = true;

    getZoneAlertsPage({
      zoneId,
      severity: severityFilter,
      status: statusFilter,
      sortColumn,
      sortDirection,
      page: currentPage,
      pageSize: PAGE_SIZE,
    })
      .then((result) => {
        if (!active) return;
        setError(null);
        setRows(result.rows);
        setTotalRecords(result.totalRecords);
        setTotalZoneAlerts(result.totalZoneAlerts);
        setSettledQueryKey(queryKey);
      })
      .catch((err: unknown) => {
        if (!active) return;
        setError(
          err instanceof Error
            ? err.message
            : "Failed to load alerts for this zone.",
        );
        setSettledQueryKey(queryKey);
      });

    return () => {
      active = false;
    };
  }, [
    zoneId,
    severityFilter,
    statusFilter,
    sortColumn,
    sortDirection,
    currentPage,
    queryKey,
  ]);

  const handleSeverityChange = useCallback(
    (value: string) => {
      updateTableParams({ severity: value === "all" ? null : value, page: null });
    },
    [updateTableParams],
  );

  const handleStatusChange = useCallback(
    (value: string) => {
      updateTableParams({ status: value === "all" ? null : value, page: null });
    },
    [updateTableParams],
  );

  const handleSortChange = useCallback(
    (columnKey: string, direction: "asc" | "desc" | null) => {
      updateTableParams({
        sortBy: direction ? columnKey : "none",
        sortDir: direction,
        page: null,
      });
    },
    [updateTableParams],
  );

  const handleClearFilters = useCallback(() => {
    updateTableParams({ severity: null, status: null, page: null });
  }, [updateTableParams]);

  const handlePageChange = useCallback(
    (page: number) => {
      updateTableParams({ page: page > 1 ? String(page) : null });
    },
    [updateTableParams],
  );

  const columns = useMemo<Column<ZoneAlert>[]>(
    () => [
      {
        key: "alertId",
        header: "Alert ID",
        sortable: true,
        width: "110px",
        cell: (row) => (
          <span className="num font-mono font-medium text-foreground">
            #{row.alertId}
          </span>
        ),
      },
      {
        key: "title",
        header: "Alert",
        sortable: true,
        cell: (row) => (
          <div className="min-w-[220px] space-y-0.5">
            <p className="font-medium text-foreground">{row.title}</p>
            <p className="text-xs text-muted-foreground">{row.description}</p>
          </div>
        ),
      },
      {
        key: "meterNumber",
        header: "Meter",
        width: "145px",
        cell: (row) => (
          <span className="num font-mono text-foreground">
            {row.meterNumber ?? `Meter #${row.meterId}`}
          </span>
        ),
      },
      {
        key: "severity",
        header: "Severity",
        sortable: true,
        align: "center",
        width: "120px",
        cell: (row) => (
          <StatusBadge
            status={row.severity}
            tone={SEVERITY_TONE_MAP[row.severity] ?? "neutral"}
          />
        ),
      },
      {
        key: "status",
        header: "Status",
        sortable: true,
        align: "center",
        width: "140px",
        cell: (row) => (
          <StatusBadge
            status={row.status}
            tone={STATUS_TONE_MAP[row.status] ?? "neutral"}
          />
        ),
      },
      {
        key: "createdAt",
        header: "Date & Time",
        sortable: true,
        align: "right",
        width: "185px",
        hideBelow: "sm",
        cell: (row) => (
          <span className="num whitespace-nowrap text-muted-foreground">
            {formatAlertTimestamp(row.createdAt)}
          </span>
        ),
      },
    ],
    [],
  );

  const hasActiveFilters =
    severityFilter !== "all" || statusFilter !== "all";
  const combinedError = zoneError ?? error;
  const loading = isZoneLoading || (Boolean(zoneId) && settledQueryKey !== queryKey);

  const filtersNode = (
    <div className="flex flex-wrap items-center gap-2">
      <Select value={severityFilter} onValueChange={handleSeverityChange}>
        <SelectTrigger
          aria-label="Filter by alert severity"
          className="h-8 w-[148px] bg-surface text-xs"
        >
          <SelectValue placeholder="All severities" />
        </SelectTrigger>
        <SelectContent>
          {SEVERITY_OPTIONS.map((option) => (
            <SelectItem key={option.value} value={option.value} className="text-xs">
              {option.label}
            </SelectItem>
          ))}
        </SelectContent>
      </Select>

      <Select value={statusFilter} onValueChange={handleStatusChange}>
        <SelectTrigger
          aria-label="Filter by alert status"
          className="h-8 w-[148px] bg-surface text-xs"
        >
          <SelectValue placeholder="All statuses" />
        </SelectTrigger>
        <SelectContent>
          {STATUS_OPTIONS.map((option) => (
            <SelectItem key={option.value} value={option.value} className="text-xs">
              {option.label}
            </SelectItem>
          ))}
        </SelectContent>
      </Select>

      {hasActiveFilters && (
        <Button
          variant="ghost"
          size="sm"
          onClick={handleClearFilters}
          className="h-8 px-2.5 text-xs text-muted-foreground hover:text-foreground"
        >
          <X className="mr-1 size-3.5" />
          Clear filters
        </Button>
      )}
    </div>
  );

  const emptyStateNode =
    totalZoneAlerts === 0 && !hasActiveFilters ? (
      <EmptyState
        icon={ShieldAlert}
        title="No alerts in this zone"
        description="There are currently no operational alerts recorded for this zone."
      />
    ) : (
      <EmptyState
        icon={ShieldAlert}
        title="No matching alerts"
        description="No alerts match the selected severity and status filters."
        action={
          <Button variant="outline" size="sm" onClick={handleClearFilters}>
            Clear filters
          </Button>
        }
      />
    );

  return (
    <div className="space-y-6">
      <PageHeader
        eyebrow={
          zone ? `${zone.zoneName} Zone · ${zone.pincode}` : "Zone Administration"
        }
        title="Alerts"
        subtitle="Review abnormal consumption, tamper warnings, and meter health alerts in your zone."
      />

      {combinedError && (
        <div className="panel flex flex-wrap items-center justify-between gap-4 border-destructive/30 bg-destructive-soft/40 p-4">
          <div>
            <p className="text-sm font-medium text-foreground">
              Unable to load zone alerts
            </p>
            <p className="mt-0.5 text-xs text-muted-foreground">
              {combinedError}
            </p>
          </div>
          <Button
            variant="outline"
            size="sm"
            onClick={() => {
              refreshZone();
              setReloadTick((t) => t + 1);
            }}
          >
            Retry
          </Button>
        </div>
      )}

      <DataTable<ZoneAlert>
        columns={columns}
        rows={rows}
        getRowKey={(row) => String(row.alertId)}
        filters={filtersNode}
        sortColumn={sortColumn}
        sortDirection={sortDirection}
        onSortChange={handleSortChange}
        currentPage={currentPage}
        pageSize={PAGE_SIZE}
        totalRecords={totalRecords}
        onPageChange={handlePageChange}
        loading={loading}
        empty={emptyStateNode}
      />
    </div>
  );
}
