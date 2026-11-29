import { useEffect, useState } from "react";
import { Link } from "react-router-dom";
import { Activity, CreditCard, FileText, Gauge, MapPin, Zap } from "lucide-react";
import { Area, AreaChart, CartesianGrid, ResponsiveContainer, Tooltip, XAxis, YAxis } from "recharts";
import { ChartCard, StatCard, TimeRangeToggle, type TimeRange } from "../../../shared/components";
import { Button } from "../../../shared/components/ui/button";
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

  return (
    <div className="space-y-6">
      <section className="panel flex flex-col justify-between gap-5 p-5 sm:flex-row sm:items-center sm:p-6">
        <div>
          <p className="eyebrow mb-2">{today}</p>
          <h1 className="text-2xl font-semibold tracking-tight text-foreground">Welcome, {overview?.customer.fullName ?? "Customer"}</h1>
          <p className="mt-1 flex items-center gap-1.5 text-sm text-muted-foreground"><MapPin className="size-3.5" />{overview?.zone.zoneName ?? "Loading zone…"} · Customer account</p>
        </div>
        <div className="rounded-xl border border-border bg-surface px-4 py-3 text-sm">
          <p className="text-xs text-muted-foreground">Last synced {synced ? formatDate(synced, { hour: "2-digit", minute: "2-digit" }) : "—"}</p>
          <p className="mt-1 flex items-center gap-2 font-medium text-foreground"><Gauge className="size-4 text-primary" />{overview?.meters[0]?.meterNumber ?? "Meter data"}{overview && overview.meters.length > 1 ? ` + ${overview.meters.length - 1} more` : ""}</p>
        </div>
      </section>

      <div className="grid gap-4 sm:grid-cols-2 xl:grid-cols-4">
        <StatCard label="Current consumption" value={todayKwh.toFixed(1)} unit="kWh" icon={Zap} caption="Today's use across your meters" link={<Link className="inline-flex items-center gap-1 text-xs font-medium text-primary" to="/user/meter-data">› Meter data</Link>} />
        <StatCard label="This month's bill" value={latestBill ? formatCurrency(latestBill.totalAmount) : "—"} icon={FileText} caption={latestBill ? `Due ${formatDate(latestBill.dueDate)}` : "No bill available"} link={<Link className="inline-flex items-center gap-1 text-xs font-medium text-primary" to={latestBill ? `/user/bills/${latestBill.billId}` : "/user/bills"}>› Bill details</Link>} />
        <StatCard label="Outstanding balance" value={formatCurrency(outstanding)} icon={CreditCard} tone={outstanding > 0 ? "alert" : "default"} caption="Total unpaid bills" link={<Link className="inline-flex items-center gap-1 text-xs font-medium text-primary" to="/user/bills">› Payment</Link>} />
        <StatCard label="Last payment" value={lastPayment ? formatCurrency(lastPayment.totalAmount) : "—"} icon={Activity} caption={lastPayment?.paidOn ? `Paid on ${formatDate(lastPayment.paidOn)}` : "No payment recorded"} link={<Link className="inline-flex items-center gap-1 text-xs font-medium text-primary" to="/user/bills">› Payment history</Link>} />
      </div>

      <ChartCard title="Consumption overview" description="Compare your current use with the previous period." controls={<TimeRangeToggle<TimeRange> value={range} onChange={setRange} />}>
        <div className="h-[260px] w-full" role="img" aria-label={`${range} electricity consumption chart`}>
          {series.length ? <ResponsiveContainer width="100%" height="100%"><AreaChart data={series} margin={{ top: 8, right: 8, left: -18, bottom: 0 }}>
            <defs><linearGradient id="usage-fill" x1="0" y1="0" x2="0" y2="1"><stop offset="0%" stopColor="var(--chart-1)" stopOpacity={0.22} /><stop offset="95%" stopColor="var(--chart-1)" stopOpacity={0} /></linearGradient></defs>
            <CartesianGrid stroke="var(--chart-grid)" vertical={false} />
            <XAxis dataKey="label" tickLine={false} axisLine={false} tick={{ fill: "var(--color-muted-foreground)", fontSize: 11 }} />
            <YAxis tickLine={false} axisLine={false} tick={{ fill: "var(--color-muted-foreground)", fontSize: 11 }} />
            <Tooltip
              content={<ConsumptionTooltip />}
              cursor={{ stroke: "var(--border-strong)", strokeDasharray: "3 3" }}
            />
            <Area type="monotone" dataKey="previousKwh" name="Previous" stroke="var(--chart-4)" strokeDasharray="4 4" fill="none" strokeWidth={1.5} />
            <Area type="monotone" dataKey="currentKwh" name="Current" stroke="var(--chart-1)" fill="url(#usage-fill)" strokeWidth={2.5} />
          </AreaChart></ResponsiveContainer> : <div className="flex h-full items-center justify-center text-sm text-muted-foreground">{loadedRange !== range ? "Loading consumption data…" : "No consumption data is available for this period."}</div>}
        </div>
        <div className="mt-3 flex justify-center gap-5 text-xs text-muted-foreground"><span className="flex items-center gap-2"><i className="h-0.5 w-4 rounded bg-primary" />Current</span><span className="flex items-center gap-2"><i className="h-0.5 w-4 rounded bg-chart-4" />Previous</span></div>
      </ChartCard>

      <section aria-label="Quick actions" className="space-y-3">
        <h2 className="text-sm font-semibold text-foreground">Quick actions</h2>
        <div className="grid gap-3 sm:grid-cols-2 xl:grid-cols-4">
          {[
            { label: "Pay bill", link: "› Payment", to: "/user/bills" },
            { label: "Bill history", link: "› Bills", to: "/user/bills" },
            { label: "Detailed usage", link: "› Meter data", to: "/user/meter-data" },
            { label: "Notifications", link: "› Profile · Notification", to: "/user/alerts" },
          ].map(({ label, link, to }) => <div key={label} className="flex flex-col items-center gap-1.5">
            <Button asChild variant="outline" className="h-9 w-full rounded-full"><Link to={to}>{label}</Link></Button>
            <Link to={to} className="text-[11px] font-medium text-primary hover:underline">{link}</Link>
          </div>)}
        </div>
      </section>
    </div>
  );
}
