import { useCallback, useEffect, useState, type FormEvent } from "react";
import { useSearchParams } from "react-router-dom";
import { AlertTriangle, Bell, Check, CheckCheck, ShieldAlert } from "lucide-react";
import {
  Button,
  ChartCard,
  DataTable,
  EmptyState,
  Label,
  Modal,
  PageHeader,
  Select,
  SelectContent,
  SelectItem,
  SelectTrigger,
  SelectValue,
  StatCard,
  StatusBadge,
  toast,
  type BadgeTone,
  type Column,
} from "../../../shared/components";
import { acknowledgeEnterpriseAlert, getEnterpriseAlertsData, resolveEnterpriseAlert } from "../services/enterpriseAlertService";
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
  const [reloadTick, setReloadTick] = useState(0);
  const [pendingAction, setPendingAction] = useState<{ alert: Alert; targetStatus: "Acknowledged" | "Resolved" } | null>(null);
  const [actionNotes, setActionNotes] = useState("");
  const [actionError, setActionError] = useState<string | null>(null);
  const [isMutating, setIsMutating] = useState(false);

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
        if (active) {
          setAlerts([]);
          setTotalRecords(0);
          setError(error instanceof Error ? error.message : "Unable to load enterprise alerts.");
        }
      } finally {
        if (active) setLoading(false);
      }
    };

    loadData();
    return () => { active = false; };
  }, [page, pageSize, search, severityFilter, statusFilter, zoneFilter, sortBy, sortDir, reloadTick]);

  const openActionModal = useCallback((alert: Alert, targetStatus: "Acknowledged" | "Resolved") => {
    setPendingAction({ alert, targetStatus });
    setActionNotes("");
    setActionError(null);
  }, []);

  const confirmAlertAction = async (event: FormEvent<HTMLFormElement>) => {
    event.preventDefault();
    if (!pendingAction || isMutating) return;
    const notes = actionNotes.trim();
    if (notes.length > 300) {
      setActionError("Notes cannot exceed 300 characters.");
      return;
    }
    setIsMutating(true);
    setActionError(null);
    try {
      const { alert, targetStatus } = pendingAction;
      if (targetStatus === "Acknowledged") {
        await acknowledgeEnterpriseAlert(alert.alertId, notes || undefined);
        toast.success(`Alert #${alert.alertId} acknowledged.`);
      } else {
        await resolveEnterpriseAlert(alert.alertId, notes || undefined);
        toast.success(`Alert #${alert.alertId} resolved.`);
      }
      setPendingAction(null);
      setReloadTick((tick) => tick + 1);
    } catch (actionFailure: unknown) {
      const message = actionFailure instanceof Error ? actionFailure.message : "Unable to update alert status.";
      setActionError(message);
      toast.error(message);
    } finally {
      setIsMutating(false);
    }
  };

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

  const columns: Column<Alert>[] = [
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
    {
      key: "actions",
      header: "Actions",
      align: "right",
      width: "230px",
      cell: (row) => {
        const isOpen = row.status === "Open";
        const isAcknowledged = row.status === "Acknowledged";
        if (!isOpen && !isAcknowledged) return <span className="text-xs text-muted-foreground">Completed</span>;
        return <div className="flex items-center justify-end gap-1.5">
          {isOpen && <Button type="button" variant="outline" size="sm" className="h-7 px-2.5 text-xs" onClick={() => openActionModal(row, "Acknowledged")}><Check className="mr-1 size-3.5" />Acknowledge</Button>}
          <Button type="button" variant={isOpen ? "secondary" : "outline"} size="sm" className="h-7 px-2.5 text-xs" onClick={() => openActionModal(row, "Resolved")}><CheckCheck className="mr-1 size-3.5" />Resolve</Button>
        </div>;
      },
    },
  ];

  return (
    <div className="space-y-6">
      <PageHeader
        eyebrow="Enterprise"
        title="Enterprise Alerts"
        subtitle="Monitor alerts across all enterprise zones. Acknowledge and resolve actions update operational alert status, not personal notification read state."
      />

      {error && (
        <div role="alert" className="panel flex flex-wrap items-center justify-between gap-4 border-destructive/30 bg-destructive-soft/40 p-4">
          <div><p className="text-sm font-medium text-foreground">Unable to load enterprise alerts</p><p className="mt-1 text-xs text-muted-foreground">{error}</p></div>
          <Button type="button" variant="outline" size="sm" onClick={() => setReloadTick((tick) => tick + 1)}>Retry</Button>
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
      <DataTable<Alert>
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

      <Modal
        open={Boolean(pendingAction)}
        onOpenChange={(open) => {
          if (!open && !isMutating) {
            setPendingAction(null);
            setActionError(null);
          }
        }}
        title={pendingAction?.targetStatus === "Acknowledged" ? "Acknowledge alert" : "Resolve alert"}
        description={pendingAction ? `Update alert #${pendingAction.alert.alertId} (${pendingAction.alert.title ?? "Untitled alert"}) to ${pendingAction.targetStatus}.` : undefined}
      >
        <form onSubmit={confirmAlertAction} className="space-y-4">
          {actionError && <div role="alert" className="rounded-lg border border-destructive/30 bg-destructive-soft/40 px-3 py-2 text-xs text-destructive">{actionError}</div>}
          <div className="space-y-1.5">
            <Label htmlFor="enterprise-alert-action-notes">Operator notes (optional)</Label>
            <textarea id="enterprise-alert-action-notes" rows={3} maxLength={300} value={actionNotes} onChange={(event) => setActionNotes(event.target.value)} disabled={isMutating} placeholder="Add investigation or resolution notes (max 300 characters)…" className="flex w-full rounded-lg border border-border bg-surface px-3 py-2 text-sm text-foreground placeholder:text-muted-foreground focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-ring disabled:opacity-50" />
            <p className="text-[11px] text-muted-foreground">{actionNotes.length}/300 characters</p>
          </div>
          <div className="flex justify-end gap-2">
            <Button type="button" variant="outline" size="sm" disabled={isMutating} onClick={() => setPendingAction(null)}>Cancel</Button>
            <Button type="submit" size="sm" disabled={isMutating}>{isMutating ? "Updating…" : pendingAction?.targetStatus === "Acknowledged" ? "Confirm acknowledge" : "Confirm resolve"}</Button>
          </div>
        </form>
      </Modal>
    </div>
  );
}
