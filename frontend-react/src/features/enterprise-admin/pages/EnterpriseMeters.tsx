import { useCallback, useEffect, useMemo, useRef, useState, type FormEvent } from "react";
import { useTranslation } from "react-i18next";
import { useSearchParams } from "react-router-dom";
import { AlertTriangle, Gauge, Zap } from "lucide-react";
import {
  Bar,
  BarChart,
  CartesianGrid,
  ResponsiveContainer,
  Tooltip,
  XAxis,
  YAxis,
} from "recharts";

import {
  ChartCard,
  ChartTooltipCard,
  ConfirmDialog,
  Button,
  DataTable,
  EmptyState,
  Input,
  Label,
  MeterTable,
  Modal,
  PageHeader,
  StatCard,
  StatusBadge,
  toast,
  type MeterFilterOption,
  type MeterTableRow,
} from "../../../shared/components";
import { PermissionButton } from "../../../shared/components/PermissionButton";

import { getEnterpriseMetersData, getEnterpriseCommandHistory, getEnterpriseCommandResults, getEnterpriseCommandSummary, submitEnterpriseMeterCommand, type EnterpriseCommandBatch, type EnterpriseCommandSummary, type EnterpriseMeterCommand } from "../services/enterpriseMeterService";
import { useRealtimeInvalidation } from "../../../shared/realtime/useRealtimeInvalidation";
import { RealtimeEventTypes } from "../../../shared/types/realtime";
import type { Meter, Zone, ConsumptionSeries } from "../types/EnterpriseMeters";
import { getZoneConsumers, updateMeter, updateMeterStatus } from "../services/enterpriseManagementService";
import { formatLocalizedDateTime, formatLocalizedNumber } from "../../../shared/i18n/format";
import { isApiError } from "../../../shared/types/api";





const PAGE_SIZE = 10;

export default function EnterpriseMeters() {
  const { t, i18n } = useTranslation();
  const [searchParams, setSearchParams] = useSearchParams();
  const [meters, setMeters] = useState<Meter[]>([]);
  const [zones, setZones] = useState<Zone[]>([]);
  const [consumption, setConsumption] = useState<ConsumptionSeries[]>([]);
  const [totalRecords, setTotalRecords] = useState(0);
  const [overview, setOverview] = useState({ totalMeters: 0, activeMeters: 0, deactivatedMeters: 0 });

  const [loading, setLoading] = useState(true);
  const [error, setError] = useState<string | null>(null);

  const search = searchParams.get("search") ?? "";
  const zoneFilter = searchParams.get("zoneId") ?? "all";
  const statusFilter = searchParams.get("status") ?? "all";
  const parsedPage = Number(searchParams.get("page"));
  const currentPage = Number.isInteger(parsedPage) && parsedPage > 0 ? parsedPage : 1;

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

  const [selectedMeter, setSelectedMeter] = useState<MeterTableRow | null>(
    null,
  );
  const [toggleTarget, setToggleTarget] = useState<MeterTableRow | null>(null);
  const [editingMeter, setEditingMeter] = useState<MeterTableRow | null>(null);
  const [meterForm, setMeterForm] = useState({ meterNumber: "", ownerUserId: "", zoneId: "", address: "", installedDate: "", tariffCategory: "", lastReading: "" });
  const [consumers, setConsumers] = useState<Array<{ userId: number; fullName: string }>>([]);
  const [saving, setSaving] = useState(false);
  const [writeErrors, setWriteErrors] = useState<Record<string, string>>({});
  const [statusSaving, setStatusSaving] = useState(false);
  const [refreshKey, setRefreshKey] = useState(0);
  const [selectedKeys, setSelectedKeys] = useState<string[]>([]);
  const [commandType, setCommandType] = useState<"PingMeter" | "RequestLatestReading">("PingMeter");
  const [commandRequestId, setCommandRequestId] = useState<number | null>(null);
  const [commandSummary, setCommandSummary] = useState<EnterpriseCommandSummary | null>(null);
  const [commandHistory, setCommandHistory] = useState<EnterpriseCommandBatch[]>([]);
  const [commandHistoryPage, setCommandHistoryPage] = useState(1);
  const [commandHistoryTotal, setCommandHistoryTotal] = useState(0);
  const [commandHistoryLoading, setCommandHistoryLoading] = useState(true);
  const [commandHistoryError, setCommandHistoryError] = useState<string | null>(null);
  const [commandResults, setCommandResults] = useState<EnterpriseMeterCommand[]>([]);
  const [commandResultsPage, setCommandResultsPage] = useState(1);
  const [commandResultsTotal, setCommandResultsTotal] = useState(0);
  const [commandResultsLoading, setCommandResultsLoading] = useState(false);
  const [commandResultsError, setCommandResultsError] = useState<string | null>(null);
  const [commandRefreshKey, setCommandRefreshKey] = useState(0);
  const [commandBusy, setCommandBusy] = useState(false);
  const commandSubmittingRef = useRef(false);
  const completedToastRequestRef = useRef<number | null>(null);

  const refreshCommandSummary = useCallback(async (requestId: number) => {
    const summary = await getEnterpriseCommandSummary(requestId);
    setCommandSummary(summary);
    const pendingCount = summary.pendingCount + summary.queuedCount + summary.processingCount;
    if (pendingCount === 0 && completedToastRequestRef.current !== requestId) {
      completedToastRequestRef.current = requestId;
      const message = t("enterprise.meters.commandExecutionToast", { succeeded: summary.succeededCount, failed: summary.failedCount });
      if (summary.failedCount === 0) toast.success(message);
      else toast.error(message);
    }
    return summary;
  }, [t]);

  const refreshCommandHistory = useCallback(async () => {
    setCommandHistoryError(null);
    try {
      const result = await getEnterpriseCommandHistory({ page: commandHistoryPage, pageSize: 10 });
      setCommandHistory(result.items);
      setCommandHistoryTotal(result.totalCount);
    } catch (err) {
      setCommandHistoryError(err instanceof Error ? err.message : "Unable to load command history.");
    } finally {
      setCommandHistoryLoading(false);
    }
  }, [commandHistoryPage]);

  const refreshCommandResults = useCallback(async (requestId: number, page = commandResultsPage) => {
    setCommandResultsError(null);
    try {
      const result = await getEnterpriseCommandResults(requestId, { page, pageSize: 10 });
      setCommandResults(result.items);
      setCommandResultsTotal(result.totalCount);
    } catch (err) {
      setCommandResultsError(err instanceof Error ? err.message : "Unable to load meter command results.");
    } finally {
      setCommandResultsLoading(false);
    }
  }, [commandResultsPage]);

  useEffect(() => { void Promise.resolve().then(refreshCommandHistory); }, [refreshCommandHistory, commandRefreshKey]);
  useEffect(() => {
    if (commandRequestId !== null) void Promise.resolve().then(() => {
      void refreshCommandSummary(commandRequestId).catch(() => undefined);
      void refreshCommandResults(commandRequestId, commandResultsPage);
    });
  }, [commandRequestId, commandResultsPage, commandRefreshKey, refreshCommandSummary, refreshCommandResults]);

  const reloadMeters = useCallback(() => setRefreshKey((key) => key + 1), []);
  useRealtimeInvalidation({ eventTypes: [RealtimeEventTypes.ReadingIngested, RealtimeEventTypes.CommandStatusChanged], onInvalidate: reloadMeters });
  useRealtimeInvalidation({ eventTypes: [RealtimeEventTypes.CommandStatusChanged], onInvalidate: () => setCommandRefreshKey((key) => key + 1) });

  useEffect(() => {
    if (!commandRequestId || (commandSummary && ["Completed", "CompletedWithErrors", "Failed"].includes(commandSummary.status))) return;
    const timer = window.setInterval(() => {
      void refreshCommandSummary(commandRequestId).catch(() => undefined);
      void refreshCommandResults(commandRequestId, commandResultsPage);
      void refreshCommandHistory();
    }, 5000);
    return () => window.clearInterval(timer);
  }, [commandRequestId, commandSummary, commandResultsPage, refreshCommandSummary, refreshCommandResults, refreshCommandHistory]);

  const submitCommand = async () => {
    const ids = selectedKeys.map(Number).filter(Number.isInteger);
    if (!ids.length || commandBusy || commandSubmittingRef.current) return;
    if (!window.confirm(t("enterprise.meters.confirmCommand", { count: ids.length }))) return;
    commandSubmittingRef.current = true;
    setCommandBusy(true);
    try {
      const response = await submitEnterpriseMeterCommand(commandType, ids);
      setCommandRequestId(response.requestId);
      setCommandResultsPage(1);
      setCommandHistoryPage(1);
      setCommandRefreshKey((key) => key + 1);
      completedToastRequestRef.current = null;
      toast.success(t("enterprise.meters.commandSubmitted"));
      setSelectedKeys([]);
      commandSubmittingRef.current = false;
      setCommandBusy(false);
      try { await refreshCommandSummary(response.requestId); }
      catch { toast.error(t("enterprise.meters.executionStatusError")); }
      return;
    } catch (err) {
      toast.error(err instanceof Error ? err.message : t("enterprise.meters.commandError"));
    } finally {
      commandSubmittingRef.current = false;
      setCommandBusy(false);
    }
  };

  useEffect(() => {
    const fetchData = async () => {
      try {
        setLoading(true);
        setError(null);

        const result = await getEnterpriseMetersData({
          page: currentPage,
          pageSize: PAGE_SIZE,
          search,
          status: statusFilter === "all" ? undefined : statusFilter,
          zoneId: zoneFilter === "all" ? undefined : Number(zoneFilter),
        });

        setMeters(result.meters);
        setZones(result.zones);
        setConsumption(result.consumption);
        setTotalRecords(result.totalCount);
        setOverview(result.overview);
      } catch (err) {
        console.error("Failed to fetch enterprise meter data:", err);
        setError(
          t("enterprise.meters.loadError"),
        );
      } finally {
        setLoading(false);
      }
    };

    fetchData();
  }, [currentPage, search, statusFilter, zoneFilter, refreshKey, t]);

  const openMeterEdit = async (meter: MeterTableRow) => {
    setEditingMeter(meter);
    setWriteErrors({});
    setMeterForm({ meterNumber: meter.meterNumber, ownerUserId: String(meter.ownerUserId), zoneId: String(meter.zoneId), address: meter.address ?? "", installedDate: meter.installedDate ?? "", tariffCategory: meter.tariffCategory ?? "", lastReading: String(meter.lastReading ?? "") });
    try { setConsumers((await getZoneConsumers(meter.zoneId)).data.items); }
    catch (err) { toast.error(err instanceof Error ? err.message : t("enterprise.meters.loadConsumersError")); }
  };

  const saveMeter = async (event: FormEvent<HTMLFormElement>) => {
    event.preventDefault(); if (!editingMeter) return;
    setSaving(true);
    try {
      await updateMeter(editingMeter.meterId, { meterNumber: meterForm.meterNumber.trim(), ownerUserId: Number(meterForm.ownerUserId), zoneId: Number(meterForm.zoneId), address: meterForm.address.trim() || undefined, installedDate: meterForm.installedDate || undefined, tariffCategory: meterForm.tariffCategory.trim() || undefined, lastReading: meterForm.lastReading === "" ? undefined : Number(meterForm.lastReading) });
      toast.success(t("enterprise.meters.updatedToast")); setEditingMeter(null); setRefreshKey((key) => key + 1);
    } catch (err) { if (isApiError(err)) setWriteErrors(Object.fromEntries(Object.entries(err.fieldErrors).map(([key, messages]) => [(key.split(".").at(-1) ?? key).toLowerCase(), messages[0] ?? t("common.checkValue")]))); toast.error(err instanceof Error ? err.message : t("enterprise.meters.updateError")); }
    finally { setSaving(false); }
  };

  const zoneOptions: MeterFilterOption[] = useMemo(
    () => [
      { value: "all", label: t("meters.allZones") },
      ...zones.map((zone) => ({
        value: String(zone.zoneId),
        label: zone.zoneName,
      })),
    ],
    [zones, t],
  );

  const meterRows: MeterTableRow[] = useMemo(() => {
    return meters.map((meter) => {
      return {
        meterId: meter.meterId,
        meterNumber: meter.meterNumber,
        ownerUserId: meter.ownerUserId,
        ownerName: meter.ownerName ?? t("enterprise.meters.unknownConsumer"),
        zoneId: meter.zoneId,
        zoneName: meter.zoneName ?? t("enterprise.alerts.zoneFallback", { id: meter.zoneId }),
        status: meter.status,
        lastReading: meter.lastReading ?? 0,
        tariffCategory: meter.tariffCategory,
        address: meter.address,
        installedDate: meter.installedDate,
        lastSynced: meter.lastSynced,
      };
    });
  }, [meters, t]);

  const zoneConsumptionChartData = useMemo(() => {
    return zones.map((zone) => {
      const zoneSeries = consumption.filter(
        (item) =>
          item.scope === "zone" &&
          item.timeRange === "Month" &&
          Number(item.zoneId ?? item.scopeId) === Number(zone.zoneId),
      );

      const totalKwh = zoneSeries.reduce(
        (sum, item) => sum + Number(item.currentKwh ?? 0),
        0,
      );

      return {
        zone: zone.zoneName,
        consumption: Number(totalKwh.toFixed(1)),
      };
    });
  }, [zones, consumption]);

  const activeMeters = overview.activeMeters;
  const deactivatedMeters = overview.deactivatedMeters;

  return (
    <div className="space-y-6">
      <PageHeader
        eyebrow={t("roles.enterprise.label")}
        title={t("pages.meterManagement")}
        subtitle={t("enterprise.meters.subtitle")}
      />

      {/* Summary Cards */}
      <div className="grid gap-4 sm:grid-cols-2 xl:grid-cols-3">
        <StatCard
          label={t("enterprise.dashboard.totalMeters")}
          value={formatLocalizedNumber(overview.totalMeters, undefined, i18n.language)}
          icon={Gauge}
          caption={t("enterprise.meters.totalMetersCaption")}
        />

        <StatCard
          label={t("zone.dashboard.activeMeters")}
          value={formatLocalizedNumber(activeMeters, undefined, i18n.language)}
          icon={Zap}
          caption={t("enterprise.meters.activeMetersCaption")}
        />

        <StatCard
          label={t("enterprise.meters.deactivatedMeters")}
          value={formatLocalizedNumber(deactivatedMeters, undefined, i18n.language)}
          icon={AlertTriangle}
          tone={deactivatedMeters > 0 ? "alert" : "default"}
          caption={t("enterprise.meters.deactivatedMetersCaption")}
        />
      </div>

      {/* Consumption by Zone Chart (§3.8) */}
      <ChartCard
        title={t("enterprise.dashboard.consumptionByZone")}
        description={t("enterprise.meters.consumptionByZoneDesc")}
      >
        <div className="h-[260px]">
          {zoneConsumptionChartData.length > 0 ? (
            <ResponsiveContainer width="100%" height="100%">
              <BarChart
                data={zoneConsumptionChartData}
                margin={{ top: 8, right: 8, left: -12, bottom: 0 }}
              >
                <CartesianGrid vertical={false} stroke="var(--chart-grid)" />
                <XAxis
                  dataKey="zone"
                  tickLine={false}
                  axisLine={false}
                  dy={8}
                  tick={{ fill: "var(--muted-foreground)", fontSize: 12 }}
                />
                <YAxis
                  tickLine={false}
                  axisLine={false}
                  width={52}
                  tick={{ fill: "var(--subtle-foreground)", fontSize: 11 }}
                />
                <Tooltip
                  cursor={{ fill: "var(--surface-hover)", opacity: 0.6 }}
                  content={({ active, payload, label }) => {
                    if (!active || !payload?.length) return null;
                    const value = Number(payload[0]?.value ?? 0);
                    return (
                      <ChartTooltipCard
                        title={String(label)}
                        rows={[
                          {
                            label: t("enterprise.meters.monthlyUsage"),
                            value: `${formatLocalizedNumber(value, undefined, i18n.language)} ${t("meters.unitKwh")}`,
                            color: "var(--chart-1)",
                          },
                        ]}
                      />
                    );
                  }}
                />
                <Bar
                  dataKey="consumption"
                  fill="var(--chart-1)"
                  radius={[4, 4, 1, 1]}
                  maxBarSize={36}
                />
              </BarChart>
            </ResponsiveContainer>
          ) : (
            <EmptyState
              title={t("enterprise.dashboard.noZoneDataTitle")}
              description={t("enterprise.meters.noZoneDataDesc")}
              className="h-full"
            />
          )}
        </div>
      </ChartCard>

      <section className="space-y-3" aria-labelledby="enterprise-meter-inventory-heading">
        <div>
          <h2 id="enterprise-meter-inventory-heading" className="text-base font-semibold text-foreground">{t("enterprise.meters.inventoryTitle")}</h2>
          <p className="mt-1 text-sm text-muted-foreground">{t("enterprise.meters.inventoryDescription")}</p>
        </div>
        <div className="flex flex-col gap-2.5 py-1 sm:flex-row sm:flex-wrap sm:items-end sm:justify-between">
          <div className="flex flex-col gap-2 sm:flex-row sm:items-center sm:gap-4">
            <div className="min-w-48 space-y-1"><Label htmlFor="enterprise-command-type">{t("enterprise.meters.commandType")}</Label><select id="enterprise-command-type" className="w-full rounded-lg border border-input bg-background px-3 py-2 text-sm text-foreground focus-visible:outline-none focus-visible:ring-1 focus-visible:ring-ring" value={commandType} onChange={(event) => setCommandType(event.target.value as typeof commandType)}><option value="PingMeter">{t("enterprise.meters.commandNames.ping")}</option><option value="RequestLatestReading">{t("enterprise.meters.commandNames.latestReading")}</option></select></div>
            <p className="text-sm font-medium tabular-nums text-muted-foreground sm:translate-y-3" aria-live="polite">{t("enterprise.meters.selectedCount", { count: selectedKeys.length })}</p>
          </div>
          <div className="flex flex-wrap items-center gap-2">
            {selectedKeys.length > 0 && <Button variant="outline" size="sm" onClick={() => setSelectedKeys([])}>{t("enterprise.meters.clearSelection")}</Button>}
            <PermissionButton permission="commands.bulk.submit" onClick={() => void submitCommand()} disabled={selectedKeys.length === 0 || commandBusy}>{commandBusy ? t("enterprise.meters.submittingCommand") : t("enterprise.meters.submitCommand")}</PermissionButton>
          </div>
        </div>
        {error && <div className="rounded-xl border border-destructive/25 bg-destructive-soft p-4 text-[13px] text-destructive" role="alert">{error}</div>}
        <MeterTable
        rows={meterRows}
        loading={loading}
        showZoneColumn
        zoneFilter={zoneFilter}
        onZoneFilterChange={(val) => {
          updateTableParams({ zoneId: val === "all" ? null : val, page: null });
        }}
        zoneOptions={zoneOptions}
        searchValue={search}
        onSearchChange={(val) => {
          updateTableParams({ search: val || null, page: null }, true);
        }}
        searchPlaceholder={t("enterprise.meters.searchPlaceholder")}
        statusFilter={statusFilter}
        onStatusFilterChange={(val) => {
          updateTableParams({ status: val === "all" ? null : val, page: null });
        }}
        currentPage={currentPage}
        pageSize={PAGE_SIZE}
        totalRecords={totalRecords}
        selectable
        selectedKeys={selectedKeys}
        onSelectionChange={setSelectedKeys}
        onPageChange={(page) => updateTableParams({ page: page > 1 ? String(page) : null })}
        onViewDetails={(meter) => setSelectedMeter(meter)}
        onEdit={(meter) => void openMeterEdit(meter)}
        onToggleStatus={(meter) => setToggleTarget(meter)}
        empty={
          <EmptyState
            icon={Gauge}
            title={t("enterprise.meters.emptyTitle")}
            description={t("enterprise.meters.emptyDesc")}
          />
        }
        />
      </section>

      <section className="space-y-3" aria-labelledby="enterprise-command-history-heading">
        <div className="flex flex-wrap items-center justify-between gap-2">
          <div><h2 id="enterprise-command-history-heading" className="text-base font-semibold">Meter command history</h2><p className="text-sm text-muted-foreground">Select a batch to review its execution and meter outcomes.</p></div>
          <Button variant="outline" size="sm" disabled={commandHistoryLoading} onClick={() => { setCommandHistoryLoading(true); setCommandRefreshKey((key) => key + 1); }}>Refresh history</Button>
        </div>
        {commandHistoryError && <div className="rounded-lg border border-destructive/30 p-3 text-sm text-destructive" role="alert">{commandHistoryError}</div>}
        <DataTable
          columns={[
            { key: "requestId", header: "Batch", cell: (row: EnterpriseCommandBatch) => `#${row.requestId}` },
            { key: "commandType", header: "Command", cell: (row: EnterpriseCommandBatch) => row.commandType === "PingMeter" ? "Ping meter" : "Request latest reading" },
            { key: "totalCount", header: "Meters", cell: (row: EnterpriseCommandBatch) => row.totalCount },
            { key: "status", header: "Status", cell: (row: EnterpriseCommandBatch) => <StatusBadge status={row.status} /> },
            { key: "createdAtUtc", header: "Submitted", cell: (row: EnterpriseCommandBatch) => formatLocalizedDateTime(row.createdAtUtc, undefined, i18n.language) },
            { key: "completedAtUtc", header: "Completed", cell: (row: EnterpriseCommandBatch) => row.completedAtUtc ? formatLocalizedDateTime(row.completedAtUtc, undefined, i18n.language) : "—" },
            { key: "open", header: "", cell: (row: EnterpriseCommandBatch) => <Button variant="outline" size="sm" onClick={() => { setCommandSummary(null); setCommandResults([]); setCommandResultsLoading(true); setCommandRequestId(row.requestId); setCommandResultsPage(1); }}>View details</Button> },
          ]}
          rows={commandHistory}
          getRowKey={(row) => String(row.requestId)}
          loading={commandHistoryLoading}
          currentPage={commandHistoryPage}
          pageSize={10}
          totalRecords={commandHistoryTotal}
          onPageChange={(page) => { setCommandHistoryLoading(true); setCommandHistoryPage(page); }}
          showPagination
          empty={<EmptyState title="No meter commands yet" description="Submitted bulk commands will appear here." />}
        />
      </section>

      <Modal
        open={commandRequestId !== null}
        onOpenChange={(open) => { if (!open) { setCommandRequestId(null); setCommandSummary(null); setCommandResults([]); } }}
        title={`Batch #${commandRequestId ?? ""} details`}
        description="Execution summary and individual meter command results."
        size="xl"
      >
        {commandSummary && (() => {
          const pendingCount = commandSummary.pendingCount + commandSummary.queuedCount + commandSummary.processingCount;
          const isFinished = pendingCount === 0;
          const completedCount = commandSummary.succeededCount + commandSummary.failedCount;
          const progress = commandSummary.totalCount > 0 ? Math.round((completedCount / commandSummary.totalCount) * 100) : 0;
          const statusTone = pendingCount > 0 ? "warning" : commandSummary.failedCount > 0 ? "danger" : "success";
          return <div className="rounded-lg bg-muted/50 px-3 py-2.5" role="status" aria-live="polite">
            <div className="flex flex-wrap items-center gap-2"><span className="text-sm font-medium text-foreground">{t(`enterprise.meters.commandNames.${commandSummary.commandType === "PingMeter" ? "ping" : "latestReading"}`)}</span><StatusBadge status={commandSummary.status} tone={statusTone} dot={pendingCount > 0} /><span className="text-xs text-muted-foreground">{isFinished ? t("enterprise.meters.executionComplete") : t("enterprise.meters.executionInProgress")}</span></div>
            {!isFinished && <progress className="mt-2 h-1.5 w-full overflow-hidden rounded-full accent-primary" value={progress} max={100} aria-label={t("enterprise.meters.executionProgress", { progress })} />}
            <div className="mt-2 flex flex-wrap gap-x-4 gap-y-1 text-xs"><span className="font-medium text-success">{t("enterprise.meters.succeededCount", { count: commandSummary.succeededCount })}</span><span className="font-medium text-destructive">{t("enterprise.meters.failedCount", { count: commandSummary.failedCount })}</span><span className="font-medium text-muted-foreground">{t("enterprise.meters.pendingCount", { count: pendingCount })}</span></div>
          </div>;
        })()}
        {commandResultsError && <div className="rounded-lg border border-destructive/30 p-3 text-sm text-destructive" role="alert">{commandResultsError}</div>}
        <DataTable
          columns={[
            { key: "meterNumber", header: "Meter", cell: (row: EnterpriseMeterCommand) => <span className="font-medium">{row.meterNumber}</span> },
            { key: "status", header: "Status", cell: (row: EnterpriseMeterCommand) => <StatusBadge status={row.status} /> },
            { key: "resultSummary", header: "Outcome", cell: (row: EnterpriseMeterCommand) => <span title={row.resultPayloadJson ?? undefined}>{row.resultSummary ?? "—"}</span> },
            { key: "errorMessage", header: "Error", cell: (row: EnterpriseMeterCommand) => row.errorMessage ?? "—" },
            { key: "attemptCount", header: "Attempts", cell: (row: EnterpriseMeterCommand) => row.attemptCount },
            { key: "completedAtUtc", header: "Completed", cell: (row: EnterpriseMeterCommand) => row.completedAtUtc ? formatLocalizedDateTime(row.completedAtUtc, undefined, i18n.language) : "—" },
          ]}
          rows={commandResults}
          getRowKey={(row) => String(row.commandId)}
          loading={commandResultsLoading}
          currentPage={commandResultsPage}
          pageSize={10}
          totalRecords={commandResultsTotal}
          onPageChange={(page) => { setCommandResultsLoading(true); setCommandResultsPage(page); }}
          showPagination
          empty={<EmptyState title="No meter results" description="This command batch has no individual results yet." />}
        />
      </Modal>

      {/* Meter Details Modal */}
      <Modal open={Boolean(editingMeter)} onOpenChange={(open) => { if (!open) setEditingMeter(null); }} title={t("zone.modals.editMeter")} description={t("enterprise.meters.editModalDesc")} size="md">
        {editingMeter && <form className="space-y-4" onSubmit={(event) => void saveMeter(event)}>
          <div className="space-y-1.5"><Label htmlFor="meter-number">{t("enterprise.meters.meterNumber")}</Label><Input id="meter-number" required maxLength={50} value={meterForm.meterNumber} onChange={(e) => setMeterForm({ ...meterForm, meterNumber: e.target.value })} />{writeErrors.meternumber && <p className="text-xs text-destructive">{writeErrors.meternumber}</p>}</div>
          <div className="space-y-1.5"><Label htmlFor="meter-zone">{t("common.zone")}</Label><select id="meter-zone" className="w-full rounded-lg border border-border bg-background px-3 py-2 text-sm" value={meterForm.zoneId} onChange={async (e) => { const zoneId=e.target.value; setMeterForm({ ...meterForm, zoneId, ownerUserId: "" }); try { setConsumers((await getZoneConsumers(Number(zoneId))).data.items); } catch (err) { toast.error(err instanceof Error ? err.message : t("enterprise.meters.loadConsumersError")); } }} required>{zones.map((zone) => <option key={zone.zoneId} value={zone.zoneId}>{zone.zoneName}</option>)}</select></div>
          <div className="space-y-1.5"><Label htmlFor="meter-owner">{t("enterprise.meters.activeConsumer")}</Label><select id="meter-owner" className="w-full rounded-lg border border-border bg-background px-3 py-2 text-sm" value={meterForm.ownerUserId} onChange={(e) => setMeterForm({ ...meterForm, ownerUserId: e.target.value })} required><option value="">{t("enterprise.meters.selectConsumer")}</option>{consumers.map((consumer) => <option key={consumer.userId} value={consumer.userId}>{consumer.fullName}</option>)}</select>{writeErrors.owneruserid && <p className="text-xs text-destructive">{writeErrors.owneruserid}</p>}</div>
          <div className="space-y-1.5"><Label htmlFor="meter-address">{t("enterprise.meters.address")}</Label><Input id="meter-address" maxLength={300} value={meterForm.address} onChange={(e) => setMeterForm({ ...meterForm, address: e.target.value })} /></div>
          <div className="grid grid-cols-2 gap-3"><div className="space-y-1.5"><Label htmlFor="meter-installed">{t("zone.meterDetails.installedDate")}</Label><Input id="meter-installed" type="date" value={meterForm.installedDate} onChange={(e) => setMeterForm({ ...meterForm, installedDate: e.target.value })} /></div><div className="space-y-1.5"><Label htmlFor="meter-tariff">{t("zone.meterDetails.tariffCategory")}</Label><Input id="meter-tariff" maxLength={50} value={meterForm.tariffCategory} onChange={(e) => setMeterForm({ ...meterForm, tariffCategory: e.target.value })} /></div></div>
          <div className="space-y-1.5"><Label htmlFor="meter-reading">{t("zone.modals.lastReadingKwh")}</Label><Input id="meter-reading" type="number" min="0" step="0.01" value={meterForm.lastReading} onChange={(e) => setMeterForm({ ...meterForm, lastReading: e.target.value })} /></div>
          <div className="flex justify-end gap-2"><Button type="button" variant="outline" onClick={() => setEditingMeter(null)}>{t("common.cancel")}</Button><Button type="submit" disabled={saving}>{saving ? t("common.saving") : t("common.saveChanges")}</Button></div>
        </form>}
      </Modal>

      <Modal
        open={Boolean(selectedMeter)}
        onOpenChange={(open) => {
          if (!open) setSelectedMeter(null);
        }}
        title={selectedMeter?.meterNumber ?? t("zone.meterDetails.title")}
        description={selectedMeter?.zoneName}
        size="md"
      >
        {selectedMeter && (
          <div className="space-y-3 text-[13px]">
            <div className="flex justify-between gap-4">
              <span className="text-muted-foreground">{t("meters.owner")}</span>
              <span className="font-medium text-foreground">
                {selectedMeter.ownerName}
              </span>
            </div>
            <div className="flex justify-between gap-4">
              <span className="text-muted-foreground">{t("common.zone")}</span>
              <span className="font-medium text-foreground">
                {selectedMeter.zoneName}
              </span>
            </div>
            <div className="flex justify-between gap-4">
              <span className="text-muted-foreground">{t("enterprise.meters.address")}</span>
              <span className="text-right font-medium text-foreground">
                {selectedMeter.address ?? "—"}
              </span>
            </div>
            <div className="flex justify-between gap-4">
              <span className="text-muted-foreground">{t("zone.meterDetails.tariffCategory")}</span>
              <span className="font-medium text-foreground">
                {selectedMeter.tariffCategory ?? "—"}
              </span>
            </div>
            <div className="flex justify-between gap-4">
              <span className="text-muted-foreground">{t("meters.lastReading")}</span>
              <span className="num font-medium text-foreground">
                {formatLocalizedNumber(selectedMeter.lastReading, undefined, i18n.language)} {t("meters.unitKwh")}
              </span>
            </div>
            <div className="flex justify-between gap-4">
              <span className="text-muted-foreground">{t("common.status")}</span>
              <StatusBadge status={selectedMeter.status} />
            </div>
          </div>
        )}
      </Modal>

      {/* Activate / Deactivate ConfirmDialog */}
      <ConfirmDialog
        open={Boolean(toggleTarget)}
        onOpenChange={(open) => {
          if (!open) setToggleTarget(null);
        }}
        title={
          toggleTarget?.status === "Active"
            ? t("zone.meters.deactivateConfirmTitle", { meterNumber: toggleTarget.meterNumber })
            : t("zone.meters.activateConfirmTitle", { meterNumber: toggleTarget?.meterNumber ?? "" })
        }
        description={t("enterprise.meters.toggleStatusConfirmDesc")}
        confirmText={
          toggleTarget?.status === "Active" ? t("common.deactivate") : t("common.activate")
        }
        variant={toggleTarget?.status === "Active" ? "destructive" : "default"}
        loading={statusSaving}
        onConfirm={() => { if (!toggleTarget) return; setStatusSaving(true); void updateMeterStatus(toggleTarget.meterId, toggleTarget.status === "Active" ? "Deactivated" : "Active").then(() => { toast.success(t("enterprise.meters.statusUpdatedToast")); setRefreshKey((key) => key + 1); }).catch((err: unknown) => toast.error(err instanceof Error ? err.message : t("zone.meters.toggleStatusError"))).finally(() => { setStatusSaving(false); setToggleTarget(null); }); }}
      />
    </div>
  );
}
