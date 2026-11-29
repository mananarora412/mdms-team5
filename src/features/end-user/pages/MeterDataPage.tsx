import { useEffect, useState } from "react";
import { Activity, CalendarDays, Gauge } from "lucide-react";
import { CartesianGrid, Legend, Line, LineChart, ResponsiveContainer, Tooltip, XAxis, YAxis } from "recharts";
import { ChartCard, DataTable, PageHeader, TimeRangeToggle, type Column } from "../../../shared/components";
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
  const loading = loadedRange !== range;

  useEffect(() => {
    let cancelled = false;
    Promise.all([getConsumption(range), range === "Day" ? getHourlyReadings() : getDailyReadings()])
      .then(([chartPoints, readingRows]) => {
        if (cancelled) return;
        setSeries(chartPoints);
        setReadings(readingRows);
      })
      .catch(() => { if (!cancelled) { setSeries([]); setReadings([]); } })
      .finally(() => { if (!cancelled) setLoadedRange(range); });
    return () => { cancelled = true; };
  }, [range]);

  const columns: Column<ReadingRow>[] = [
    { key: "date", header: "Date", cell: (row) => {
      const value = "readingTime" in row ? row.readingTime : row.readingDate;
      return new Intl.DateTimeFormat("en-IN", "readingTime" in row ? { day: "2-digit", month: "short", hour: "2-digit", minute: "2-digit" } : { day: "2-digit", month: "short", year: "numeric" }).format(new Date(value));
    }, sortable: true, sortValue: (row) => "readingTime" in row ? row.readingTime : row.readingDate },
    { key: "reading", header: "Meter reading", cell: (row) => <span className="num">{("readingValue" in row ? row.readingValue : row.meterReading).toFixed(2)} kWh</span>, align: "right" },
    { key: "difference", header: "Difference", cell: (row) => <span className="num">{row.readingDifference.toFixed(2)} kWh</span>, align: "right" },
    { key: "notes", header: "Notes", cell: (row) => <span className="text-muted-foreground">{row.notes}</span>, hideBelow: "md" },
  ];
  const visibleSeries = series.filter((point) => {
    const date = point.periodStart.slice(0, 10);
    return (!fromDate || date >= fromDate) && (!toDate || date <= toDate);
  });
  const visibleReadings = readings.filter((row) => {
    const date = ("readingTime" in row ? row.readingTime : row.readingDate).slice(0, 10);
    return (!fromDate || date >= fromDate) && (!toDate || date <= toDate);
  });

  return <div className="space-y-5">
    <PageHeader title="Meter data" subtitle="Explore detailed electricity usage and meter readings." />
    <ChartCard title="Consumption comparison" description="Current usage compared with the previous period." controls={<TimeRangeToggle<Range> options={rangeOptions} value={range} onChange={setRange} label="Consumption time range" />}>
      <div className="mb-4 flex flex-wrap items-center gap-2 rounded-lg border border-border bg-surface px-3 py-2 text-xs text-muted-foreground"><CalendarDays className="size-3.5" /><label htmlFor="usage-from">From</label><input id="usage-from" type="date" value={fromDate} onChange={(event) => setFromDate(event.target.value)} className="h-8 rounded-md border border-input bg-card px-2 text-xs text-foreground focus-visible:outline-none focus-visible:ring-1 focus-visible:ring-ring" /><label htmlFor="usage-to">To</label><input id="usage-to" type="date" value={toDate} onChange={(event) => setToDate(event.target.value)} className="h-8 rounded-md border border-input bg-card px-2 text-xs text-foreground focus-visible:outline-none focus-visible:ring-1 focus-visible:ring-ring" /><span className="ml-auto">Filter readings by date</span></div>
      <div className="h-[280px] w-full" role="img" aria-label={`${range} comparison of electricity consumption`}>
        {visibleSeries.length ? <ResponsiveContainer width="100%" height="100%"><LineChart data={visibleSeries} margin={{ top: 8, right: 8, left: -18, bottom: 0 }}>
          <CartesianGrid stroke="var(--chart-grid)" vertical={false} />
          <XAxis dataKey="label" tickLine={false} axisLine={false} tick={{ fill: "var(--color-muted-foreground)", fontSize: 11 }} />
          <YAxis tickLine={false} axisLine={false} tick={{ fill: "var(--color-muted-foreground)", fontSize: 11 }} />
          <Tooltip
            content={<ConsumptionTooltip currentLabel="Current period" previousLabel="Previous period" />}
            cursor={{ stroke: "var(--border-strong)", strokeDasharray: "3 3" }}
          />
          <Legend wrapperStyle={{ fontSize: 12 }} iconSize={10} />
          <Line type="monotone" dataKey="previousKwh" name="Previous period" stroke="var(--chart-4)" strokeDasharray="5 4" dot={false} strokeWidth={1.8} />
          <Line type="monotone" dataKey="currentKwh" name="Current period" stroke="var(--chart-1)" dot={false} strokeWidth={2.5} activeDot={{ r: 4 }} />
        </LineChart></ResponsiveContainer> : <div className="flex h-full items-center justify-center text-sm text-muted-foreground">{loading ? "Loading consumption data…" : "No consumption data available for this period."}</div>}
      </div>
    </ChartCard>
    <section className="space-y-2"><div className="flex items-center gap-2"><Gauge className="size-4 text-primary" /><h2 className="text-sm font-semibold text-foreground">Recent readings</h2><span className="ml-auto flex items-center gap-1 text-xs text-muted-foreground"><Activity className="size-3.5" />{range === "Day" ? "Hourly" : "Daily"} detail</span></div>
      <DataTable<ReadingRow> columns={columns} rows={visibleReadings} getRowKey={(row) => row.id} loading={loading} pageSize={10} currentPage={1} totalRecords={visibleReadings.length} showPagination={false} empty={<div className="py-5">No meter readings are available for this period.</div>} />
    </section>
  </div>;
}
