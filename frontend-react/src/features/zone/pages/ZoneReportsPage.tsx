import { useCallback, useEffect, useMemo, useRef, useState, type FormEvent } from "react";
import { FileBarChart, RefreshCw } from "lucide-react";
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
  toast,
  type Column,
} from "../../../shared/components";
import { useZone } from "../context/zoneContext";
import { ZoneUsageTrendChart } from "../components/ZoneUsageTrendChart";
import { getZoneReportBounds, getZoneReportData } from "../services/zoneReportsService";
import type {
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

  const from = searchParams.get("from") ?? "";
  const to = searchParams.get("to") ?? "";
  const meterIdParam = searchParams.get("meterId") ?? "all";
  const meterId = meterIdParam === "all" ? "all" : Number(meterIdParam);
  const page = validPage(searchParams.get("page"));
  const search = searchParams.get("search") ?? "";
  const sortParam = searchParams.get("sortBy");
  const sortColumn = sortParam && VALID_SORTS.has(sortParam) ? sortParam : DEFAULT_SORT;
  const sortDirection = searchParams.get("sortDir") === "asc" ? "asc" : "desc";
  const boundsKey = `${zoneId}:${reloadTick}`;
  const reportKey = `${zoneId}:${from}:${to}:${meterIdParam}:${page}:${search}:${sortColumn}:${sortDirection}:${reloadTick}`;
  const boundsLoading = Boolean(zoneId) && settledBoundsKey !== boundsKey;
  const loading = Boolean(zoneId) && Boolean(from && to) && settledReportKey !== reportKey;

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

  const validateRange = (start: string, end: string) => {
    if (!start || !end) return "Both start date and end date are required.";
    if (start > end) return "Start date cannot be later than end date.";
    return null;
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

  return (
    <div className="space-y-6">
      <PageHeader
        eyebrow={zone ? `${zone.zoneName} Zone · ${zone.pincode}` : "Zone Administration"}
        title="Reports & Analytics"
        subtitle="Review API-calculated consumption trends and meter summaries for your zone."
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

      <ChartCard title="Energy usage trend" description={`${selectedMeter?.meterNumber ?? `All meters in ${zone?.zoneName ?? "current"} zone`} · ${data?.from ?? from} to ${data?.to ?? to}`} footer={data && <div className="flex flex-wrap items-center justify-between gap-2 text-xs text-muted-foreground"><span>Source: secured zone usage report · {data.readingCount} readings</span><span className="num font-medium text-foreground">Total: {data.totalConsumptionKwh.toLocaleString(undefined, { minimumFractionDigits: 2, maximumFractionDigits: 2 })} {data.unit}</span></div>}>
        {isBusy ? <Skeleton className="h-[300px] w-full rounded-xl" /> : <ZoneUsageTrendChart data={data?.buckets ?? []} granularity="daily" />}
      </ChartCard>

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
