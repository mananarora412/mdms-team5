import { useCallback, useEffect, useRef, useState } from "react";
import { useTranslation } from "react-i18next";
import { useLocation, useNavigate, useSearchParams } from "react-router-dom";
import { Download, Gauge, Loader2, Plus, PowerOff, Upload } from "lucide-react";
import {
  Button,
  ConfirmDialog,
  DataTable,
  EmptyState,
  MeterTable,
  Modal,
  PageHeader,
  StatusBadge,
  toast,
} from "../../../shared/components";
import { PermissionButton } from "../../../shared/components/PermissionButton";
import { ROUTES } from "../../../app/routePaths";
import { useZone } from "../context/zoneContext";
import {
  bulkDeactivateZoneMeters,
  createZoneMeter,
  exportZoneMetersCsv,
  getZoneConsumers,
  getZoneMetersPage,
  updateZoneMeter,
  updateZoneMeterStatus,
} from "../services/zoneMeterService";
import type {
  BulkMeterDeactivationResponse,
  MeterSortColumn,
  MeterStatusFilter,
  SortDirection,
  ZoneConsumerOption,
  ZoneMeterRow,
} from "../types/meter";
import {
  MeterFormModal,
  type MeterFormErrors,
  type MeterFormValues,
} from "../components/MeterFormModal";
import { CsvImportModal } from "../components/CsvImportModal";
import { BulkDeactivationResultModal } from "../components/BulkDeactivationResultModal";
import { extractFormApiError, getApiErrorMessage } from "../utils/apiErrorHelpers";
import { useRealtimeInvalidation } from "../../../shared/realtime/useRealtimeInvalidation";
import { RealtimeEventTypes } from "../../../shared/types/realtime";
import { formatLocalizedDateTime } from "../../../shared/i18n/format";
import {
  getZoneMeterCommandHistory,
  getZoneMeterCommandResults,
  getZoneMeterCommandSummary,
  submitZoneMeterCommand,
  type MeterCommandBatch,
  type MeterCommandKind,
  type MeterCommandResult,
  type MeterCommandSummary,
} from "../services/zoneMeterCommandService";

const PAGE_SIZE = 10;

interface ZoneMetersLocationState {
  openAddMeter?: boolean;
}

export default function ZoneMetersPage() {
  const { t } = useTranslation();
  const navigate = useNavigate();
  const location = useLocation();
  const [searchParams, setSearchParams] = useSearchParams();
  const {
    zoneId,
    zone,
    isLoading: isZoneLoading,
    error: zoneError,
    refresh: refreshZone,
  } = useZone();

  const [consumers, setConsumers] = useState<ZoneConsumerOption[]>([]);
  const [settledConsumersKey, setSettledConsumersKey] = useState<string | null>(
    null,
  );

  const [rows, setRows] = useState<ZoneMeterRow[]>([]);
  const [totalRecords, setTotalRecords] = useState(0);
  const [totalZoneMeters, setTotalZoneMeters] = useState(0);
  const [settledQueryKey, setSettledQueryKey] = useState<string | null>(null);
  const [error, setError] = useState<string | null>(null);
  const [reloadTick, setReloadTick] = useState(0);

  // Query state is reflected in the URL so refresh, Back and Forward preserve the table view.
  const searchInput = searchParams.get("search") ?? "";
  const rawStatus = searchParams.get("status");
  const statusFilter: MeterStatusFilter =
    rawStatus === "Active" || rawStatus === "Deactivated" ? rawStatus : "all";
  const rawSort = searchParams.get("sortBy");
  const sortColumn: MeterSortColumn | null =
    rawSort === "meterNumber" || rawSort === "ownerName" || rawSort === "status" || rawSort === "lastReading"
      ? rawSort
      : null;
  const rawDirection = searchParams.get("sortDir");
  const sortDirection: SortDirection | null = rawDirection === "asc" || rawDirection === "desc"
    ? rawDirection
    : null;
  const parsedPage = Number(searchParams.get("page"));
  const currentPage = Number.isInteger(parsedPage) && parsedPage > 0 ? parsedPage : 1;
  const [debouncedSearch, setDebouncedSearch] = useState(searchInput);

  const shouldOpenAddOnMount = Boolean(
    (location.state as ZoneMetersLocationState | null)?.openAddMeter ||
      new URLSearchParams(location.search).get("action") === "add",
  );

  // Modal & ConfirmDialog state
  const [formOpen, setFormOpen] = useState(shouldOpenAddOnMount);
  const [formMode, setFormMode] = useState<"add" | "edit">("add");
  const [editingMeter, setEditingMeter] = useState<ZoneMeterRow | null>(null);
  const [formSubmitting, setFormSubmitting] = useState(false);
  const [formServerError, setFormServerError] = useState<string | null>(null);
  const [formServerErrors, setFormServerErrors] = useState<MeterFormErrors>({});

  const [toggleTarget, setToggleTarget] = useState<ZoneMeterRow | null>(null);
  const [toggleSubmitting, setToggleSubmitting] = useState(false);

  // S06 Import, Export, and Bulk Deactivation state
  const [importOpen, setImportOpen] = useState(false);
  const [exportingCsv, setExportingCsv] = useState(false);
  const [selectedKeys, setSelectedKeys] = useState<string[]>([]);
  const [bulkConfirmOpen, setBulkConfirmOpen] = useState(false);
  const [bulkSubmitting, setBulkSubmitting] = useState(false);
  const [bulkResult, setBulkResult] =
    useState<BulkMeterDeactivationResponse | null>(null);
  const [commandKind, setCommandKind] = useState<MeterCommandKind>("PingMeter");
  const [commandConfirmOpen, setCommandConfirmOpen] = useState(false);
  const [commandSubmitting, setCommandSubmitting] = useState(false);
  const [commandBatches, setCommandBatches] = useState<MeterCommandBatch[]>([]);
  const [commandHistoryError, setCommandHistoryError] = useState<string | null>(null);
  const [commandHistoryLoading, setCommandHistoryLoading] = useState(true);
  const [commandRefreshTick, setCommandRefreshTick] = useState(0);
  const [focusedCommandId, setFocusedCommandId] = useState<number | null>(null);
  const [commandSummary, setCommandSummary] = useState<MeterCommandSummary | null>(null);
  const [commandResults, setCommandResults] = useState<MeterCommandResult[]>([]);
  const [commandDetailsId, setCommandDetailsId] = useState<number | null>(null);
  const [commandResultsPage, setCommandResultsPage] = useState(1);
  const [commandResultsTotal, setCommandResultsTotal] = useState(0);
  const [commandResultsLoading, setCommandResultsLoading] = useState(false);
  const [commandDetailsError, setCommandDetailsError] = useState<string | null>(null);
  const commandSubmitLock = useRef(false);
  const commandIdempotencyKey = useRef("");

  const refreshCommandHistory = useCallback(() => {
    setCommandHistoryLoading(true);
    setCommandRefreshTick((tick) => tick + 1);
  }, []);
  useRealtimeInvalidation({
    eventTypes: [RealtimeEventTypes.CommandStatusChanged],
    onInvalidate: refreshCommandHistory,
    enabled: Boolean(zoneId),
  });

  useEffect(() => {
    if (!zoneId) return;
    let active = true;
    getZoneMeterCommandHistory(zoneId)
      .then((page) => {
        if (!active) return;
        setCommandBatches(page.items);
        setCommandHistoryError(null);
      })
      .catch((err: unknown) => {
        if (!active) return;
        setCommandHistoryError(getApiErrorMessage(err, "Command history could not be loaded."));
      })
      .finally(() => { if (active) setCommandHistoryLoading(false); });
    return () => { active = false; };
  }, [zoneId, commandRefreshTick]);

  useEffect(() => {
    if (focusedCommandId === null) {
      return;
    }
    let active = true;
    Promise.all([
      getZoneMeterCommandSummary(focusedCommandId),
      getZoneMeterCommandResults(focusedCommandId, commandResultsPage, 10),
    ]).then(([summary, resultPage]) => {
      if (!active) return;
      setCommandSummary(summary);
      setCommandResults(resultPage.items);
      setCommandResultsTotal(resultPage.totalCount);
      setCommandDetailsId(focusedCommandId);
    }).catch((err: unknown) => {
      if (active) setCommandDetailsError(getApiErrorMessage(err, "Command results could not be loaded."));
    }).finally(() => { if (active) setCommandResultsLoading(false); });
    return () => { active = false; };
  }, [focusedCommandId, commandResultsPage, commandRefreshTick]);

  useEffect(() => {
    if (focusedCommandId === null || (commandSummary && ["Completed", "CompletedWithErrors", "Failed"].includes(commandSummary.status))) return;
    const timer = window.setInterval(() => setCommandRefreshTick((tick) => tick + 1), 5000);
    return () => window.clearInterval(timer);
  }, [focusedCommandId, commandSummary]);

  // Clear navigation state/query param after consuming it so refresh doesn't re-open
  useEffect(() => {
    if (shouldOpenAddOnMount) {
      navigate(location.pathname, { replace: true, state: null });
    }
  }, [shouldOpenAddOnMount, location.pathname, navigate]);

  const updateTableParams = useCallback((updates: Record<string, string | null>, replace = false) => {
    const next = new URLSearchParams(searchParams);
    for (const [key, value] of Object.entries(updates)) {
      if (value) next.set(key, value);
      else next.delete(key);
    }
    if (next.toString() !== searchParams.toString()) {
      setSearchParams(next, { replace });
    }
  }, [searchParams, setSearchParams]);

  // Keep the URL as the source of truth; delay only the service query while typing.
  useEffect(() => {
    const timer = window.setTimeout(() => setDebouncedSearch(searchInput), 250);
    return () => window.clearTimeout(timer);
  }, [searchInput]);

  const consumersKey = `${zoneId}-${reloadTick}`;
  const consumersLoaded = settledConsumersKey === consumersKey;

  // Load zone consumers once per zoneId (for owner-name resolution and Add/Edit dropdown)
  useEffect(() => {
    if (!zoneId) return;
    let active = true;

    getZoneConsumers(zoneId)
      .then((result) => {
        if (!active) return;
        setError(null);
        setConsumers(result);
        setSettledConsumersKey(consumersKey);
      })
      .catch((err: unknown) => {
        if (!active) return;
        setError(
          err instanceof Error
            ? err.message
            : t("zone.meters.loadConsumersError"),
        );
        setSettledConsumersKey(consumersKey);
      });

    return () => {
      active = false;
    };
  }, [zoneId, consumersKey, t]);

  const queryKey = JSON.stringify({
    zoneId,
    debouncedSearch,
    statusFilter,
    sortColumn,
    sortDirection,
    currentPage,
    reloadTick,
  });

  // Fetch paginated meters whenever query state or consumers change
  useEffect(() => {
    if (!zoneId || !consumersLoaded) return;
    let active = true;

    getZoneMetersPage(
      {
        zoneId,
        search: debouncedSearch,
        status: statusFilter,
        sortColumn,
        sortDirection,
        page: currentPage,
        pageSize: PAGE_SIZE,
      },
    )
      .then((result) => {
        if (!active) return;
        setError(null);
        setRows(result.rows);
        setTotalRecords(result.totalRecords);
        setTotalZoneMeters(result.totalZoneMeters);
        setSettledQueryKey(queryKey);
      })
      .catch((err: unknown) => {
        if (!active) return;
        setError(
          err instanceof Error
            ? err.message
            : t("zone.meters.loadMetersError"),
        );
        setSettledQueryKey(queryKey);
      });

    return () => {
      active = false;
    };
  }, [
    zoneId,
    consumersLoaded,
    consumers,
    debouncedSearch,
    statusFilter,
    sortColumn,
    sortDirection,
    currentPage,
    queryKey,
    t,
  ]);

  const handleSearchChange = useCallback((value: string) => {
    updateTableParams({ search: value || null, page: null }, true);
  }, [updateTableParams]);

  const handleStatusFilterChange = useCallback((value: string) => {
    updateTableParams({ status: value === "all" ? null : value, page: null });
  }, [updateTableParams]);

  const handleSortChange = useCallback(
    (columnKey: string, direction: "asc" | "desc" | null) => {
      updateTableParams({
        sortBy: direction ? columnKey : null,
        sortDir: direction,
        page: null,
      });
    },
    [updateTableParams],
  );

  const handleResetFilters = useCallback(() => {
    setDebouncedSearch("");
    updateTableParams({ search: null, status: null, page: null });
  }, [setDebouncedSearch, updateTableParams]);

  const handlePageChange = useCallback((page: number) => {
    updateTableParams({ page: page > 1 ? String(page) : null });
  }, [updateTableParams]);

  const clearServerFormFeedback = useCallback(
    (field?: keyof MeterFormValues) => {
      setFormServerError(null);
      if (field) {
        setFormServerErrors((prev) => {
          if (!prev[field]) return prev;
          const next = { ...prev };
          delete next[field];
          return next;
        });
      } else {
        setFormServerErrors({});
      }
    },
    [setFormServerError, setFormServerErrors],
  );

  const handleOpenAdd = useCallback(() => {
    setFormMode("add");
    setEditingMeter(null);
    setFormServerError(null);
    setFormServerErrors({});
    setFormOpen(true);
  }, [
    setEditingMeter,
    setFormMode,
    setFormOpen,
    setFormServerError,
    setFormServerErrors,
  ]);

  const handleOpenEdit = useCallback((meter: ZoneMeterRow) => {
    setFormMode("edit");
    setEditingMeter(meter);
    setFormServerError(null);
    setFormServerErrors({});
    setFormOpen(true);
  }, [
    setEditingMeter,
    setFormMode,
    setFormOpen,
    setFormServerError,
    setFormServerErrors,
  ]);

  const handleViewDetails = useCallback(
    (meter: ZoneMeterRow) => {
      navigate(
        ROUTES.ZONE.METER_DETAILS.replace(":meterId", String(meter.meterId)),
      );
    },
    [navigate],
  );

  const handleValidatedSubmit = useCallback(
    async (mode: "add" | "edit", values: MeterFormValues) => {
      if (!zoneId) return;
      setFormSubmitting(true);
      setFormServerError(null);
      setFormServerErrors({});

      const ownerUserId = Number(values.ownerUserId);
      const lastReading =
        values.lastReading.trim() !== "" ? Number(values.lastReading) : undefined;
      const latitude =
        values.latitude.trim() !== "" ? Number(values.latitude) : null;
      const longitude =
        values.longitude.trim() !== "" ? Number(values.longitude) : null;

      try {
        if (mode === "add") {
          const created = await createZoneMeter({
            meterNumber: values.meterNumber,
            ownerUserId,
            zoneId,
            address: values.address,
            installedDate: values.installedDate || undefined,
            tariffCategory: values.tariffCategory || undefined,
            status: values.status === "Deactivated" ? "Deactivated" : "Active",
            lastReading,
            latitude,
            longitude,
          });
          setFormOpen(false);
          setReloadTick((t) => t + 1);
          refreshZone();
          toast.success(t("zone.meters.registeredToast", { meterNumber: created.meterNumber }));
        } else if (editingMeter) {
          const updated = await updateZoneMeter(editingMeter.meterId, {
            meterNumber: values.meterNumber,
            ownerUserId,
            zoneId,
            address: values.address,
            installedDate: values.installedDate || undefined,
            tariffCategory: values.tariffCategory || undefined,
            lastReading,
            latitude,
            longitude,
          });
          setFormOpen(false);
          setReloadTick((t) => t + 1);
          refreshZone();
          toast.success(t("zone.meters.updatedToast", { meterNumber: updated.meterNumber }));
        }
      } catch (err: unknown) {
        const extracted = extractFormApiError<keyof MeterFormValues>(
          err,
          {
            meterNumber: "meterNumber",
            ownerUserId: "ownerUserId",
            address: "address",
            tariffCategory: "tariffCategory",
            status: "status",
            installedDate: "installedDate",
            lastReading: "lastReading",
          },
          mode === "add"
            ? t("zone.meters.registerError")
            : t("zone.meters.updateError"),
          {
            duplicate_meter_number: "meterNumber",
            owner_inactive: "ownerUserId",
          },
        );
        setFormServerError(extracted.formError);
        setFormServerErrors(extracted.fieldErrors);
      } finally {
        setFormSubmitting(false);
      }
    },
    [
      editingMeter,
      refreshZone,
      setFormOpen,
      setFormServerError,
      setFormServerErrors,
      setFormSubmitting,
      setReloadTick,
      zoneId,
      t,
    ],
  );

  const handleConfirmToggleStatus = useCallback(async () => {
    if (!toggleTarget || toggleSubmitting) return;
    const nextStatus =
      toggleTarget.status === "Deactivated" ? "Active" : "Deactivated";
    setToggleSubmitting(true);
    try {
      const updated = await updateZoneMeterStatus(
        toggleTarget.meterId,
        nextStatus,
      );
      setToggleTarget(null);
      setReloadTick((t) => t + 1);
      refreshZone();
      toast.success(
        nextStatus === "Active"
          ? t("zone.meters.activatedToast", { meterNumber: updated.meterNumber })
          : t("zone.meters.deactivatedToast", { meterNumber: updated.meterNumber }),
      );
    } catch (err: unknown) {
      setToggleTarget(null);
      toast.error(
        getApiErrorMessage(err, t("zone.meters.toggleStatusError")),
      );
    } finally {
      setToggleSubmitting(false);
    }
  }, [
    refreshZone,
    setReloadTick,
    setToggleSubmitting,
    setToggleTarget,
    toggleSubmitting,
    toggleTarget,
    t,
  ]);

  const handleExportCsv = useCallback(async () => {
    if (!zoneId || exportingCsv) return;
    setExportingCsv(true);
    try {
      const fileName = await exportZoneMetersCsv({
        zoneId,
        search: debouncedSearch,
        status: statusFilter,
        sortColumn,
        sortDirection,
      });
      toast.success(t("zone.meters.exportSuccess", { fileName }));
    } catch (err: unknown) {
      toast.error(getApiErrorMessage(err, t("zone.meters.exportError")));
    } finally {
      setExportingCsv(false);
    }
  }, [
    debouncedSearch,
    exportingCsv,
    setExportingCsv,
    sortColumn,
    sortDirection,
    statusFilter,
    zoneId,
    t,
  ]);

  const handleConfirmBulkDeactivate = useCallback(async () => {
    if (selectedKeys.length === 0 || bulkSubmitting) return;
    const meterIds = selectedKeys
      .map((key) => Number(key))
      .filter((id) => Number.isInteger(id) && id > 0);
    if (meterIds.length === 0) return;

    setBulkSubmitting(true);
    try {
      const response = await bulkDeactivateZoneMeters(meterIds);
      setBulkConfirmOpen(false);

      const failedIds = new Set(
        response.outcomes
          .filter((o) => o.outcome !== "Deactivated" && o.outcome !== "Skipped")
          .map((o) => String(o.meterId)),
      );
      setSelectedKeys((prev) => prev.filter((key) => failedIds.has(key)));
      setReloadTick((t) => t + 1);
      refreshZone();

      if (response.failedCount > 0 || response.skippedCount > 0) {
        setBulkResult(response);
      }

      if (response.failedCount > 0) {
        toast.warning(
          t("zone.meters.bulkPartialWarning", {
            succeeded: response.succeededCount,
            skipped: response.skippedCount,
            failed: response.failedCount,
          }),
        );
      } else {
        toast.success(
          response.skippedCount > 0
            ? t("zone.meters.bulkSuccessWithSkipped", {
                count: response.succeededCount,
                skipped: response.skippedCount,
              })
            : t("zone.meters.bulkSuccess", { count: response.succeededCount }),
        );
      }
    } catch (err: unknown) {
      setBulkConfirmOpen(false);
      toast.error(
        getApiErrorMessage(err, t("zone.meters.bulkError")),
      );
    } finally {
      setBulkSubmitting(false);
    }
  }, [
    bulkSubmitting,
    refreshZone,
    selectedKeys,
    setBulkConfirmOpen,
    setBulkResult,
    setBulkSubmitting,
    setReloadTick,
    setSelectedKeys,
    t,
  ]);

  const handleSubmitMeterCommand = useCallback(async () => {
    if (selectedKeys.length === 0 || commandSubmitting || commandSubmitLock.current) return;
    const meterIds = [...new Set(selectedKeys.map(Number).filter((id) => Number.isInteger(id) && id > 0))];
    if (meterIds.length === 0) return;
    commandSubmitLock.current = true;
    if (!commandIdempotencyKey.current) commandIdempotencyKey.current = crypto.randomUUID();
    setCommandSubmitting(true);
    try {
      const accepted = await submitZoneMeterCommand(commandKind, meterIds, commandIdempotencyKey.current);
      commandIdempotencyKey.current = "";
      setCommandConfirmOpen(false);
      setSelectedKeys([]);
      setCommandDetailsId(null);
      setCommandResultsLoading(true);
      setCommandResultsPage(1);
      setFocusedCommandId(accepted.requestId);
      refreshCommandHistory();
      toast.success(`Command request #${accepted.requestId} queued for ${accepted.totalCount} meter(s).`);
    } catch (err: unknown) {
      toast.error(getApiErrorMessage(err, "The command could not be submitted."));
    } finally {
      commandSubmitLock.current = false;
      setCommandSubmitting(false);
    }
  }, [
    commandKind,
    commandSubmitting,
    refreshCommandHistory,
    selectedKeys,
    setCommandSubmitting,
    setCommandConfirmOpen,
    setSelectedKeys,
    setFocusedCommandId,
    setCommandDetailsId,
    setCommandResultsLoading,
    setCommandResultsPage,
  ]);

  const combinedError = zoneError ?? error;
  const loading = isZoneLoading || (Boolean(zoneId) && (!consumersLoaded || settledQueryKey !== queryKey));
  const hasActiveFilters =
    debouncedSearch.trim().length > 0 || statusFilter !== "all";

  const emptyStateNode =
    totalZoneMeters === 0 && !hasActiveFilters ? (
      <EmptyState
        icon={Gauge}
        title={t("zone.meters.emptyZoneTitle")}
        description={t("zone.meters.emptyZoneDesc")}
        action={
          <Button size="sm" onClick={handleOpenAdd}>
            <Plus className="mr-1.5 size-3.5" />
            {t("zone.dashboard.addMeter")}
          </Button>
        }
      />
    ) : (
      <EmptyState
        icon={Gauge}
        title={t("zone.meters.emptyFilteredTitle")}
        description={t("zone.meters.emptyFilteredDesc")}
        action={
          <Button variant="outline" size="sm" onClick={handleResetFilters}>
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
        title={t("pages.meterManagement")}
        subtitle={t("zone.meters.subtitle")}
        actions={
          <div className="flex flex-wrap items-center gap-2">
            <Button
              variant="outline"
              size="sm"
              disabled={!zoneId || exportingCsv}
              onClick={handleExportCsv}
            >
              {exportingCsv ? (
                <Loader2 className="mr-1.5 size-3.5 animate-spin" />
              ) : (
                <Download className="mr-1.5 size-3.5" />
              )}
              {exportingCsv ? t("zone.meters.exporting") : t("zone.reports.exportCsv")}
            </Button>
            <Button
              variant="outline"
              size="sm"
              disabled={!zoneId}
              onClick={() => setImportOpen(true)}
            >
              <Upload className="mr-1.5 size-3.5" />
              {t("zone.meters.importCsv")}
            </Button>
            <Button size="sm" onClick={handleOpenAdd} disabled={!zoneId}>
              <Plus className="mr-1.5 size-3.5" />
              {t("zone.dashboard.addMeter")}
            </Button>
          </div>
        }
      />

      {combinedError && (
        <div className="panel flex flex-wrap items-center justify-between gap-4 border-destructive/30 bg-destructive-soft/40 p-4">
          <div>
            <p className="text-sm font-medium text-foreground">
              {t("zone.meters.unableToLoad")}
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

      {selectedKeys.length > 0 && (
        <div
          role="region"
          aria-label={t("zone.meters.bulkActionsAria")}
          className="panel flex flex-wrap items-center justify-between gap-4 border-primary/30 bg-primary/5 px-4 py-3"
        >
          <p className="text-xs font-medium text-foreground">
            {t("zone.meters.selectedMetersCount", { count: selectedKeys.length })}
          </p>
          <div className="flex flex-wrap items-center gap-3">
            <Button
              variant="outline"
              size="sm"
              disabled={bulkSubmitting}
              onClick={() => setSelectedKeys([])}
            >
              {t("zone.meters.clearSelection")}
            </Button>
            <div className="flex flex-wrap items-center gap-2">
              <select
                aria-label="Command type"
                className="h-9 w-full rounded-md border border-input bg-background px-3 text-sm sm:w-56"
                value={commandKind}
                disabled={commandSubmitting}
                onChange={(event) => setCommandKind(event.target.value as MeterCommandKind)}
              >
                <option value="PingMeter">Ping meters</option>
                <option value="RequestLatestReading">Request latest reading</option>
              </select>
              <PermissionButton permission="commands.bulk.submit"
                variant="default"
                size="sm"
                disabled={commandSubmitting}
                onClick={() => { commandIdempotencyKey.current = crypto.randomUUID(); setCommandConfirmOpen(true); }}
              >
                {commandSubmitting ? <Loader2 className="mr-1.5 size-3.5 animate-spin" /> : null}
                Send command
              </PermissionButton>
            </div>
              <Button
              variant="destructive"
              size="sm"
              disabled={bulkSubmitting}
              onClick={() => setBulkConfirmOpen(true)}
            >
              <PowerOff className="mr-1.5 size-3.5" />
              {t("zone.meters.deactivateSelected", { count: selectedKeys.length })}
              </Button>
          </div>
        </div>
      )}

      <MeterTable<ZoneMeterRow>
        rows={rows}
        loading={loading}
        showZoneColumn={false}
        searchValue={searchInput}
        onSearchChange={handleSearchChange}
        searchPlaceholder={t("meters.searchPlaceholder")}
        statusFilter={statusFilter}
        onStatusFilterChange={handleStatusFilterChange}
        sortColumn={sortColumn}
        sortDirection={sortDirection}
        onSortChange={handleSortChange}
        currentPage={currentPage}
        pageSize={PAGE_SIZE}
        totalRecords={totalRecords}
        onPageChange={handlePageChange}
        selectable
        selectedKeys={selectedKeys}
        onSelectionChange={setSelectedKeys}
        onViewDetails={handleViewDetails}
        onEdit={handleOpenEdit}
        onToggleStatus={setToggleTarget}
        onRowClick={handleViewDetails}
        empty={emptyStateNode}
      />

      <section className="panel space-y-4 p-4" aria-labelledby="zone-command-history-title">
        <div className="flex flex-wrap items-center justify-between gap-3">
          <div>
            <h2 id="zone-command-history-title" className="text-base font-semibold">Meter command history</h2>
            <p className="text-sm text-muted-foreground">Recent commands for your assigned zone.</p>
          </div>
          <Button variant="outline" size="sm" disabled={commandHistoryLoading} onClick={refreshCommandHistory}>
            {commandHistoryLoading ? <Loader2 className="mr-1.5 size-3.5 animate-spin" /> : null}
            Refresh
          </Button>
        </div>
        {commandHistoryError ? <p role="alert" className="text-sm text-destructive">{commandHistoryError}</p> : null}
        {commandBatches.length === 0 && !commandHistoryLoading ? (
          <p className="text-sm text-muted-foreground">No meter commands have been submitted.</p>
        ) : (
          <div className="overflow-x-auto">
            <table className="w-full min-w-[640px] text-left text-sm">
              <thead><tr className="border-b text-muted-foreground"><th className="py-2 pr-3">Request</th><th className="py-2 pr-3">Command</th><th className="py-2 pr-3">Meters</th><th className="py-2 pr-3">Status</th><th className="py-2 pr-3">Submitted</th><th className="py-2">Results</th></tr></thead>
              <tbody>{commandBatches.map((batch) => (
                <tr key={batch.requestId} className="border-b last:border-0">
                  <td className="py-2 pr-3">#{batch.requestId}</td>
                  <td className="py-2 pr-3">{batch.commandType === "PingMeter" ? "Ping" : "Latest reading"}</td>
                  <td className="py-2 pr-3">{batch.totalCount}</td>
                  <td className="py-2 pr-3"><StatusBadge status={batch.status} /></td>
                  <td className="py-2 pr-3">{formatLocalizedDateTime(batch.createdAtUtc)}</td>
                  <td className="py-2"><Button variant="link" size="sm" onClick={() => { setCommandSummary(null); setCommandResults([]); setCommandResultsPage(1); setCommandDetailsId(null); setCommandDetailsError(null); setCommandResultsLoading(true); setFocusedCommandId(batch.requestId); }}>View details</Button></td>
                </tr>
              ))}</tbody>
            </table>
          </div>
        )}
      </section>

      <Modal
        open={focusedCommandId !== null}
        onOpenChange={(open) => { if (!open) { setFocusedCommandId(null); setCommandSummary(null); setCommandResults([]); setCommandDetailsId(null); setCommandDetailsError(null); } }}
        title={`Request #${focusedCommandId ?? ""} details`}
        description="Execution summary and individual meter command results for your assigned zone."
        size="xl"
      >
        {focusedCommandId !== null && commandDetailsId !== focusedCommandId ? <p role="status" className="text-sm text-muted-foreground">Loading command details…</p> : null}
        {commandDetailsError && <p role="alert" className="text-sm text-destructive">{commandDetailsError}</p>}
        {commandSummary && commandDetailsId === focusedCommandId ? <div className="space-y-4">
          {(() => {
            const pendingCount = commandSummary.pendingCount + commandSummary.queuedCount + commandSummary.processingCount;
            const completedCount = commandSummary.succeededCount + commandSummary.failedCount;
            const progress = commandSummary.totalCount > 0 ? Math.round((completedCount / commandSummary.totalCount) * 100) : 0;
            const finished = pendingCount === 0;
            const tone = pendingCount > 0 ? "warning" : commandSummary.failedCount > 0 ? "danger" : "success";
            return <div className="rounded-lg bg-muted/50 p-3" role="status" aria-live="polite">
              <div className="flex flex-wrap items-center gap-2"><StatusBadge status={commandSummary.status} tone={tone} dot={!finished} /><span className="text-sm text-muted-foreground">{commandSummary.commandType === "PingMeter" ? "Ping meters" : "Request latest reading"}</span><span className="text-xs text-muted-foreground">{finished ? "Execution complete" : "Execution in progress"}</span></div>
              {!finished && <progress className="mt-3 h-1.5 w-full overflow-hidden rounded-full accent-primary" value={progress} max={100} aria-label={`Execution progress ${progress}%`} />}
              <div className="mt-3 flex flex-wrap gap-x-4 gap-y-1 text-xs"><span className="text-muted-foreground">Total {commandSummary.totalCount}</span><span className="text-warning">Queued {commandSummary.queuedCount + commandSummary.pendingCount}</span><span className="text-info">Processing {commandSummary.processingCount}</span><span className="text-success">Succeeded {commandSummary.succeededCount}</span><span className="text-destructive">Failed {commandSummary.failedCount}</span></div>
            </div>;
          })()}
          <DataTable
            columns={[
              { key: "meterNumber", header: "Meter", cell: (result: MeterCommandResult) => <span className="font-medium">{result.meterNumber}</span> },
              { key: "status", header: "Status", cell: (result: MeterCommandResult) => <StatusBadge status={result.status} /> },
              { key: "resultSummary", header: "Outcome", cell: (result: MeterCommandResult) => <span title={result.resultPayloadJson ?? undefined}>{result.resultSummary ?? "—"}</span> },
              { key: "errorMessage", header: "Error", cell: (result: MeterCommandResult) => result.errorMessage ?? "—" },
              { key: "completedAtUtc", header: "Completed", cell: (result: MeterCommandResult) => result.completedAtUtc ? formatLocalizedDateTime(result.completedAtUtc) : "—" },
            ]}
            rows={commandResults}
            getRowKey={(result) => String(result.commandId)}
            loading={commandResultsLoading}
            currentPage={commandResultsPage}
            pageSize={10}
            totalRecords={commandResultsTotal}
            onPageChange={(page) => { setCommandResultsLoading(true); setCommandResultsPage(page); }}
            showPagination
            empty={<EmptyState title="No meter results yet" description="Individual command outcomes will appear here." />}
          />
        </div> : null}
      </Modal>

      <MeterFormModal
        open={formOpen}
        onOpenChange={setFormOpen}
        mode={formMode}
        zoneName={zone?.zoneName}
        consumers={consumers}
        initialMeter={editingMeter}
        submitting={formSubmitting}
        serverFormError={formServerError}
        serverErrors={formServerErrors}
        onClearServerError={clearServerFormFeedback}
        onValidatedSubmit={handleValidatedSubmit}
      />

      <ConfirmDialog
        open={Boolean(toggleTarget)}
        onOpenChange={(open) => {
          if (!open && !toggleSubmitting) setToggleTarget(null);
        }}
        loading={toggleSubmitting}
        title={
          toggleTarget?.status === "Deactivated"
            ? t("zone.meters.activateConfirmTitle", { meterNumber: toggleTarget.meterNumber })
            : t("zone.meters.deactivateConfirmTitle", { meterNumber: toggleTarget?.meterNumber ?? t("endUser.meterData.meter").toLowerCase() })
        }
        description={
          toggleTarget?.status === "Deactivated"
            ? t("zone.meters.activateConfirmDesc", {
                meterNumber: toggleTarget.meterNumber,
                ownerName: toggleTarget.ownerName,
              })
            : toggleTarget
              ? t("zone.meters.deactivateConfirmDesc", {
                  meterNumber: toggleTarget.meterNumber,
                  ownerName: toggleTarget.ownerName,
                })
              : ""
        }
        confirmText={
          toggleTarget?.status === "Deactivated" ? t("common.activate") : t("common.deactivate")
        }
        variant={
          toggleTarget?.status === "Deactivated" ? "default" : "destructive"
        }
        onConfirm={handleConfirmToggleStatus}
      />

      <ConfirmDialog
        open={commandConfirmOpen}
        onOpenChange={(open) => { if (!open && !commandSubmitting) setCommandConfirmOpen(false); }}
        loading={commandSubmitting}
        title={`Confirm ${commandKind === "PingMeter" ? "ping" : "latest-reading request"}`}
        description={`Send this command to ${selectedKeys.length} selected meter(s)? It will be processed asynchronously.`}
        confirmText={commandSubmitting ? "Submitting…" : "Send command"}
        onConfirm={handleSubmitMeterCommand}
      />

      <ConfirmDialog
        open={bulkConfirmOpen}
        onOpenChange={(open) => {
          if (!open && !bulkSubmitting) setBulkConfirmOpen(false);
        }}
        loading={bulkSubmitting}
        title={t("zone.meters.bulkConfirmTitle", { count: selectedKeys.length })}
        description={t("zone.meters.bulkConfirmDesc", { count: selectedKeys.length })}
        confirmText={t("zone.meters.deactivateSelected", { count: selectedKeys.length })}
        variant="destructive"
        onConfirm={handleConfirmBulkDeactivate}
      />

      <CsvImportModal
        kind="meters"
        open={importOpen}
        onOpenChange={setImportOpen}
        zoneName={zone?.zoneName}
        onImported={() => {
          setReloadTick((t) => t + 1);
          refreshZone();
        }}
      />

      <BulkDeactivationResultModal
        result={bulkResult}
        onOpenChange={(open) => {
          if (!open) setBulkResult(null);
        }}
      />
    </div>
  );
}
