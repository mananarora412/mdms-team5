import { useCallback, useEffect, useMemo, useRef, useState, type FormEvent } from "react";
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
import { useZone } from "../context/zoneContext";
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
const DEFAULT_SORT = "totalConsumptionKwh";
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
  const sortColumn = sortParam && VALID_SORTS.has(sortParam) ? sortParam : DEFAULT_SORT;
  const sortDirection = searchParams.get("sortDir") === "asc" ? "asc" : "desc";
  const boundsKey = `${zoneId}:${reloadTick}`;
  const reportKey = `${zoneId}:${from}:${to}:${meterIdParam}:${page}:${search}:${sortColumn}:${sortDirection}:${reloadTick}`;
  const lifecycleKey = `${zoneId}:${selectedYear ?? "latest"}:${reloadTick}`;
  const boundsLoading = Boolean(zoneId) && settledBoundsKey !== boundsKey;
  const loading = Boolean(zoneId) && Boolean(from && to) && settledReportKey !== reportKey;
  const lifecycleLoading = Boolean(zoneId) && settledLifecycleKey !== lifecycleKey;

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
        setBoundsError(error instanceof Error ? error.message : "Unable to load report options.");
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
        setReportError(error instanceof Error ? error.message : "Unable to load the report.");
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
            : "Unable to load meter lifecycle distribution.",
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
    if (!start || !end) return "Both start date and end date are required.";
    if (start > end) return "Start date cannot be later than end date.";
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
      toast.success(`Zone usage report exported as ${format.toUpperCase()}.`);
    } catch (error: unknown) {
      toast.error(
        error instanceof Error
          ? error.message
          : `Failed to export ${format.toUpperCase()} report.`,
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
      toast.success(`Meter usage report exported as ${format.toUpperCase()}.`);
    } catch (error: unknown) {
      toast.error(
        error instanceof Error
          ? error.message
          : `Failed to export meter ${format.toUpperCase()} report.`,
      );
    } finally {
      setExportingKey(null);
    }
  };

  const submitFilters = (event: FormEvent) => {
    event.preventDefault();
    const validation = validateRange(startInput, endInput);
    setFilterError(validation);
    if (validation) return;
    updateParams({ from: startInput, to: endInput, meterId: meterInput === "all" ? null : meterInput, page: null });
    toast.success("Zone report filters applied.");
  };

  const columns = useMemo<Column<ZoneReportMeterSummary>[]>(() => [
    { key: "meterNumber", header: "Meter", sortable: true, cell: (row) => <span className="num font-medium">{row.meterNumber}</span> },
    { key: "ownerName", header: "Customer", sortable: true, cell: (row) => row.ownerName },
    { key: "status", header: "Status", sortable: true, cell: (row) => row.status },
    { key: "tariffCategory", header: "Tariff", sortable: true, cell: (row) => row.tariffCategory ?? "—" },
    { key: "totalConsumptionKwh", header: "Consumption", sortable: true, align: "right", cell: (row) => <span className="num font-semibold">{row.totalConsumptionKwh.toLocaleString(undefined, { maximumFractionDigits: 2 })} kWh</span> },
    { key: "averageDailyKwh", header: "Daily average", sortable: true, align: "right", hideBelow: "md", cell: (row) => <span className="num">{row.averageDailyKwh.toLocaleString(undefined, { maximumFractionDigits: 2 })} kWh</span> },
    { key: "readingCount", header: "Readings", sortable: true, align: "right", hideBelow: "sm", cell: (row) => <span className="num">{row.readingCount}</span> },
    { key: "lastReadingAt", header: "Latest reading", sortable: true, hideBelow: "lg", cell: (row) => row.lastReadingAt ? new Date(row.lastReadingAt).toLocaleString() : "—" },
  ], []);

  const selectedMeter = bounds?.meters.find((meter) => meter.meterId === Number(meterIdParam));
  const combinedError = zoneError ?? boundsError ?? reportError;
  const isBusy = isZoneLoading || boundsLoading || loading;
  const canExportZone = Boolean(zoneId && from && to && !isBusy && !combinedError);
  const hasSelectedMeter = typeof meterId === "number" && Number.isInteger(meterId) && meterId > 0;

  return (
    <div className="space-y-6">
      <PageHeader
        eyebrow={zone ? `${zone.zoneName} Zone · ${zone.pincode}` : "Zone Administration"}
        title="Reports & Analytics"
        subtitle="Review API-calculated consumption trends and meter summaries for your zone."
        actions={
          <div className="flex flex-wrap items-center gap-2">
            <Button
              variant="outline"
              size="sm"
              disabled={!canExportZone || exportingKey !== null}
              onClick={() => handleZoneExport("csv")}
            >
              <FileSpreadsheet className="mr-1.5 size-3.5" />
              {exportingKey === "zone-csv" ? "Exporting CSV..." : "Export CSV"}
            </Button>
            <Button
              size="sm"
              disabled={!canExportZone || exportingKey !== null}
              onClick={() => handleZoneExport("pdf")}
            >
              <Download className="mr-1.5 size-3.5" />
              {exportingKey === "zone-pdf" ? "Exporting PDF..." : "Export PDF"}
            </Button>
            {hasSelectedMeter && (
              <>
                <Button
                  variant="outline"
                  size="sm"
                  disabled={!from || !to || exportingKey !== null}
                  onClick={() => handleMeterExport("csv")}
                >
                  <Download className="mr-1.5 size-3.5" />
                  {exportingKey === "meter-csv" ? "Meter CSV..." : "Meter CSV"}
                </Button>
                <Button
                  variant="outline"
                  size="sm"
                  disabled={!from || !to || exportingKey !== null}
                  onClick={() => handleMeterExport("pdf")}
                >
                  <Download className="mr-1.5 size-3.5" />
                  {exportingKey === "meter-pdf" ? "Meter PDF..." : "Meter PDF"}
                </Button>
              </>
            )}
          </div>
        }
      />

      {combinedError && <div className="panel flex flex-wrap items-center justify-between gap-4 border-destructive/30 bg-destructive-soft/40 p-4">
        <div><p className="text-sm font-medium">Unable to load Zone Report</p><p className="mt-0.5 text-xs text-muted-foreground">{combinedError}</p></div>
        <Button variant="outline" size="sm" onClick={() => { refresh(); setReloadTick((tick) => tick + 1); }}><RefreshCw className="mr-1.5 size-3.5" />Retry</Button>
      </div>}

      <form onSubmit={submitFilters} noValidate className="panel p-4 sm:p-5">
        <div className="grid grid-cols-1 gap-4 sm:grid-cols-2 lg:grid-cols-4 lg:items-end">
          <div className="space-y-1.5"><Label htmlFor="report-start-date">Start date</Label><Input id="report-start-date" type="date" value={startInput} onChange={(event) => setStartInput(event.target.value)} disabled={boundsLoading} error={Boolean(filterError)} /></div>
          <div className="space-y-1.5"><Label htmlFor="report-end-date">End date</Label><Input id="report-end-date" type="date" value={endInput} onChange={(event) => setEndInput(event.target.value)} disabled={boundsLoading} error={Boolean(filterError)} /></div>
          <div className="space-y-1.5"><Label htmlFor="report-meter">Meter scope</Label><Select value={meterInput} onValueChange={setMeterInput} disabled={boundsLoading}><SelectTrigger id="report-meter"><SelectValue placeholder="All zone meters" /></SelectTrigger><SelectContent><SelectItem value="all">All zone meters</SelectItem>{(bounds?.meters ?? []).map((meter) => <SelectItem key={meter.meterId} value={String(meter.meterId)}>{meter.meterNumber} · {meter.tariffCategory}</SelectItem>)}</SelectContent></Select></div>
          <Button type="submit" className="w-full lg:w-auto" disabled={isBusy}><FileBarChart className="mr-1.5 size-4" />Generate report</Button>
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
            label="Total Consumption"
            value={data.totalConsumptionKwh.toLocaleString(undefined, { maximumFractionDigits: 2 })}
            unit={data.unit}
            icon={Zap}
            caption={`${data.from} to ${data.to}`}
          />
          <StatCard
            label="Average Daily Usage"
            value={data.averageDailyConsumptionKwh.toLocaleString(undefined, { maximumFractionDigits: 2 })}
            unit={`${data.unit}/day`}
            icon={FileBarChart}
            caption={selectedMeter?.meterNumber ?? `${zone?.zoneName ?? "Zone"} aggregate`}
          />
          <StatCard
            label="Active Meters"
            value={data.activeMeterCount.toLocaleString()}
            icon={Gauge}
            caption={`${data.meterCount.toLocaleString()} meters in report`}
          />
          <StatCard
            label="Readings Included"
            value={data.readingCount.toLocaleString()}
            icon={FileBarChart}
            caption={`${data.totalCount.toLocaleString()} meter summary rows`}
          />
        </div>
      ) : null}

      <div className="grid grid-cols-1 gap-6 xl:grid-cols-2">
        <ChartCard title="Energy usage trend" description={`${selectedMeter?.meterNumber ?? `All meters in ${zone?.zoneName ?? "current"} zone`} · ${data?.from ?? from} to ${data?.to ?? to}`} footer={data && <div className="flex flex-wrap items-center justify-between gap-2 text-xs text-muted-foreground"><span>Source: secured zone usage report · {data.readingCount} readings</span><span className="num font-medium text-foreground">Total: {data.totalConsumptionKwh.toLocaleString(undefined, { minimumFractionDigits: 2, maximumFractionDigits: 2 })} {data.unit}</span></div>}>
          {isBusy ? <Skeleton className="h-[300px] w-full rounded-xl" /> : <ZoneUsageTrendChart data={data?.buckets ?? []} granularity="daily" />}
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

      <section className="space-y-3" aria-label="Meter consumption summary">
        <div><h2 className="text-sm font-semibold text-foreground">Meter consumption summary</h2><p className="text-xs text-muted-foreground">Server-paged consumption totals for the selected report period.</p></div>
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
          searchPlaceholder="Search meters or customers..."
          footer={data && <div className="flex justify-between border-t border-border bg-surface px-5 py-2.5 text-xs"><span className="text-muted-foreground">{data.activeMeterCount} active of {data.meterCount} meters</span><span className="num font-semibold">{data.averageDailyConsumptionKwh.toLocaleString(undefined, { maximumFractionDigits: 2 })} kWh daily average</span></div>}
          empty={<EmptyState icon={FileBarChart} title="No meter summaries" description="Adjust the date range or meter selection and generate the report again." />}
        />
      </section>
    </div>
  );
}
