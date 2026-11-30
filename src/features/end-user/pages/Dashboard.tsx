import { useEffect, useState } from "react";
import { Link } from "react-router-dom";
import { Activity, CreditCard, FileText, Gauge, MapPin, Zap } from "lucide-react";
import { Area, AreaChart, CartesianGrid, ResponsiveContainer, Tooltip, XAxis, YAxis } from "recharts";
import {
  Button,
  ChartCard,
  EmptyState,
  Skeleton,
  StatCard,
  TimeRangeToggle,
  type TimeRange,
} from "../../../shared/components";
import { ConsumptionTooltip } from "../components/ConsumptionTooltip";
import { getBills, getConsumption, getCustomer, getMeters, getZone } from "../services/endUserService";
import type { Bill, ConsumptionPoint, Customer, Meter, Zone } from "../types/endUser";
import { formatCurrency, formatDate } from "../utils";

interface DashboardState {
  customer: Customer;
  zone: Zone;
  meters: Meter[];
  bills: Bill[];
}

export default function Dashboard() {
  const [overview, setOverview] = useState<DashboardState | null>(null);
  const [series, setSeries] = useState<ConsumptionPoint[]>([]);
  const [todayKwh, setTodayKwh] = useState(0);
  const [range, setRange] = useState<TimeRange>("Week");
  const [loadedRange, setLoadedRange] = useState<TimeRange | null>(null);
  const [error, setError] = useState(false);

  useEffect(() => {
    Promise.all([getCustomer(), getMeters(), getBills({ perPage: 100 })])
      .then(async ([customer, meters, { bills }]) => {
        if (!customer) throw new Error("Demo customer is missing");
        const zone = await getZone(customer.zoneId);
        if (!zone) throw new Error("Customer zone is missing");
        setOverview({ customer, zone, meters, bills });
      })
      .catch(() => setError(true));
  }, []);

  useEffect(() => {
    getConsumption(range).then(setSeries).catch(() => setSeries([])).finally(() => setLoadedRange(range));
  }, [range]);

  useEffect(() => {
    getConsumption("Day").then((points) => setTodayKwh(points.reduce((sum, point) => sum + point.currentKwh, 0))).catch(() => setTodayKwh(0));
  }, []);

  if (error) return <div className="panel p-6 text-sm text-destructive" role="alert">Could not load your account overview. Check that JSON Server is running.</div>;

  const latestBill = overview?.bills[0];
  const lastPayment = overview?.bills.find((bill) => bill.status === "Paid");
  const outstanding = overview?.bills.filter((bill) => bill.status !== "Paid").reduce((sum, bill) => sum + bill.totalAmount, 0) ?? 0;
  const today = new Intl.DateTimeFormat("en-IN", { weekday: "long", day: "numeric", month: "long", year: "numeric" }).format(new Date());
  const synced = overview?.meters[0]?.lastSynced;

  const totalSeriesKwh = series.reduce((sum, p) => sum + p.currentKwh, 0);
  const prevSeriesKwh = series.reduce((sum, p) => sum + p.previousKwh, 0);
  const avgSeriesKwh = series.length ? totalSeriesKwh / series.length : 0;
  const peakPoint = series.reduce<ConsumptionPoint | null>(
    (best, p) => (!best || p.currentKwh > best.currentKwh ? p : best),
    null,
  );
  const changePct =
    prevSeriesKwh > 0
      ? ((totalSeriesKwh - prevSeriesKwh) / prevSeriesKwh) * 100
      : 0;
  const decimals = range === "Day" ? 2 : range === "Year" ? 0 : 1;

  return (
    <div className="space-y-6">
      <section className="panel flex flex-col justify-between gap-5 p-5 sm:flex-row sm:items-center sm:p-6">
        <div>
          <p className="eyebrow mb-2">{today}</p>
          {overview ? (
            <>
              <h1 className="text-2xl font-semibold tracking-tight text-foreground">
                Welcome, {overview.customer.fullName}
              </h1>
              <p className="mt-1 flex items-center gap-1.5 text-sm text-muted-foreground">
                <MapPin className="size-3.5" />
                {overview.zone.zoneName} · Customer account
              </p>
            </>
          ) : (
            <div className="space-y-2">
              <Skeleton className="h-7 w-48" />
              <Skeleton className="h-4 w-40" />
            </div>
          )}
        </div>
        <div className="rounded-xl border border-border bg-surface px-4 py-3 text-sm">
          {overview ? (
            <>
              <p className="text-xs text-muted-foreground">
                Last synced{" "}
                {synced
                  ? formatDate(synced, { hour: "2-digit", minute: "2-digit" })
                  : "—"}
              </p>
              <p className="mt-1 flex items-center gap-2 font-medium text-foreground">
                <Gauge className="size-4 text-primary" />
                {overview.meters[0]?.meterNumber ?? "Meter data"}
                {overview.meters.length > 1
                  ? ` + ${overview.meters.length - 1} more`
                  : ""}
              </p>
            </>
          ) : (
            <div className="space-y-1.5">
              <Skeleton className="h-3.5 w-28" />
              <Skeleton className="h-4 w-36" />
            </div>
          )}
        </div>
      </section>

      <div className="grid gap-4 sm:grid-cols-2 xl:grid-cols-4">
        <StatCard label="Current consumption" value={todayKwh.toFixed(1)} unit="kWh" icon={Zap} caption="Today's use across your meters" link={<Link className="inline-flex items-center gap-1 text-xs font-medium text-primary" to="/user/meter-data">› Meter data</Link>} />
        <StatCard label="This month's bill" value={latestBill ? formatCurrency(latestBill.totalAmount) : "—"} icon={FileText} caption={latestBill ? `Due ${formatDate(latestBill.dueDate)}` : "No bill available"} link={<Link className="inline-flex items-center gap-1 text-xs font-medium text-primary" to={latestBill ? `/user/bills/${latestBill.billId}` : "/user/bills"}>› Bill details</Link>} />
        <StatCard label="Outstanding balance" value={formatCurrency(outstanding)} icon={CreditCard} tone={outstanding > 0 ? "alert" : "default"} caption="Total unpaid bills" link={<Link className="inline-flex items-center gap-1 text-xs font-medium text-primary" to="/user/bills">› Payment</Link>} />
        <StatCard label="Last payment" value={lastPayment ? formatCurrency(lastPayment.totalAmount) : "—"} icon={Activity} caption={lastPayment?.paidOn ? `Paid on ${formatDate(lastPayment.paidOn)}` : "No payment recorded"} link={<Link className="inline-flex items-center gap-1 text-xs font-medium text-primary" to="/user/bills">› Payment history</Link>} />
      </div>

      <ChartCard title="Consumption overview" description="Compare your current use with the previous period." controls={<TimeRangeToggle<TimeRange> value={range} onChange={setRange} />}>
        {series.length > 0 && (
          <div className="mb-5 flex flex-wrap items-end gap-x-8 gap-y-3">
            <div>
              <div className="eyebrow">Total</div>
              <div className="mt-1 flex items-baseline gap-1">
                <span className="num text-[20px] font-semibold tracking-[-0.02em]">
                  {totalSeriesKwh.toFixed(range === "Year" ? 0 : 1)}
                </span>
                <span className="num text-[12px] text-subtle-foreground">kWh</span>
              </div>
            </div>
            <div>
              <div className="eyebrow">
                {range === "Day" ? "Avg / hour" : range === "Year" ? "Avg / month" : "Avg / bucket"}
              </div>
              <div className="mt-1 flex items-baseline gap-1">
                <span className="num text-[20px] font-semibold tracking-[-0.02em]">
                  {avgSeriesKwh.toFixed(range === "Day" ? 2 : 1)}
                </span>
                <span className="num text-[12px] text-subtle-foreground">kWh</span>
              </div>
            </div>
            <div>
              <div className="eyebrow">Peak</div>
              <div className="mt-1 flex items-baseline gap-1">
                <span className="num text-[20px] font-semibold tracking-[-0.02em]">
                  {peakPoint?.label ?? "—"}
                </span>
                {peakPoint && (
                  <span className="num text-[12px] text-subtle-foreground">
                    {peakPoint.currentKwh.toFixed(decimals)} kWh
                  </span>
                )}
              </div>
            </div>
            <div>
              <div className="eyebrow">vs previous</div>
              <div
                className={`num mt-1 text-[20px] font-semibold tracking-[-0.02em] ${
                  changePct > 0 ? "text-warning" : "text-success"
                }`}
              >
                {changePct >= 0 ? "+" : ""}
                {changePct.toFixed(1)}%
              </div>
            </div>
            <div className="ml-auto hidden items-center gap-4 text-[11.5px] text-muted-foreground md:flex">
              <span className="flex items-center gap-1.5">
                <span className="h-0.5 w-3 rounded-full bg-chart-1" /> Current
              </span>
              <span className="flex items-center gap-1.5">
                <span className="w-3 border-t border-dashed border-chart-4" /> Previous
              </span>
            </div>
          </div>
        )}

        <div className="h-[300px] w-full" role="img" aria-label={`${range} electricity consumption chart`}>
          {series.length ? <ResponsiveContainer width="100%" height="100%"><AreaChart data={series} margin={{ top: 8, right: 8, left: -18, bottom: 0 }}>
            <defs><linearGradient id="usage-fill" x1="0" y1="0" x2="0" y2="1"><stop offset="0%" stopColor="var(--chart-1)" stopOpacity={0.18} /><stop offset="95%" stopColor="var(--chart-1)" stopOpacity={0} /></linearGradient></defs>
            <CartesianGrid stroke="var(--chart-grid)" vertical={false} />
            <XAxis dataKey="label" tickLine={false} axisLine={false} dy={6} tick={{ fill: "var(--subtle-foreground)", fontSize: 11 }} />
            <YAxis tickLine={false} axisLine={false} tick={{ fill: "var(--subtle-foreground)", fontSize: 11 }} />
            <Tooltip
              content={<ConsumptionTooltip />}
              cursor={{ stroke: "var(--border-strong)", strokeWidth: 1 }}
            />
            <Area type="monotone" dataKey="previousKwh" name="Previous" stroke="var(--chart-4)" strokeDasharray="4 4" fill="none" strokeWidth={1.5} dot={false} activeDot={false} />
            <Area type="monotone" dataKey="currentKwh" name="Current" stroke="var(--chart-1)" fill="url(#usage-fill)" strokeWidth={2} dot={false} activeDot={{ r: 4, fill: "var(--card)", stroke: "var(--chart-1)", strokeWidth: 2 }} />
          </AreaChart></ResponsiveContainer> : <EmptyState title={loadedRange !== range ? "Loading consumption data…" : "No consumption data"} description="No consumption readings are available for this period." className="h-full" />}
        </div>
      </ChartCard>

      <section aria-label="Quick actions" className="space-y-3">
        <h2 className="text-sm font-semibold text-foreground">Quick actions</h2>
        <div className="grid gap-3 sm:grid-cols-2 xl:grid-cols-4">
          {[
            { label: "Pay bill", to: "/user/bills" },
            { label: "View bill history", to: "/user/bills" },
            { label: "View detailed usage", to: "/user/meter-data" },
            { label: "Manage notifications", to: "/user/alerts" },
          ].map(({ label, to }) => (
            <Button key={label} asChild variant="outline" className="h-9 w-full rounded-full">
              <Link to={to}>{label}</Link>
            </Button>
          ))}
        </div>
      </section>
    </div>
  );
}
