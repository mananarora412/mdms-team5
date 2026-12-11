import { useCallback, useEffect, useMemo, useRef, useState, type FormEvent } from "react";
import { useTranslation } from "react-i18next";
import { Download, FileBarChart, FileSpreadsheet, Gauge, RefreshCw, Zap } from "lucide-react";
import { useSearchParams } from "react-router-dom";
import {
  Button,
  ChartCard,
  DataTable,
  EmptyState,
  Input,
  Label,
  PageHeader,
  Select,
  SelectContent,
  SelectItem,
  SelectTrigger,
  SelectValue,
  Skeleton,
  StatCard,
  toast,
  type Column,
} from "../../../shared/components";
import { PermissionButton } from "../../../shared/components/PermissionButton";
import { formatLocalizedDateTime, formatLocalizedNumber, translateStatusLabel } from "../../../shared/i18n/format";
import { formatChartDateRange, formatGranularityLabel } from "../../../shared/utils/chartContext";
import { useZone } from "../context/zoneContext";
import { useRealtimeInvalidation } from "../../../shared/realtime/useRealtimeInvalidation";
import { RealtimeEventTypes } from "../../../shared/types/realtime";
import { ZoneMeterLifecycleChart } from "../components/ZoneMeterLifecycleChart";
import { ZoneUsageTrendChart } from "../components/ZoneUsageTrendChart";
import {
  exportMeterUsageReport,
  exportZoneUsageReport,
  getZoneMeterLifecycle,
  getZoneReportBounds,
  getZoneReportData,
} from "../services/zoneReportsService";
import type {
  MeterLifecycleAnalytics,
  ReportExportFormat,
  ZoneReportBounds,
  ZoneReportData,
  ZoneReportMeterSummary,
} from "../types/reports";

const PAGE_SIZE = 10;
function getPreviousRange(from: string, to: string): { from: string; to: string } | null {
  const start = new Date(`${from}T00:00:00Z`);
  const end = new Date(`${to}T00:00:00Z`);
  if (Number.isNaN(start.getTime()) || Number.isNaN(end.getTime()) || end < start) return null;
  const spanDays = Math.round((end.getTime() - start.getTime()) / 86_400_000) + 1;
  const previousTo = new Date(start.getTime() - 86_400_000);
  const previousFrom = new Date(previousTo.getTime() - (spanDays - 1) * 86_400_000);
  return { from: previousFrom.toISOString().slice(0, 10), to: previousTo.toISOString().slice(0, 10) };
}
const VALID_SORTS = new Set([
  "meterNumber",
  "ownerName",
  "status",
  "tariffCategory",
  "totalConsumptionKwh",
  "averageDailyKwh",
  "readingCount",
  "lastReadingAt",
]);

function validPage(value: string | null): number {
  const parsed = Number(value);
  return Number.isInteger(parsed) && parsed > 0 ? parsed : 1;
}

export default function ZoneReportsPage() {
  const { t, i18n } = useTranslation();
  const { zoneId, zone, isLoading: isZoneLoading, error: zoneError, refresh } = useZone();
  const [searchParams, setSearchParams] = useSearchParams();
  const searchParamsRef = useRef(searchParams);
  const [bounds, setBounds] = useState<ZoneReportBounds | null>(null);
  const [settledBoundsKey, setSettledBoundsKey] = useState<string | null>(null);
  const [boundsError, setBoundsError] = useState<string | null>(null);
  const [data, setData] = useState<ZoneReportData | null>(null);
  const [settledReportKey, setSettledReportKey] = useState<string | null>(null);
  const [reportError, setReportError] = useState<string | null>(null);
  const [startInput, setStartInput] = useState("");
  const [endInput, setEndInput] = useState("");
  const [meterInput, setMeterInput] = useState("all");
  const [filterError, setFilterError] = useState<string | null>(null);
  const [reloadTick, setReloadTick] = useState(0);
  const refreshReportData = useCallback(() => {
    setReloadTick((tick) => tick + 1);
  }, []);
  const [lifecycleData, setLifecycleData] = useState<MeterLifecycleAnalytics | null>(null);
  const [settledLifecycleKey, setSettledLifecycleKey] = useState<string | null>(null);
  const [lifecycleError, setLifecycleError] = useState<string | null>(null);
  const [exportingKey, setExportingKey] = useState<string | null>(null);

  const from = searchParams.get("from") ?? "";
  const to = searchParams.get("to") ?? "";
  const meterIdParam = searchParams.get("meterId") ?? "all";
  const meterId = meterIdParam === "all" ? "all" : Number(meterIdParam);
  const yearParam = searchParams.get("year");
  const parsedYear = yearParam ? Number(yearParam) : NaN;
  const selectedYear =
    Number.isInteger(parsedYear) && parsedYear >= 2000 && parsedYear <= 2100
      ? parsedYear
      : null;
  const page = validPage(searchParams.get("page"));
  const search = searchParams.get("search") ?? "";
  const sortParam = searchParams.get("sortBy");
  const sortDirParam = searchParams.get("sortDir");
  const sortColumn = sortParam && VALID_SORTS.has(sortParam) ? sortParam : null;
  const sortDirection =
    sortColumn && (sortDirParam === "asc" || sortDirParam === "desc")
      ? sortDirParam
      : null;
  const boundsKey = `${zoneId}:${reloadTick}`;
  const reportKey = `${zoneId}:${from}:${to}:${meterIdParam}:${page}:${search}:${sortColumn}:${sortDirection}:${reloadTick}`;
  const lifecycleKey = `${zoneId}:${selectedYear ?? "latest"}:${reloadTick}`;
  const boundsLoading = Boolean(zoneId) && settledBoundsKey !== boundsKey;
  const loading = Boolean(zoneId) && Boolean(from && to) && settledReportKey !== reportKey;
  const lifecycleLoading = Boolean(zoneId) && settledLifecycleKey !== lifecycleKey;

  useRealtimeInvalidation({
    eventTypes: [RealtimeEventTypes.ReadingIngested, RealtimeEventTypes.BillGenerated, RealtimeEventTypes.BillOverdue],
    onInvalidate: refreshReportData,
    enabled: Boolean(zoneId),
    pollIntervalMs: 30000,
  });

  useEffect(() => {
    searchParamsRef.current = searchParams;
  }, [searchParams]);

  const updateParams = useCallback((updates: Record<string, string | null>, replace = false) => {
    const next = new URLSearchParams(searchParams);
    for (const [key, value] of Object.entries(updates)) {
      if (value) next.set(key, value);
      else next.delete(key);
    }
    if (next.toString() !== searchParams.toString()) setSearchParams(next, { replace });
  }, [searchParams, setSearchParams]);

  useEffect(() => {
    if (!zoneId) return;
    let active = true;
    getZoneReportBounds(zoneId)
      .then((result) => {
        if (!active) return;
        setBounds(result);
        setBoundsError(null);
        const currentParams = searchParamsRef.current;
        setStartInput(currentParams.get("from") || result.defaultStartDate);
        setEndInput(currentParams.get("to") || result.defaultEndDate);
        setMeterInput(currentParams.get("meterId") || "all");
        if (!currentParams.get("from") || !currentParams.get("to")) {
          const nextParams = new URLSearchParams(currentParams);
          if (!currentParams.get("from")) nextParams.set("from", result.defaultStartDate);
          if (!currentParams.get("to")) nextParams.set("to", result.defaultEndDate);
          setSearchParams(nextParams, { replace: true });
        }
      })
      .catch((error: unknown) => {
        if (!active) return;
        setBoundsError(error instanceof Error ? error.message : t("zone.reports.boundsError"));
      })
      .finally(() => {
        if (active) setSettledBoundsKey(boundsKey);
      });
    return () => { active = false; };
  }, [zoneId, reloadTick, boundsKey, setSearchParams]);

  useEffect(() => {
    if (!zoneId || !from || !to || meterId !== "all" && (!Number.isInteger(meterId) || meterId <= 0)) return;
    let active = true;
    getZoneReportData({
      zoneId,
      startDate: from,
      endDate: to,
      meterId,
      page,
      pageSize: PAGE_SIZE,
      search,
      sortColumn,
      sortDirection,
    })
      .then((result) => {
        if (!active) return;
        setData(result);
        setReportError(null);
      })
      .catch((error: unknown) => {
        if (!active) return;
        setData(null);
        setReportError(error instanceof Error ? error.message : t("zone.reports.reportError"));
      })
      .finally(() => { if (active) setSettledReportKey(reportKey); });
    return () => { active = false; };
  }, [zoneId, from, to, meterId, page, search, sortColumn, sortDirection, reloadTick, reportKey]);

  useEffect(() => {
    if (!zoneId) return;
    let active = true;
    getZoneMeterLifecycle(zoneId, selectedYear ?? undefined)
      .then((result) => {
        if (!active) return;
        setLifecycleData(result);
        setLifecycleError(null);
      })
      .catch((error: unknown) => {
        if (!active) return;
        setLifecycleData(null);
        setLifecycleError(
          error instanceof Error
            ? error.message
            : t("zone.reports.lifecycleError"),
        );
      })
      .finally(() => {
        if (active) setSettledLifecycleKey(lifecycleKey);
      });
    return () => {
      active = false;
    };
  }, [zoneId, selectedYear, reloadTick, lifecycleKey]);

  const validateRange = (start: string, end: string) => {
    if (!start || !end) return t("zone.reports.datesRequired");
    if (start > end) return t("zone.reports.startBeforeEnd");
    return null;
  };

  const handleZoneExport = async (format: ReportExportFormat) => {
    if (!zoneId || !from || !to) return;
    const key = `zone-${format}`;
    setExportingKey(key);
    try {
      await exportZoneUsageReport({
        zoneId,
        startDate: from,
        endDate: to,
        meterId,
        search,
        sortColumn,
        sortDirection,
        format,
      });
      toast.success(t("zone.reports.zoneExportSuccess", { format: format.toUpperCase() }));
    } catch (error: unknown) {
      toast.error(
        error instanceof Error
          ? error.message
          : t("zone.reports.zoneExportError", { format: format.toUpperCase() }),
      );
    } finally {
      setExportingKey(null);
    }
  };

  const handleMeterExport = async (format: ReportExportFormat) => {
    if (meterId === "all" || !Number.isInteger(meterId) || meterId <= 0) return;
    const key = `meter-${format}`;
    setExportingKey(key);
    try {
      await exportMeterUsageReport({
        meterId,
        startDate: from || undefined,
        endDate: to || undefined,
        format,
      });
      toast.success(t("zone.reports.meterExportSuccess", { format: format.toUpperCase() }));
    } catch (error: unknown) {
      toast.error(
        error instanceof Error
          ? error.message
          : t("zone.reports.meterExportError", { format: format.toUpperCase() }),
      );
    } finally {
      setExportingKey(null);
    }
  };

  const applyFilterValues = useCallback((nextStart: string, nextEnd: string, nextMeter: string) => {
    const validation = validateRange(nextStart, nextEnd);
    setFilterError(validation);
    if (validation) return;
    updateParams({ from: nextStart, to: nextEnd, meterId: nextMeter === "all" ? null : nextMeter, page: null });
  }, [updateParams, validateRange]);

  const submitFilters = (event: FormEvent) => {
    event.preventDefault();
    applyFilterValues(startInput, endInput, meterInput);
  };

  const columns = useMemo<Column<ZoneReportMeterSummary>[]>(() => [
    { key: "meterNumber", header: t("endUser.meterData.meter"), sortable: true, cell: (row) => <span className="num font-medium">{row.meterNumber}</span> },
    { key: "ownerName", header: t("zone.reports.customer"), sortable: true, cell: (row) => row.ownerName },
    { key: "status", header: t("common.status"), sortable: true, cell: (row) => translateStatusLabel(row.status, t) },
    { key: "tariffCategory", header: t("zone.reports.tariff"), sortable: true, cell: (row) => row.tariffCategory ?? "—" },
    { key: "totalConsumptionKwh", header: t("endUser.billDetails.consumption"), sortable: true, align: "right", cell: (row) => <span className="num font-semibold">{formatLocalizedNumber(row.totalConsumptionKwh, { maximumFractionDigits: 2 }, i18n.language)} {t("meters.unitKwh")}</span> },
    { key: "averageDailyKwh", header: t("zone.reports.dailyAverage"), sortable: true, align: "right", hideBelow: "md", cell: (row) => <span className="num">{formatLocalizedNumber(row.averageDailyKwh, { maximumFractionDigits: 2 }, i18n.language)} {t("meters.unitKwh")}</span> },
    { key: "readingCount", header: t("zone.reports.readings"), sortable: true, align: "right", hideBelow: "sm", cell: (row) => <span className="num">{formatLocalizedNumber(row.readingCount, undefined, i18n.language)}</span> },
    { key: "lastReadingAt", header: t("zone.reports.latestReading"), sortable: true, hideBelow: "lg", cell: (row) => row.lastReadingAt ? formatLocalizedDateTime(row.lastReadingAt, undefined, i18n.language) : "—" },
  ], [t, i18n.language]);

  const selectedMeter = bounds?.meters.find((meter) => meter.meterId === Number(meterIdParam));
  const reportFrom = data?.from ?? from;
  const reportTo = data?.to ?? to;
  const previousRange = getPreviousRange(reportFrom, reportTo);
  const currentPeriodLabel = formatChartDateRange(reportFrom, reportTo, i18n.language);
  const previousPeriodLabel = previousRange
    ? formatChartDateRange(previousRange.from, previousRange.to, i18n.language)
    : null;
  const combinedError = zoneError ?? boundsError ?? reportError;
  const isBusy = isZoneLoading || boundsLoading || loading;
  const canExportZone = Boolean(zoneId && from && to && !isBusy && !combinedError);
  const hasSelectedMeter = typeof meterId === "number" && Number.isInteger(meterId) && meterId > 0;

  return (
    <div className="space-y-6">
      <PageHeader
        eyebrow={zone ? t("zone.dashboard.zoneEyebrow", { zone: zone.zoneName, pincode: zone.pincode }) : t("roles.zone-admin.subtitle")}
        title={t("pages.reportsAnalytics")}
        subtitle={t("zone.reports.subtitle")}
        actions={
          <div className="flex flex-wrap items-center gap-2">
            <PermissionButton permission="reports.export"
              variant="outline"
              size="sm"
              disabled={!canExportZone || exportingKey !== null}
              onClick={() => handleZoneExport("csv")}
            >
              <FileSpreadsheet className="mr-1.5 size-3.5" />
              {exportingKey === "zone-csv" ? t("zone.reports.exportingCsv") : t("zone.reports.exportCsv")}
            </PermissionButton>
            <PermissionButton permission="reports.export"
              size="sm"
              disabled={!canExportZone || exportingKey !== null}
              onClick={() => handleZoneExport("pdf")}
            >
              <Download className="mr-1.5 size-3.5" />
              {exportingKey === "zone-pdf" ? t("zone.reports.exportingPdf") : t("zone.reports.exportPdf")}
            </PermissionButton>
            {hasSelectedMeter && (
              <>
                <PermissionButton permission="reports.export"
                  variant="outline"
                  size="sm"
                  disabled={!from || !to || exportingKey !== null}
                  onClick={() => handleMeterExport("csv")}
                >
                  <Download className="mr-1.5 size-3.5" />
                  {exportingKey === "meter-csv" ? t("zone.reports.meterCsvLoading") : t("zone.reports.meterCsv")}
                </PermissionButton>
                <PermissionButton permission="reports.export"
                  variant="outline"
                  size="sm"
                  disabled={!from || !to || exportingKey !== null}
                  onClick={() => handleMeterExport("pdf")}
                >
                  <Download className="mr-1.5 size-3.5" />
                  {exportingKey === "meter-pdf" ? t("zone.reports.meterPdfLoading") : t("zone.reports.meterPdf")}
                </PermissionButton>
              </>
            )}
          </div>
        }
      />

      {combinedError && <div className="panel flex flex-wrap items-center justify-between gap-4 border-destructive/30 bg-destructive-soft/40 p-4">
        <div><p className="text-sm font-medium">{t("zone.reports.unableToLoad")}</p><p className="mt-0.5 text-xs text-muted-foreground">{combinedError}</p></div>
        <Button variant="outline" size="sm" onClick={() => { refresh(); setReloadTick((tick) => tick + 1); }}><RefreshCw className="mr-1.5 size-3.5" />{t("common.retry")}</Button>
      </div>}

      <form onSubmit={submitFilters} noValidate className="panel p-4 sm:p-5">
        <div className="grid grid-cols-1 gap-4 sm:grid-cols-2 lg:grid-cols-3 lg:items-end">
          <div className="flex flex-col gap-1.5">
            <Label htmlFor="report-start-date">{t("zone.reports.startDate")}</Label>
            <Input
              id="report-start-date"
              type="date"
              value={startInput}
              onChange={(event) => {
                const nextStart = event.target.value;
                setStartInput(nextStart);
                applyFilterValues(nextStart, endInput, meterInput);
              }}
              disabled={boundsLoading}
              error={Boolean(filterError)}
            />
          </div>
          <div className="flex flex-col gap-1.5">
            <Label htmlFor="report-end-date">{t("zone.reports.endDate")}</Label>
            <Input
              id="report-end-date"
              type="date"
              value={endInput}
              onChange={(event) => {
                const nextEnd = event.target.value;
                setEndInput(nextEnd);
                applyFilterValues(startInput, nextEnd, meterInput);
              }}
              disabled={boundsLoading}
              error={Boolean(filterError)}
            />
          </div>
          <div className="flex flex-col gap-1.5">
            <Label htmlFor="report-meter">{t("zone.reports.meterScope")}</Label>
            <Select
              value={meterInput}
              onValueChange={(value) => {
                setMeterInput(value);
                applyFilterValues(startInput, endInput, value);
              }}
              disabled={boundsLoading}
            >
              <SelectTrigger id="report-meter"><SelectValue placeholder={t("zone.reports.allZoneMeters")} /></SelectTrigger>
              <SelectContent>
                <SelectItem value="all">{t("zone.reports.allZoneMeters")}</SelectItem>
                {(bounds?.meters ?? []).map((meter) => <SelectItem key={meter.meterId} value={String(meter.meterId)}>{meter.meterNumber} · {meter.tariffCategory}</SelectItem>)}
              </SelectContent>
            </Select>
          </div>
        </div>
        {filterError && <p className="mt-3 text-xs text-destructive">{filterError}</p>}
      </form>

      {isBusy ? (
        <div className="grid grid-cols-1 gap-4 sm:grid-cols-2 lg:grid-cols-4">
          <Skeleton className="h-[112px] rounded-2xl" />
          <Skeleton className="h-[112px] rounded-2xl" />
          <Skeleton className="h-[112px] rounded-2xl" />
          <Skeleton className="h-[112px] rounded-2xl" />
        </div>
      ) : data ? (
        <div className="grid grid-cols-1 gap-4 sm:grid-cols-2 lg:grid-cols-4">
          <StatCard
            label={t("endUser.billDetails.totalConsumption")}
            value={formatLocalizedNumber(data.totalConsumptionKwh, { maximumFractionDigits: 2 }, i18n.language)}
            unit={data.unit}
            icon={Zap}
            caption={t("zone.reports.dateRangeCaption", { from: data.from, to: data.to })}
          />
          <StatCard
            label={t("zone.reports.averageDailyUsage")}
            value={formatLocalizedNumber(data.averageDailyConsumptionKwh, { maximumFractionDigits: 2 }, i18n.language)}
            unit={`${data.unit}/${t("common.day").toLowerCase()}`}
            icon={FileBarChart}
            caption={selectedMeter?.meterNumber ?? t("zone.reports.zoneAggregate", { zone: zone?.zoneName ?? t("common.zone") })}
          />
          <StatCard
            label={t("zone.dashboard.activeMeters")}
            value={formatLocalizedNumber(data.activeMeterCount, undefined, i18n.language)}
            icon={Gauge}
            caption={t("zone.reports.metersInReport", { count: data.meterCount })}
          />
          <StatCard
            label={t("zone.reports.readingsIncluded")}
            value={formatLocalizedNumber(data.readingCount, undefined, i18n.language)}
            icon={FileBarChart}
            caption={t("zone.reports.meterSummaryRows", { count: data.totalCount })}
          />
        </div>
      ) : null}

      <div className="grid grid-cols-1 gap-6 xl:grid-cols-2">
        <ChartCard
          title={t("zone.reports.energyUsageTrend")}
          description={[
            selectedMeter?.meterNumber ?? t("zone.reports.allMetersInZone", { zone: zone?.zoneName ?? t("zone.reports.currentZone") }),
            `${formatGranularityLabel("daily")} (${data?.unit ?? t("meters.unitKwh")})`,
          ].filter(Boolean).join(" · ")}
          footer={data && <div className="flex flex-wrap items-center justify-between gap-2 text-xs text-muted-foreground"><span>{t("zone.reports.securedSource", { count: data.readingCount })}</span><span className="num font-medium text-foreground">{t("common.total")}: {formatLocalizedNumber(data.totalConsumptionKwh, { minimumFractionDigits: 2, maximumFractionDigits: 2 }, i18n.language)} {data.unit}</span></div>}
        >
          {isBusy ? <Skeleton className="h-[300px] w-full rounded-xl" /> : <ZoneUsageTrendChart
            data={data?.buckets ?? []}
            granularity="daily"
            currentLabel={currentPeriodLabel ? `${t("common.current")} (${currentPeriodLabel})` : undefined}
            previousLabel={previousPeriodLabel ? `${t("common.previous")} (${previousPeriodLabel})` : undefined}
          />}
        </ChartCard>

        <ZoneMeterLifecycleChart
          analytics={lifecycleData}
          selectedYear={selectedYear}
          loading={lifecycleLoading}
          error={lifecycleError}
          onYearChange={(year) => updateParams({ year: String(year) })}
          onRetry={() => setReloadTick((tick) => tick + 1)}
        />
      </div>

      <section className="space-y-3" aria-label={t("zone.reports.summaryTitle")}>
        <div><h2 className="text-sm font-semibold text-foreground">{t("zone.reports.summaryTitle")}</h2><p className="text-xs text-muted-foreground">{t("zone.reports.summaryDesc")}</p></div>
        <DataTable<ZoneReportMeterSummary>
          columns={columns}
          rows={data?.meterSummaries ?? []}
          getRowKey={(row) => String(row.meterId)}
          loading={isBusy}
          loadingRowCount={PAGE_SIZE}
          currentPage={page}
          pageSize={PAGE_SIZE}
          totalRecords={data?.totalCount ?? 0}
          onPageChange={(nextPage) => updateParams({ page: nextPage > 1 ? String(nextPage) : null })}
          sortColumn={sortColumn}
          sortDirection={sortDirection}
          onSortChange={(column, direction) => updateParams({ sortBy: direction ? column : null, sortDir: direction, page: null })}
          searchValue={search}
          onSearchChange={(value) => updateParams({ search: value || null, page: null }, true)}
          searchPlaceholder={t("zone.reports.searchPlaceholder")}
          footer={data && <div className="flex justify-between border-t border-border bg-surface px-5 py-2.5 text-xs"><span className="text-muted-foreground">{t("zone.reports.activeOfMeters", { active: data.activeMeterCount, total: data.meterCount })}</span><span className="num font-semibold">{formatLocalizedNumber(data.averageDailyConsumptionKwh, { maximumFractionDigits: 2 }, i18n.language)} {t("zone.reports.kwhDailyAverage")}</span></div>}
          empty={<EmptyState icon={FileBarChart} title={t("zone.reports.emptyTitle")} description={t("zone.reports.emptyDesc")} />}
        />
      </section>
    </div>
  );
}
