import { useCallback, useEffect, useState } from "react";
import { useSearchParams } from "react-router-dom";
import { AlertTriangle, Bell, ShieldAlert } from "lucide-react";
import {
  ChartCard,
  DataTable,
  EmptyState,
  PageHeader,
  Select,
  SelectContent,
  SelectItem,
  SelectTrigger,
  SelectValue,
  StatCard,
  StatusBadge,
  type BadgeTone,
} from "../../../shared/components";
import { getEnterpriseAlertsData } from "../services/enterpriseAlertService";
import type { Alert, Zone } from "../types/EnterpriseAlerts";



const getSeverityTone = (severity?: string): BadgeTone => {
  switch (severity?.toLowerCase()) {
    case "critical":
      return "danger";
    case "warning":
      return "warning";
    case "info":
      return "info";
    default:
      return "neutral";
  }
};

const getAlertStatusTone = (status?: string): BadgeTone => {
  switch (status?.toLowerCase()) {
    case "open":
      return "danger";
    case "resolved":
      return "success";
    case "acknowledged":
      return "info";
    default:
      return "neutral";
  }
};

const formatDate = (date?: string) => {
  if (!date) return "—";

  const parsedDate = new Date(date);

  if (Number.isNaN(parsedDate.getTime())) {
    return "—";
  }

  return parsedDate.toLocaleString("en-IN", {
    dateStyle: "medium",
    timeStyle: "short",
  });
};

export default function EnterpriseAlerts() {
  const [searchParams, setSearchParams] = useSearchParams();
  const [alerts, setAlerts] = useState<Alert[]>([]);
  const [zones, setZones] = useState<Zone[]>([]);
  const [counts, setCounts] = useState({ total: 0, critical: 0, warning: 0, info: 0, open: 0 });
  const [totalRecords, setTotalRecords] = useState(0);
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState<string | null>(null);

  const search = searchParams.get("search") ?? "";
  const severityFilter = searchParams.get("severity") ?? "all";
  const statusFilter = searchParams.get("status") ?? "all";
  const zoneFilter = searchParams.get("zoneId") ?? "all";
  const page = Math.max(1, Number(searchParams.get("page")) || 1);
  const pageSize = 10;
  const sortBy = searchParams.get("sortBy") ?? "createdAt";
  const sortDir = searchParams.get("sortDir") === "asc" ? "asc" : "desc";
  const updateParams = useCallback((updates: Record<string, string | null>) => {
    const next = new URLSearchParams(searchParams);
    for (const [key, value] of Object.entries(updates)) {
      if (value) next.set(key, value);
      else next.delete(key);
    }
    setSearchParams(next);
  }, [searchParams, setSearchParams]);

  useEffect(() => {
    let active = true;
    const loadData = async () => {
      try {
        setLoading(true);
        setError(null);
        const result = await getEnterpriseAlertsData({
          page,
          pageSize,
          search: search.trim() || undefined,
          severity: severityFilter === "all" ? undefined : severityFilter,
          status: statusFilter === "all" ? undefined : statusFilter,
          zoneId: zoneFilter === "all" ? undefined : Number(zoneFilter),
          sortBy,
          sortDir,
        });
        if (!active) return;
        setAlerts(result.rows);
        setZones(result.zones);
        setCounts(result.counts);
        setTotalRecords(result.alerts.totalCount);
      } catch (error) {
        console.error("Failed to load enterprise alerts:", error);
        if (active) setError(error instanceof Error ? error.message : "Unable to load enterprise alerts.");
      } finally {
        if (active) setLoading(false);
      }
    };

    loadData();
    return () => { active = false; };
  }, [page, pageSize, search, severityFilter, statusFilter, zoneFilter, sortBy, sortDir]);

  const setFilter = (key: string, value: string, allValue?: string) => updateParams({ [key]: value === allValue ? null : value, page: null });

  const severityData = [
    {
      label: "Critical",
      count: counts.critical,
      color: "bg-destructive",
      text: "text-destructive",
    },
    {
      label: "Warning",
      count: counts.warning,
      color: "bg-warning",
      text: "text-warning",
    },
    {
      label: "Info",
      count: counts.info,
      color: "bg-chart-5",
      text: "text-muted-foreground",
    },
  ];

  const columns = [
    {
      key: "title",
      header: "Alert",
      sortable: true,
      cell: (row: Alert) => (
        <div>
          <p className="font-medium text-foreground">
            {row.title || "Untitled Alert"}
          </p>

          <p className="mt-0.5 max-w-md text-xs text-muted-foreground">
            {row.description || "No description available"}
          </p>
        </div>
      ),
    },
    {
      key: "meterNumber",
      header: "Meter",
      cell: (row: Alert) => (
        <span className="font-mono text-xs">{row.meterNumber || "—"}</span>
      ),
    },
    {
      key: "zone",
      header: "Zone",
      cell: (row: Alert) => {
        return row.zoneName || `Zone ${row.zoneId ?? "—"}`;
      },
    },
    {
      key: "severity",
      header: "Severity",
      sortable: true,
      cell: (row: Alert) => (
        <StatusBadge
          tone={getSeverityTone(row.severity)}
          pulse={row.severity?.toLowerCase() === "critical"}
        >
          <span className="capitalize">{row.severity || "Unknown"}</span>
        </StatusBadge>
      ),
    },
    {
      key: "status",
      header: "Status",
      sortable: true,
      cell: (row: Alert) => (
        <StatusBadge tone={getAlertStatusTone(row.status)}>
          <span className="capitalize">{row.status || "Unknown"}</span>
        </StatusBadge>
      ),
    },
    {
      key: "createdAt",
      header: "Created",
      sortable: true,
      cell: (row: Alert) => (
        <span className="num text-muted-foreground">
          {formatDate(row.createdAt)}
        </span>
      ),
    },
  ];

  return (
    <div className="space-y-6">
      <PageHeader
        eyebrow="Enterprise"
        title="Enterprise Alerts"
        subtitle="Monitor alerts and incidents across all enterprise zones."
      />

      {error && (
        <div role="alert" className="rounded-xl border border-destructive/25 bg-destructive-soft p-4 text-sm text-destructive">
          {error}
        </div>
      )}

      {/* Summary Cards */}
      <div className="grid grid-cols-1 gap-4 sm:grid-cols-2 xl:grid-cols-4">
        <StatCard
          label="Total Alerts"
      value={loading ? "..." : counts.total}
          icon={Bell}
          caption="All enterprise alerts"
          tone="default"
        />

        <StatCard
          label="Critical"
          value={loading ? "..." : counts.critical}
          icon={ShieldAlert}
          caption="Critical severity"
          tone="alert"
        />

        <StatCard
          label="Warnings"
          value={loading ? "..." : counts.warning}
          icon={AlertTriangle}
          caption={`${counts.info} informational`}
          tone="alert"
        />

        <StatCard
          label="Open Alerts"
          value={loading ? "..." : counts.open}
          icon={Bell}
          caption="Requiring review"
          tone="default"
        />
      </div>

      {/* Severity Overview */}
      <ChartCard
        title="Alert Severity Overview"
        description="Distribution of alerts by severity."
      >
        <div className="grid grid-cols-1 gap-4 sm:grid-cols-2 lg:grid-cols-4">
          {severityData.map((item) => {
            const percentage =
              counts.total > 0 ? (item.count / counts.total) * 100 : 0;

            return (
              <div
                key={item.label}
                className="rounded-xl border border-border bg-surface/50 p-4"
              >
                <div className="flex items-center justify-between">
                  <span className="text-[12.5px] font-medium text-muted-foreground">
                    {item.label}
                  </span>

                  <span className={`num text-2xl font-semibold ${item.text}`}>
                    {item.count}
                  </span>
                </div>

                <div className="mt-3 h-2 overflow-hidden rounded-full bg-muted">
                  <div
                    className={`h-full rounded-full ${item.color} transition-soft`}
                    style={{ width: `${percentage}%` }}
                  />
                </div>

                <p className="num mt-2 text-xs text-muted-foreground">
                  {percentage.toFixed(1)}% of all alerts
                </p>
              </div>
            );
          })}
        </div>
      </ChartCard>

      {/* Alert Management */}
      <DataTable
        columns={columns}
        rows={alerts}
        getRowKey={(row) => row.id}
        loading={loading}
        currentPage={page}
        pageSize={10}
        totalRecords={totalRecords}
        onPageChange={(nextPage) => updateParams({ page: String(nextPage) })}
        sortColumn={sortBy}
        sortDirection={sortDir}
        onSortChange={(column, direction) => updateParams({ sortBy: direction ? column : "createdAt", sortDir: direction ?? "desc", page: null })}
        showPagination
        searchValue={search}
        onSearchChange={(value) => setFilter("search", value)}
        searchPlaceholder="Search alerts, meters..."
        filters={
          <div className="flex flex-wrap items-center gap-2">
            <Select value={severityFilter} onValueChange={(value) => setFilter("severity", value, "all")}>
              <SelectTrigger className="w-[150px]" aria-label="Filter by severity">
                <SelectValue placeholder="All Severities" />
              </SelectTrigger>
              <SelectContent>
                <SelectItem value="all">All Severities</SelectItem>
                <SelectItem value="Critical">Critical</SelectItem>
                <SelectItem value="Warning">Warning</SelectItem>
                <SelectItem value="Info">Info</SelectItem>
              </SelectContent>
            </Select>

            <Select value={statusFilter} onValueChange={(value) => setFilter("status", value, "all")}>
              <SelectTrigger className="w-[145px]" aria-label="Filter by status">
                <SelectValue placeholder="All Statuses" />
              </SelectTrigger>
              <SelectContent>
                <SelectItem value="all">All Statuses</SelectItem>
                <SelectItem value="Open">Open</SelectItem>
                <SelectItem value="Resolved">Resolved</SelectItem>
                <SelectItem value="Acknowledged">Acknowledged</SelectItem>
              </SelectContent>
            </Select>

            <Select value={zoneFilter} onValueChange={(value) => setFilter("zoneId", value, "all")}>
              <SelectTrigger className="w-[155px]" aria-label="Filter by zone">
                <SelectValue placeholder="All Zones" />
              </SelectTrigger>
              <SelectContent>
                <SelectItem value="all">All Zones</SelectItem>
                {zones.map((zone) => (
                  <SelectItem key={zone.zoneId} value={String(zone.zoneId)}>
                    {zone.zoneName}
                  </SelectItem>
                ))}
              </SelectContent>
            </Select>
          </div>
        }
        empty={
          <EmptyState
            icon={Bell}
            title="No alerts found"
            description="No enterprise alerts match your current search or filter criteria."
          />
        }
      />
    </div>
  );
}
