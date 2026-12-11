import { useCallback, useEffect, useMemo, useState, type FormEvent } from "react";
import { useTranslation } from "react-i18next";
import { useSearchParams } from "react-router-dom";
import { Check, CheckCheck, ShieldAlert, X } from "lucide-react";
import {
  Button,
  DataTable,
  EmptyState,
  Input,
  Label,
  Modal,
  PageHeader,
  Select,
  SelectContent,
  SelectItem,
  SelectTrigger,
  SelectValue,
  StatusBadge,
  toast,
  type BadgeTone,
  type Column,
} from "../../../shared/components";
import { PermissionButton } from "../../../shared/components/PermissionButton";
import { formatLocalizedDateTime, translateStatusLabel } from "../../../shared/i18n/format";
import { useZone } from "../context/zoneContext";
import { useRealtimeInvalidation } from "../../../shared/realtime/useRealtimeInvalidation";
import { RealtimeEventTypes } from "../../../shared/types/realtime";
import {
  acknowledgeZoneAlert,
  getZoneAlertsPage,
  resolveZoneAlert,
} from "../services/zoneAlertService";
import type {
  AlertSeverityFilter,
  AlertRuleFilter,
  AlertSortColumn,
  AlertSortDirection,
  AlertStatusFilter,
} from "../types/alert";
import type { ZoneAlert } from "../types/zone";
import { getApiErrorMessage } from "../utils/apiErrorHelpers";

const PAGE_SIZE = 10;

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

function formatAlertTimestamp(isoTimestamp: string, language: string): string {
  return formatLocalizedDateTime(
    isoTimestamp,
    {
      month: "short",
      day: "numeric",
      year: "numeric",
      hour: "numeric",
      minute: "2-digit",
    },
    language,
  );
}

export default function ZoneAlertsPage() {
  const { t, i18n } = useTranslation();
  const {
    zoneId,
    zone,
    isLoading: isZoneLoading,
    error: zoneError,
    refresh: refreshZone,
  } = useZone();

  const [searchParams, setSearchParams] = useSearchParams();
  const [searchDraft, setSearchDraft] = useState(searchParams.get("search") ?? "");
  const [rows, setRows] = useState<ZoneAlert[]>([]);
  const [totalRecords, setTotalRecords] = useState(0);
  const [totalZoneAlerts, setTotalZoneAlerts] = useState(0);
  const [settledQueryKey, setSettledQueryKey] = useState<string | null>(null);
  const [error, setError] = useState<string | null>(null);
  const [reloadTick, setReloadTick] = useState(0);
  const [pendingAction, setPendingAction] = useState<{
    alert: ZoneAlert;
    targetStatus: "Acknowledged" | "Resolved";
  } | null>(null);
  const [actionNotes, setActionNotes] = useState("");
  const [actionError, setActionError] = useState<string | null>(null);
  const [isMutating, setIsMutating] = useState(false);

  // Filter, sort, and pagination state persisted in URL query params (most recent first by default).
  const rawSeverity = searchParams.get("severity");
  const severityFilter: AlertSeverityFilter =
    rawSeverity === "Critical" || rawSeverity === "Warning" || rawSeverity === "Info"
      ? rawSeverity
      : "all";
  const rawRuleType = searchParams.get("ruleType");
  const ruleTypeFilter: AlertRuleFilter =
    rawRuleType === "HighConsumption" || rawRuleType === "LowConsumption" ||
    rawRuleType === "AbnormalFrequency" || rawRuleType === "InactiveMeter" || rawRuleType === "Manual"
      ? rawRuleType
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
  const searchFilter = searchParams.get("search")?.trim() ?? "";
  const fromFilter = searchParams.get("from") ?? "";
  const toFilter = searchParams.get("to") ?? "";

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
    ruleTypeFilter,
    statusFilter,
    sortColumn,
    sortDirection,
    currentPage,
    searchFilter,
    fromFilter,
    toFilter,
    reloadTick,
  });

  const refreshAlerts = useCallback(() => {
    setReloadTick((tick) => tick + 1);
  }, []);

  useRealtimeInvalidation({
    eventTypes: [RealtimeEventTypes.AlertCreated, RealtimeEventTypes.AlertLifecycleChanged],
    onInvalidate: refreshAlerts,
    enabled: Boolean(zoneId),
  });

  useEffect(() => {
    if (!zoneId) return;
    let active = true;

    getZoneAlertsPage({
      zoneId,
      severity: severityFilter,
      ruleType: ruleTypeFilter,
      status: statusFilter,
      sortColumn,
      sortDirection,
      search: searchFilter,
      from: fromFilter || undefined,
      to: toFilter || undefined,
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
            : t("zone.alerts.loadError"),
        );
        setSettledQueryKey(queryKey);
      });

    return () => {
      active = false;
    };
  }, [
    zoneId,
    severityFilter,
    ruleTypeFilter,
    statusFilter,
    sortColumn,
    sortDirection,
    currentPage,
    searchFilter,
    fromFilter,
    toFilter,
    queryKey,
    t,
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

  const handleRuleTypeChange = useCallback(
    (value: string) => {
      updateTableParams({ ruleType: value === "all" ? null : value, page: null });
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
    setSearchDraft("");
    updateTableParams({ severity: null, ruleType: null, status: null, search: null, from: null, to: null, page: null });
  }, [updateTableParams]);

  const handleApplySearch = useCallback(() => {
    updateTableParams({ search: searchDraft.trim() || null, page: null });
  }, [searchDraft, updateTableParams]);

  const handleDateFilterChange = useCallback((key: "from" | "to", value: string) => {
    updateTableParams({ [key]: value || null, page: null });
  }, [updateTableParams]);

  const handlePageChange = useCallback(
    (page: number) => {
      updateTableParams({ page: page > 1 ? String(page) : null });
    },
    [updateTableParams],
  );

  const openActionModal = useCallback(
    (alert: ZoneAlert, targetStatus: "Acknowledged" | "Resolved") => {
      setPendingAction({ alert, targetStatus });
      setActionNotes("");
      setActionError(null);
    },
    [setPendingAction, setActionNotes, setActionError],
  );

  const handleConfirmAlertAction = useCallback(
    async (event: FormEvent<HTMLFormElement>) => {
      event.preventDefault();
      if (!pendingAction || isMutating) return;

      const trimmedNotes = actionNotes.trim();
      if (trimmedNotes.length > 300) {
        setActionError(t("zone.alerts.notesMaxLength"));
        return;
      }

      setIsMutating(true);
      setActionError(null);
      try {
        const { alert, targetStatus } = pendingAction;
        if (targetStatus === "Acknowledged") {
          await acknowledgeZoneAlert(alert.alertId, trimmedNotes || undefined);
          toast.success(t("zone.alerts.acknowledgedToast", { id: alert.alertId }));
        } else {
          await resolveZoneAlert(alert.alertId, trimmedNotes || undefined);
          toast.success(t("zone.alerts.resolvedToast", { id: alert.alertId }));
        }
        setPendingAction(null);
        setReloadTick((t) => t + 1);
      } catch (err: unknown) {
        const message = getApiErrorMessage(
          err,
          t("zone.alerts.updateError"),
        );
        setActionError(message);
        toast.error(message);
      } finally {
        setIsMutating(false);
      }
    },
    [
      pendingAction,
      isMutating,
      actionNotes,
      setActionError,
      setIsMutating,
      setPendingAction,
      setReloadTick,
      t,
    ],
  );

  const severityOptions = useMemo<{ value: AlertSeverityFilter; label: string }[]>(
    () => [
      { value: "all", label: t("zone.alerts.allSeverities") },
      { value: "Critical", label: t("status.critical") },
      { value: "Warning", label: t("status.warning") },
      { value: "Info", label: t("status.info") },
    ],
    [t],
  );

  const statusOptions = useMemo<{ value: AlertStatusFilter; label: string }[]>(
    () => [
      { value: "all", label: t("meters.allStatuses") },
      { value: "Open", label: t("status.open") },
      { value: "Acknowledged", label: t("status.acknowledged") },
      { value: "Resolved", label: t("status.resolved") },
    ],
    [t],
  );

  const ruleTypeOptions = useMemo<{ value: AlertRuleFilter; label: string }[]>(
    () => [
      { value: "all", label: t("zone.alerts.allRuleTypes") },
      { value: "HighConsumption", label: t("zone.alerts.ruleHighConsumption") },
      { value: "LowConsumption", label: t("zone.alerts.ruleLowConsumption") },
      { value: "AbnormalFrequency", label: t("zone.alerts.ruleAbnormalFrequency") },
      { value: "InactiveMeter", label: t("zone.alerts.ruleInactiveMeter") },
      { value: "Manual", label: t("zone.alerts.ruleManual") },
    ],
    [t],
  );

  const columns = useMemo<Column<ZoneAlert>[]>(
    () => [
      {
        key: "alertId",
        header: t("zone.alerts.alertId"),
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
        header: t("zone.alerts.alert"),
        sortable: true,
        cell: (row) => (
          <div className="min-w-[220px] space-y-0.5">
            <p className="font-medium text-foreground">{row.title}</p>
            <p className="text-xs text-muted-foreground">
              {[row.ruleType?.replace(/([a-z])([A-Z])/g, "$1 $2"), row.ownerName, row.description]
                .filter(Boolean)
                .join(" · ")}
            </p>
          </div>
        ),
      },
      {
        key: "meterNumber",
        header: t("endUser.meterData.meter"),
        width: "145px",
        cell: (row) => (
          <span className="num font-mono text-foreground">
            {row.meterNumber ?? t("zone.alerts.meterFallback", { id: row.meterId })}
          </span>
        ),
      },
      {
        key: "severity",
        header: t("zone.alerts.severity"),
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
        header: t("common.status"),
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
        header: t("zone.alerts.dateTime"),
        sortable: true,
        align: "right",
        width: "185px",
        hideBelow: "sm",
        cell: (row) => (
          <span className="num whitespace-nowrap text-muted-foreground">
            {formatAlertTimestamp(row.createdAt, i18n.language)}
          </span>
        ),
      },
      {
        key: "actions",
        header: t("common.actions"),
        align: "right",
        width: "215px",
        cell: (row) => {
          const isOpen = row.status === "Open";
          const isAcknowledged = row.status === "Acknowledged";
          if (!isOpen && !isAcknowledged) {
            return (
              <span className="text-xs text-muted-foreground">{t("zone.alerts.completed")}</span>
            );
          }
          return (
            <div className="flex items-center justify-end gap-1.5">
              {isOpen && (
                <PermissionButton permission="alerts.acknowledge"
                  type="button"
                  variant="outline"
                  size="sm"
                  className="h-7 px-2.5 text-xs"
                  onClick={() => openActionModal(row, "Acknowledged")}
                >
                  <Check className="mr-1 size-3.5" />
                  {t("zone.alerts.acknowledge")}
                </PermissionButton>
              )}
                <PermissionButton permission="alerts.resolve"
                type="button"
                variant={isOpen ? "secondary" : "outline"}
                size="sm"
                className="h-7 px-2.5 text-xs"
                onClick={() => openActionModal(row, "Resolved")}
              >
                <CheckCheck className="mr-1 size-3.5" />
                {t("zone.alerts.resolve")}
                </PermissionButton>
            </div>
          );
        },
      },
    ],
    [openActionModal, t, i18n.language],
  );

  const hasActiveFilters =
    severityFilter !== "all" || ruleTypeFilter !== "all" || statusFilter !== "all" || Boolean(searchFilter || fromFilter || toFilter);
  const combinedError = zoneError ?? error;
  const loading = isZoneLoading || (Boolean(zoneId) && settledQueryKey !== queryKey);

  const filtersNode = (
    <div className="flex flex-wrap items-center gap-2">
      <Input
        value={searchDraft}
        onChange={(event) => setSearchDraft(event.target.value)}
        onKeyDown={(event) => { if (event.key === "Enter") { event.preventDefault(); handleApplySearch(); } }}
        placeholder={t("zone.alerts.searchPlaceholder")}
        aria-label={t("zone.alerts.searchPlaceholder")}
        className="h-8 w-[190px] bg-surface text-xs"
      />
      <Select value={severityFilter} onValueChange={handleSeverityChange}>
        <SelectTrigger
          aria-label={t("zone.alerts.filterBySeverityAria")}
          className="h-8 w-[148px] bg-surface text-xs"
        >
          <SelectValue placeholder={t("zone.alerts.allSeverities")} />
        </SelectTrigger>
        <SelectContent>
          {severityOptions.map((option) => (
            <SelectItem key={option.value} value={option.value} className="text-xs">
              {option.label}
            </SelectItem>
          ))}
        </SelectContent>
      </Select>

      <Select value={ruleTypeFilter} onValueChange={handleRuleTypeChange}>
        <SelectTrigger aria-label={t("zone.alerts.filterByRuleTypeAria")} className="h-8 w-[176px] bg-surface text-xs">
          <SelectValue placeholder={t("zone.alerts.allRuleTypes")} />
        </SelectTrigger>
        <SelectContent>
          {ruleTypeOptions.map((option) => (
            <SelectItem key={option.value} value={option.value} className="text-xs">{option.label}</SelectItem>
          ))}
        </SelectContent>
      </Select>

      <Select value={statusFilter} onValueChange={handleStatusChange}>
        <SelectTrigger
          aria-label={t("zone.alerts.filterByStatusAria")}
          className="h-8 w-[148px] bg-surface text-xs"
        >
          <SelectValue placeholder={t("meters.allStatuses")} />
        </SelectTrigger>
        <SelectContent>
          {statusOptions.map((option) => (
            <SelectItem key={option.value} value={option.value} className="text-xs">
              {option.label}
            </SelectItem>
          ))}
        </SelectContent>
      </Select>

      <label className="flex items-center gap-1.5 text-xs text-muted-foreground">
        <span>{t("common.from")}</span>
        <Input type="date" value={fromFilter} onChange={(event) => handleDateFilterChange("from", event.target.value)} className="h-8 w-[145px] bg-surface text-xs" />
      </label>
      <label className="flex items-center gap-1.5 text-xs text-muted-foreground">
        <span>{t("common.to")}</span>
        <Input type="date" value={toFilter} min={fromFilter || undefined} onChange={(event) => handleDateFilterChange("to", event.target.value)} className="h-8 w-[145px] bg-surface text-xs" />
      </label>
      <Button variant="outline" size="sm" onClick={handleApplySearch} className="h-8 px-2.5 text-xs">
        {t("common.filter")}
      </Button>

      {hasActiveFilters && (
        <Button
          variant="ghost"
          size="sm"
          onClick={handleClearFilters}
          className="h-8 px-2.5 text-xs text-muted-foreground hover:text-foreground"
        >
          <X className="mr-1 size-3.5" />
          {t("zone.alerts.clearFilters")}
        </Button>
      )}
    </div>
  );

  const emptyStateNode =
    totalZoneAlerts === 0 && !hasActiveFilters ? (
      <EmptyState
        icon={ShieldAlert}
        title={t("zone.alerts.emptyZoneTitle")}
        description={t("zone.alerts.emptyZoneDesc")}
      />
    ) : (
      <EmptyState
        icon={ShieldAlert}
        title={t("zone.alerts.emptyFilteredTitle")}
        description={t("zone.alerts.emptyFilteredDesc")}
        action={
          <Button variant="outline" size="sm" onClick={handleClearFilters}>
            {t("zone.alerts.clearFilters")}
          </Button>
        }
      />
    );

  return (
    <div className="space-y-6">
      <PageHeader
        eyebrow={
          zone
            ? t("zone.dashboard.zoneEyebrow", { zone: zone.zoneName, pincode: zone.pincode })
            : t("roles.zone-admin.subtitle")
        }
        title={t("pages.alerts")}
        subtitle={t("zone.alerts.subtitle")}
      />

      {combinedError && (
        <div className="panel flex flex-wrap items-center justify-between gap-4 border-destructive/30 bg-destructive-soft/40 p-4">
          <div>
            <p className="text-sm font-medium text-foreground">
              {t("zone.alerts.unableToLoad")}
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
            {t("common.retry")}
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

      <Modal
        open={Boolean(pendingAction)}
        onOpenChange={(open) => {
          if (!open && !isMutating) {
            setPendingAction(null);
            setActionError(null);
          }
        }}
        title={
          pendingAction?.targetStatus === "Acknowledged"
            ? t("zone.alerts.acknowledgeModalTitle")
            : t("zone.alerts.resolveModalTitle")
        }
        description={
          pendingAction
            ? t("zone.alerts.actionModalDesc", {
                id: pendingAction.alert.alertId,
                title: pendingAction.alert.title,
                status: translateStatusLabel(pendingAction.targetStatus, t),
              })
            : undefined
        }
      >
        <form onSubmit={handleConfirmAlertAction} className="space-y-4">
          {actionError && (
            <div
              className="rounded-lg border border-destructive/30 bg-destructive-soft/40 px-3 py-2 text-xs text-destructive"
              role="alert"
            >
              {actionError}
            </div>
          )}

          <div className="space-y-1.5">
            <Label htmlFor="zone-alert-action-notes">
              {t("zone.alerts.operatorNotesLabel")}
            </Label>
            <textarea
              id="zone-alert-action-notes"
              rows={3}
              maxLength={300}
              value={actionNotes}
              onChange={(event) => setActionNotes(event.target.value)}
              disabled={isMutating}
              placeholder={t("zone.alerts.operatorNotesPlaceholder")}
              className="flex w-full rounded-lg border border-border bg-surface px-3 py-2 text-sm text-foreground placeholder:text-muted-foreground focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-ring disabled:opacity-50"
            />
            <p className="text-[11px] text-muted-foreground">
              {t("zone.alerts.notesCounter", { count: actionNotes.length })}
            </p>
          </div>

          <div className="flex items-center justify-end gap-2">
            <Button
              type="button"
              variant="outline"
              size="sm"
              disabled={isMutating}
              onClick={() => setPendingAction(null)}
            >
              {t("common.cancel")}
            </Button>
            <Button type="submit" size="sm" disabled={isMutating}>
              {isMutating
                ? t("zone.alerts.updating")
                : pendingAction?.targetStatus === "Acknowledged"
                  ? t("zone.alerts.confirmAcknowledge")
                  : t("zone.alerts.confirmResolve")}
            </Button>
          </div>
        </form>
      </Modal>
    </div>
  );
}
