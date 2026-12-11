import { useCallback, useEffect, useState, type FormEvent } from "react";
import { useTranslation } from "react-i18next";
import { PermissionButton } from "../../../shared/components/PermissionButton";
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
import { formatLocalizedDateTime, formatLocalizedNumber, translateStatusLabel } from "../../../shared/i18n/format";
import { acknowledgeEnterpriseAlert, getEnterpriseAlertsData, resolveEnterpriseAlert } from "../services/enterpriseAlertService";
import type { Alert, Zone } from "../types/EnterpriseAlerts";
import { useRealtimeInvalidation } from "../../../shared/realtime/useRealtimeInvalidation";
import { RealtimeEventTypes } from "../../../shared/types/realtime";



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

const formatDate = (date: string | undefined, language: string) => {
  if (!date) return "—";
  return formatLocalizedDateTime(
    date,
    {
      dateStyle: "medium",
      timeStyle: "short",
    },
    language,
  );
};

export default function EnterpriseAlerts() {
  const { t, i18n } = useTranslation();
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
  const refreshAlerts = useCallback(() => setReloadTick((tick) => tick + 1), []);
  useRealtimeInvalidation({ eventTypes: [RealtimeEventTypes.AlertCreated, RealtimeEventTypes.AlertLifecycleChanged], onInvalidate: refreshAlerts });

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
          setError(error instanceof Error ? error.message : t("enterprise.alerts.loadError"));
        }
      } finally {
        if (active) setLoading(false);
      }
    };

    loadData();
    return () => { active = false; };
  }, [page, pageSize, search, severityFilter, statusFilter, zoneFilter, sortBy, sortDir, reloadTick, t]);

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
      setActionError(t("zone.alerts.notesMaxLength"));
      return;
    }
    setIsMutating(true);
    setActionError(null);
    try {
      const { alert, targetStatus } = pendingAction;
      if (targetStatus === "Acknowledged") {
        await acknowledgeEnterpriseAlert(alert.alertId, notes || undefined);
        toast.success(t("zone.alerts.acknowledgedToast", { id: alert.alertId }));
      } else {
        await resolveEnterpriseAlert(alert.alertId, notes || undefined);
        toast.success(t("zone.alerts.resolvedToast", { id: alert.alertId }));
      }
      setPendingAction(null);
      setReloadTick((tick) => tick + 1);
    } catch (actionFailure: unknown) {
      const message = actionFailure instanceof Error ? actionFailure.message : t("zone.alerts.updateError");
      setActionError(message);
      toast.error(message);
    } finally {
      setIsMutating(false);
    }
  };

  const setFilter = (key: string, value: string, allValue?: string) => updateParams({ [key]: value === allValue ? null : value, page: null });

  const severityData = [
    {
      label: t("status.critical"),
      count: counts.critical,
      color: "bg-destructive",
      text: "text-destructive",
    },
    {
      label: t("status.warning"),
      count: counts.warning,
      color: "bg-warning",
      text: "text-warning",
    },
    {
      label: t("status.info"),
      count: counts.info,
      color: "bg-chart-5",
      text: "text-muted-foreground",
    },
  ];

  const columns: Column<Alert>[] = [
    {
      key: "title",
      header: t("zone.alerts.alert"),
      sortable: true,
      cell: (row: Alert) => (
        <div>
          <p className="font-medium text-foreground">
            {row.title || t("enterprise.alerts.untitledAlert")}
          </p>

          <p className="mt-0.5 max-w-md text-xs text-muted-foreground">
            {row.description || t("enterprise.alerts.noDescription")}
          </p>
        </div>
      ),
    },
    {
      key: "meterNumber",
      header: t("endUser.meterData.meter"),
      cell: (row: Alert) => (
        <span className="font-mono text-xs">{row.meterNumber || "—"}</span>
      ),
    },
    {
      key: "zone",
      header: t("common.zone"),
      cell: (row: Alert) => {
        return row.zoneName || t("enterprise.alerts.zoneFallback", { id: row.zoneId ?? "—" });
      },
    },
    {
      key: "severity",
      header: t("zone.alerts.severity"),
      sortable: true,
      cell: (row: Alert) => (
        <StatusBadge
          tone={getSeverityTone(row.severity)}
          pulse={row.severity?.toLowerCase() === "critical"}
        >
          <span className="capitalize">{row.severity ? translateStatusLabel(row.severity, t) : t("common.unknown")}</span>
        </StatusBadge>
      ),
    },
    {
      key: "status",
      header: t("common.status"),
      sortable: true,
      cell: (row: Alert) => (
        <StatusBadge tone={getAlertStatusTone(row.status)}>
          <span className="capitalize">{row.status ? translateStatusLabel(row.status, t) : t("common.unknown")}</span>
        </StatusBadge>
      ),
    },
    {
      key: "createdAt",
      header: t("enterprise.alerts.created"),
      sortable: true,
      cell: (row: Alert) => (
        <span className="num text-muted-foreground">
          {formatDate(row.createdAt, i18n.language)}
        </span>
      ),
    },
    {
      key: "actions",
      header: t("common.actions"),
      align: "right",
      width: "230px",
      cell: (row) => {
        const isOpen = row.status === "Open";
        const isAcknowledged = row.status === "Acknowledged";
        if (!isOpen && !isAcknowledged) return <span className="text-xs text-muted-foreground">{t("zone.alerts.completed")}</span>;
        return <div className="flex items-center justify-end gap-1.5">
          {isOpen && <PermissionButton permission="alerts.acknowledge" type="button" variant="outline" size="sm" className="h-7 px-2.5 text-xs" onClick={() => openActionModal(row, "Acknowledged")}><Check className="mr-1 size-3.5" />{t("zone.alerts.acknowledge")}</PermissionButton>}
          <PermissionButton permission="alerts.resolve" type="button" variant={isOpen ? "secondary" : "outline"} size="sm" className="h-7 px-2.5 text-xs" onClick={() => openActionModal(row, "Resolved")}><CheckCheck className="mr-1 size-3.5" />{t("zone.alerts.resolve")}</PermissionButton>
        </div>;
      },
    },
  ];

  return (
    <div className="space-y-6">
      <PageHeader
        eyebrow={t("roles.enterprise.label")}
        title={t("enterprise.alerts.title")}
        subtitle={t("enterprise.alerts.subtitle")}
      />

      {error && (
        <div role="alert" className="panel flex flex-wrap items-center justify-between gap-4 border-destructive/30 bg-destructive-soft/40 p-4">
          <div><p className="text-sm font-medium text-foreground">{t("enterprise.alerts.unableToLoad")}</p><p className="mt-1 text-xs text-muted-foreground">{error}</p></div>
          <Button type="button" variant="outline" size="sm" onClick={() => setReloadTick((tick) => tick + 1)}>{t("common.retry")}</Button>
        </div>
      )}

      {/* Summary Cards */}
      <div className="grid grid-cols-1 gap-4 sm:grid-cols-2 xl:grid-cols-4">
        <StatCard
          label={t("enterprise.alerts.totalAlerts")}
          value={loading ? "..." : formatLocalizedNumber(counts.total, undefined, i18n.language)}
          icon={Bell}
          caption={t("enterprise.alerts.totalAlertsCaption")}
          tone="default"
        />

        <StatCard
          label={t("status.critical")}
          value={loading ? "..." : formatLocalizedNumber(counts.critical, undefined, i18n.language)}
          icon={ShieldAlert}
          caption={t("enterprise.alerts.criticalCaption")}
          tone="alert"
        />

        <StatCard
          label={t("enterprise.alerts.warnings")}
          value={loading ? "..." : formatLocalizedNumber(counts.warning, undefined, i18n.language)}
          icon={AlertTriangle}
          caption={t("enterprise.alerts.informationalCaption", { count: counts.info })}
          tone="alert"
        />

        <StatCard
          label={t("enterprise.alerts.openAlerts")}
          value={loading ? "..." : formatLocalizedNumber(counts.open, undefined, i18n.language)}
          icon={Bell}
          caption={t("enterprise.alerts.openAlertsCaption")}
          tone="default"
        />
      </div>

      {/* Severity Overview */}
      <ChartCard
        title={t("enterprise.alerts.severityOverviewTitle")}
        description={t("enterprise.alerts.severityOverviewDesc")}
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
                    {formatLocalizedNumber(item.count, undefined, i18n.language)}
                  </span>
                </div>

                <div className="mt-3 h-2 overflow-hidden rounded-full bg-muted">
                  <div
                    className={`h-full rounded-full ${item.color} transition-soft`}
                    style={{ width: `${percentage}%` }}
                  />
                </div>

                <p className="num mt-2 text-xs text-muted-foreground">
                  {t("enterprise.alerts.percentOfAlerts", {
                    percent: formatLocalizedNumber(percentage, { minimumFractionDigits: 1, maximumFractionDigits: 1 }, i18n.language),
                  })}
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
        searchPlaceholder={t("enterprise.alerts.searchPlaceholder")}
        filters={
          <div className="flex flex-wrap items-center gap-2">
            <Select value={severityFilter} onValueChange={(value) => setFilter("severity", value, "all")}>
              <SelectTrigger className="w-[150px]" aria-label={t("zone.alerts.filterBySeverityAria")}>
                <SelectValue placeholder={t("zone.alerts.allSeverities")} />
              </SelectTrigger>
              <SelectContent>
                <SelectItem value="all">{t("zone.alerts.allSeverities")}</SelectItem>
                <SelectItem value="Critical">{t("status.critical")}</SelectItem>
                <SelectItem value="Warning">{t("status.warning")}</SelectItem>
                <SelectItem value="Info">{t("status.info")}</SelectItem>
              </SelectContent>
            </Select>

            <Select value={statusFilter} onValueChange={(value) => setFilter("status", value, "all")}>
              <SelectTrigger className="w-[145px]" aria-label={t("zone.alerts.filterByStatusAria")}>
                <SelectValue placeholder={t("meters.allStatuses")} />
              </SelectTrigger>
              <SelectContent>
                <SelectItem value="all">{t("meters.allStatuses")}</SelectItem>
                <SelectItem value="Open">{t("status.open")}</SelectItem>
                <SelectItem value="Resolved">{t("status.resolved")}</SelectItem>
                <SelectItem value="Acknowledged">{t("status.acknowledged")}</SelectItem>
              </SelectContent>
            </Select>

            <Select value={zoneFilter} onValueChange={(value) => setFilter("zoneId", value, "all")}>
              <SelectTrigger className="w-[155px]" aria-label={t("meters.filterByZoneAria")}>
                <SelectValue placeholder={t("meters.allZones")} />
              </SelectTrigger>
              <SelectContent>
                <SelectItem value="all">{t("meters.allZones")}</SelectItem>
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
            title={t("enterprise.alerts.emptyTitle")}
            description={t("enterprise.alerts.emptyDesc")}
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
        title={pendingAction?.targetStatus === "Acknowledged" ? t("zone.alerts.acknowledgeModalTitle") : t("zone.alerts.resolveModalTitle")}
        description={pendingAction ? t("zone.alerts.actionModalDesc", {
          id: pendingAction.alert.alertId,
          title: pendingAction.alert.title ?? t("enterprise.alerts.untitledAlert"),
          status: translateStatusLabel(pendingAction.targetStatus, t),
        }) : undefined}
      >
        <form onSubmit={confirmAlertAction} className="space-y-4">
          {actionError && <div role="alert" className="rounded-lg border border-destructive/30 bg-destructive-soft/40 px-3 py-2 text-xs text-destructive">{actionError}</div>}
          <div className="space-y-1.5">
            <Label htmlFor="enterprise-alert-action-notes">{t("zone.alerts.operatorNotesLabel")}</Label>
            <textarea id="enterprise-alert-action-notes" rows={3} maxLength={300} value={actionNotes} onChange={(event) => setActionNotes(event.target.value)} disabled={isMutating} placeholder={t("zone.alerts.operatorNotesPlaceholder")} className="flex w-full rounded-lg border border-border bg-surface px-3 py-2 text-sm text-foreground placeholder:text-muted-foreground focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-ring disabled:opacity-50" />
            <p className="text-[11px] text-muted-foreground">{t("zone.alerts.notesCounter", { count: actionNotes.length })}</p>
          </div>
          <div className="flex justify-end gap-2">
            <Button type="button" variant="outline" size="sm" disabled={isMutating} onClick={() => setPendingAction(null)}>{t("common.cancel")}</Button>
            <Button type="submit" size="sm" disabled={isMutating}>{isMutating ? t("zone.alerts.updating") : pendingAction?.targetStatus === "Acknowledged" ? t("zone.alerts.confirmAcknowledge") : t("zone.alerts.confirmResolve")}</Button>
          </div>
        </form>
      </Modal>
    </div>
  );
}
