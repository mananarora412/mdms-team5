import { useEffect, useState } from "react";
import { Activity, CalendarDays, Gauge } from "lucide-react";
import { CartesianGrid, Line, LineChart, ResponsiveContainer, Tooltip, XAxis, YAxis } from "recharts";
import { ChartCard, DataTable, EmptyState, Input, PageHeader, TimeRangeToggle, type Column } from "../../../shared/components";
import { ConsumptionTooltip } from "../components/ConsumptionTooltip";
import { getConsumption, getDailyReadings, getHourlyReadings } from "../services/endUserService";
import type { ConsumptionPoint, MeterDailyReading, HourlyReading } from "../types/endUser";

type Range = "Day" | "Week" | "Month";
type ReadingRow = MeterDailyReading | HourlyReading;
const rangeOptions: readonly Range[] = ["Day", "Week", "Month"];

export default function MeterDataPage() {
  const [range, setRange] = useState<Range>("Week");
  const [fromDate, setFromDate] = useState("");
  const [toDate, setToDate] = useState("");
  const [series, setSeries] = useState<ConsumptionPoint[]>([]);
  const [readings, setReadings] = useState<ReadingRow[]>([]);
  const [loadedRange, setLoadedRange] = useState<Range | null>(null);
  const [loadedReadingsKey, setLoadedReadingsKey] = useState<string | null>(null);
  const readingsKey = `${range}|${fromDate}|${toDate}`;
  const loading = loadedRange !== range;
  const isInvalidDateRange = Boolean(fromDate && toDate && fromDate > toDate);
  const readingsLoading = !isInvalidDateRange && loadedReadingsKey !== readingsKey;

  useEffect(() => {
    let cancelled = false;
    getConsumption(range)
      .then((chartPoints) => {
        if (cancelled) return;
        setSeries(chartPoints);
      })
      .catch(() => { if (!cancelled) setSeries([]); })
      .finally(() => { if (!cancelled) setLoadedRange(range); });
    return () => { cancelled = true; };
  }, [range]);

  useEffect(() => {
    if (isInvalidDateRange) return;
    let cancelled = false;
    const fetcher = range === "Day" ? getHourlyReadings : getDailyReadings;
    fetcher({ fromDate: fromDate || undefined, toDate: toDate || undefined })
      .then((readingRows) => {
        if (cancelled) return;
        setReadings(readingRows);
      })
      .catch(() => { if (!cancelled) setReadings([]); })
      .finally(() => { if (!cancelled) setLoadedReadingsKey(readingsKey); });
    return () => { cancelled = true; };
  }, [range, fromDate, toDate, readingsKey, isInvalidDateRange]);

  const columns: Column<ReadingRow>[] = [
    { key: "date", header: "Date", cell: (row) => {
      const value = "readingTime" in row ? row.readingTime : row.readingDate;
      return new Intl.DateTimeFormat("en-IN", "readingTime" in row ? { day: "2-digit", month: "short", hour: "2-digit", minute: "2-digit" } : { day: "2-digit", month: "short", year: "numeric" }).format(new Date(value));
    }, sortable: true, sortValue: (row) => "readingTime" in row ? row.readingTime : row.readingDate },
    { key: "reading", header: "Meter reading", cell: (row) => <span className="num">{("readingValue" in row ? row.readingValue : row.meterReading).toFixed(2)} kWh</span>, align: "right" },
    { key: "difference", header: "Difference", cell: (row) => <span className="num">{row.readingDifference.toFixed(2)} kWh</span>, align: "right" },
    { key: "notes", header: "Notes", cell: (row) => <span className="text-muted-foreground">{row.notes}</span>, hideBelow: "md" },
  ];
  const visibleSeries = isInvalidDateRange
    ? []
    : series.filter((point) => {
        const start = point.periodStart.slice(0, 10);
        const end = (point.periodEnd || point.periodStart).slice(0, 10);
        return (!fromDate || end >= fromDate) && (!toDate || start <= toDate);
      });
  const visibleReadings = isInvalidDateRange
    ? []
    : readings.filter((row) => {
        const date = ("readingTime" in row ? row.readingTime : row.readingDate).slice(0, 10);
        return (!fromDate || date >= fromDate) && (!toDate || date <= toDate);
      });

  return <div className="space-y-6">
    <PageHeader eyebrow="Account" title="Meter data" subtitle="Explore detailed electricity usage and meter readings." />
    <ChartCard title="Consumption comparison" description="Current usage compared with the previous period." controls={<TimeRangeToggle<Range> options={rangeOptions} value={range} onChange={setRange} label="Consumption time range" />}>
      <div className="mb-4 flex flex-wrap items-center gap-2.5 rounded-lg border border-border bg-surface px-3 py-2 text-xs text-muted-foreground">
        <CalendarDays className="size-3.5" />
        <label htmlFor="usage-from">From</label>
        <Input id="usage-from" type="date" value={fromDate} onChange={(event) => setFromDate(event.target.value)} className="w-auto text-xs" />
        <label htmlFor="usage-to">To</label>
        <Input id="usage-to" type="date" value={toDate} onChange={(event) => setToDate(event.target.value)} className="w-auto text-xs" />
        <div className="ml-auto flex items-center gap-4 text-[11.5px] text-muted-foreground">
          <span className="flex items-center gap-1.5"><span className="h-0.5 w-3 rounded-full bg-chart-1" />Current period</span>
          <span className="flex items-center gap-1.5"><span className="w-3 border-t border-dashed border-chart-4" />Previous period</span>
        </div>
      </div>
      <div className="h-[300px] w-full" role="img" aria-label={`${range} comparison of electricity consumption`}>
        {visibleSeries.length ? <ResponsiveContainer width="100%" height="100%"><LineChart data={visibleSeries} margin={{ top: 8, right: 8, left: -18, bottom: 0 }}>
          <CartesianGrid stroke="var(--chart-grid)" vertical={false} />
          <XAxis dataKey="label" tickLine={false} axisLine={false} dy={6} tick={{ fill: "var(--subtle-foreground)", fontSize: 11 }} />
          <YAxis tickLine={false} axisLine={false} tick={{ fill: "var(--subtle-foreground)", fontSize: 11 }} />
          <Tooltip
            content={<ConsumptionTooltip currentLabel="Current period" previousLabel="Previous period" />}
            cursor={{ stroke: "var(--border-strong)", strokeWidth: 1 }}
          />
          <Line type="monotone" dataKey="previousKwh" name="Previous period" stroke="var(--chart-4)" strokeDasharray="5 4" dot={visibleSeries.length === 1 ? { r: 3, fill: "var(--chart-4)", strokeWidth: 0 } : false} activeDot={false} strokeWidth={1.5} />
          <Line type="monotone" dataKey="currentKwh" name="Current period" stroke="var(--chart-1)" dot={visibleSeries.length === 1 ? { r: 4, fill: "var(--chart-1)", strokeWidth: 0 } : false} strokeWidth={2} activeDot={{ r: 4, fill: "var(--card)", stroke: "var(--chart-1)", strokeWidth: 2 }} />
        </LineChart></ResponsiveContainer> : <EmptyState title={loading ? "Loading consumption data…" : isInvalidDateRange ? "Invalid date range" : "No consumption data"} description={isInvalidDateRange ? "From date cannot be later than To date." : "No consumption readings are available for this period."} className="h-full" />}
      </div>
    </ChartCard>
    <section className="space-y-3"><div className="flex items-center gap-2"><Gauge className="size-4 text-primary" /><h2 className="text-sm font-semibold text-foreground">Recent readings</h2><span className="ml-auto flex items-center gap-1 text-xs text-muted-foreground"><Activity className="size-3.5" />{range === "Day" ? "Hourly" : "Daily"} detail</span></div>
      <DataTable<ReadingRow> columns={columns} rows={visibleReadings} getRowKey={(row) => row.id} loading={readingsLoading} pageSize={10} currentPage={1} totalRecords={visibleReadings.length} showPagination={false} empty={<EmptyState icon={Gauge} title="No meter readings" description="No meter readings are available for this period." />} />
    </section>
  </div>;
}
