import { useEffect, useState } from "react";
import { Link } from "react-router-dom";
import { Activity, AlertCircle, CreditCard, FileText, Gauge, MapPin, Zap } from "lucide-react";
import { Area, AreaChart, CartesianGrid, ResponsiveContainer, Tooltip, XAxis, YAxis } from "recharts";
import { useAuth } from "../../auth/context/useAuth";
import {
  Button,
  ChartCard,
  EmptyState,
  Skeleton,
  StatCard,
  TimeRangeToggle,
  type TimeRange,
} from "../../../shared/components";
import { isApiError } from "../../../shared/types/api";
import { ConsumptionTooltip } from "../components/ConsumptionTooltip";
import { getConsumptionAnalytics, getEndUserDashboard } from "../services/endUserService";
import type { ConsumptionAnalytics, EndUserDashboard } from "../types/endUser";
import { formatCurrency, formatDate } from "../utils";

export default function Dashboard() {
  const { user } = useAuth();
  const userId = user?.userId;

  const [dashboard, setDashboard] = useState<EndUserDashboard | null>(null);
  const [dashboardError, setDashboardError] = useState<string | null>(null);
  const [analytics, setAnalytics] = useState<ConsumptionAnalytics | null>(null);
  const [chartError, setChartError] = useState<string | null>(null);
  const [range, setRange] = useState<TimeRange>("Week");
  const [loadedRange, setLoadedRange] = useState<TimeRange | null>(null);

  useEffect(() => {
    if (!userId) return;
    let cancelled = false;

    getEndUserDashboard(userId)
      .then((data) => {
        if (!cancelled) {
          setDashboardError(null);
          setDashboard(data);
        }
      })
      .catch((error: unknown) => {
        if (cancelled) return;
        setDashboard(null);
        setDashboardError(
          isApiError(error) ? error.message : "Could not load your account overview.",
        );
      });

    return () => {
      cancelled = true;
    };
  }, [userId]);

  useEffect(() => {
    if (!userId) return;
    let cancelled = false;

    getConsumptionAnalytics({ userId, timeRange: range })
      .then((data) => {
        if (!cancelled) {
          setChartError(null);
          setAnalytics(data);
        }
      })
      .catch((error: unknown) => {
        if (cancelled) return;
        setAnalytics(null);
        setChartError(
          isApiError(error) ? error.message : "Could not load consumption overview.",
        );
      })
      .finally(() => {
        if (!cancelled) setLoadedRange(range);
      });

    return () => {
      cancelled = true;
    };
  }, [userId, range]);

  if (dashboardError) {
    return (
      <div className="panel">
        <EmptyState
          icon={AlertCircle}
          title="Unable to load dashboard"
          description={dashboardError}
          action={
            <Button
              type="button"
              variant="outline"
              size="sm"
              onClick={() => {
                if (!userId) return;
                setDashboardError(null);
                getEndUserDashboard(userId)
                  .then(setDashboard)
                  .catch((err: unknown) =>
                    setDashboardError(
                      isApiError(err) ? err.message : "Could not load your account overview.",
                    ),
                  );
              }}
            >
              Retry
            </Button>
          }
        />
      </div>
    );
  }

  const today = new Intl.DateTimeFormat("en-IN", {
    weekday: "long",
    day: "numeric",
    month: "long",
    year: "numeric",
  }).format(new Date());

  const series = analytics?.points ?? [];
  const hasChartData = Boolean(analytics?.hasData && series.length > 0);
  const decimals = range === "Day" ? 2 : range === "Year" ? 0 : 1;
  const changePct = analytics?.changePercent ?? null;

  const primaryMeterNumber =
    dashboard?.sourceMeterNumber ?? dashboard?.meters[0]?.meterNumber ?? "No meters";
  const extraMeters =
    dashboard && dashboard.meterCount > 1 ? ` + ${dashboard.meterCount - 1} more` : "";

  return (
    <div className="space-y-6">
      <section className="panel flex flex-col justify-between gap-5 p-5 sm:flex-row sm:items-center sm:p-6">
        <div>
          <p className="eyebrow mb-2">{today}</p>
          {dashboard ? (
            <>
              <h1 className="text-2xl font-semibold tracking-tight text-foreground">
                Welcome, {dashboard.customerName}
              </h1>
              <p className="mt-1 flex items-center gap-1.5 text-sm text-muted-foreground">
                <MapPin className="size-3.5" />
                {dashboard.zoneName ? `${dashboard.zoneName} · ` : ""}Customer account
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
          {dashboard ? (
            <>
              <p className="text-xs text-muted-foreground">
                Last synced{" "}
                {dashboard.lastSyncedAt
                  ? formatDate(dashboard.lastSyncedAt, {
                      day: "2-digit",
                      month: "short",
                      hour: "2-digit",
                      minute: "2-digit",
                    })
                  : "—"}
              </p>
              <p className="mt-1 flex items-center gap-2 font-medium text-foreground">
                <Gauge className="size-4 text-primary" />
                {primaryMeterNumber}
                {extraMeters}
              </p>
              {dashboard.lastReadingSource && (
                <p className="mt-0.5 text-[11px] text-muted-foreground">
                  Source: {dashboard.lastReadingSource}
                </p>
              )}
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
        <StatCard
          label="Current consumption"
          value={dashboard ? dashboard.currentConsumptionKwh.toFixed(1) : "—"}
          unit={dashboard?.unit ?? "kWh"}
          icon={Zap}
          caption={
            dashboard?.latestReadingDate
              ? `Latest day: ${dashboard.latestDayConsumptionKwh.toFixed(1)} ${dashboard.unit} (${formatDate(dashboard.latestReadingDate)})`
              : "No recent readings available"
          }
          link={
            <Link
              className="inline-flex items-center gap-1 text-xs font-medium text-primary"
              to="/user/meter-data"
            >
              › Meter data
            </Link>
          }
        />
        <StatCard
          label="This month's bill"
          value={
            dashboard?.currentBillAmount != null
              ? formatCurrency(dashboard.currentBillAmount)
              : "—"
          }
          icon={FileText}
          caption={
            dashboard?.currentBillDueDate
              ? `Due ${formatDate(dashboard.currentBillDueDate)} · ${dashboard.currentBillStatus ?? "Pending"}`
              : "No bill available"
          }
          link={
            <Link
              className="inline-flex items-center gap-1 text-xs font-medium text-primary"
              to={
                dashboard?.currentBillId
                  ? `/user/bills/${dashboard.currentBillId}`
                  : "/user/bills"
              }
            >
              › Bill details
            </Link>
          }
        />
        <StatCard
          label="Outstanding balance"
          value={dashboard ? formatCurrency(dashboard.outstandingBalance) : "—"}
          icon={CreditCard}
          tone={dashboard && dashboard.outstandingBalance > 0 ? "alert" : "default"}
          caption={
            dashboard
              ? dashboard.unpaidBillCount === 0
                ? "All bills paid"
                : dashboard.unpaidBillCount === 1
                  ? "1 unpaid bill"
                  : `${dashboard.unpaidBillCount} unpaid bills`
              : "Total unpaid bills"
          }
          link={
            <Link
              className="inline-flex items-center gap-1 text-xs font-medium text-primary"
              to="/user/bills"
            >
              › Payment
            </Link>
          }
        />
        <StatCard
          label="Last payment"
          value={
            dashboard?.lastPaymentAmount != null
              ? formatCurrency(dashboard.lastPaymentAmount)
              : "—"
          }
          icon={Activity}
          caption={
            dashboard?.lastPaidOn
              ? `Paid on ${formatDate(dashboard.lastPaidOn)}`
              : "No payment recorded"
          }
          link={
            <Link
              className="inline-flex items-center gap-1 text-xs font-medium text-primary"
              to="/user/bills"
            >
              › Payment history
            </Link>
          }
        />
      </div>

      <ChartCard
        title="Consumption overview"
        description="Compare your current use with the previous period."
        controls={<TimeRangeToggle<TimeRange> value={range} onChange={setRange} />}
      >
        {analytics && hasChartData && (
          <div className="mb-5 flex flex-wrap items-end gap-x-8 gap-y-3">
            <div>
              <div className="eyebrow">Total</div>
              <div className="mt-1 flex items-baseline gap-1">
                <span className="num text-[20px] font-semibold tracking-[-0.02em]">
                  {analytics.totalCurrentKwh.toFixed(range === "Year" ? 0 : 1)}
                </span>
                <span className="num text-[12px] text-subtle-foreground">
                  {analytics.unit}
                </span>
              </div>
            </div>
            <div>
              <div className="eyebrow">
                {range === "Day"
                  ? "Avg / hour"
                  : range === "Year"
                    ? "Avg / month"
                    : "Avg / bucket"}
              </div>
              <div className="mt-1 flex items-baseline gap-1">
                <span className="num text-[20px] font-semibold tracking-[-0.02em]">
                  {analytics.averagePerBucketKwh.toFixed(range === "Day" ? 2 : 1)}
                </span>
                <span className="num text-[12px] text-subtle-foreground">
                  {analytics.unit}
                </span>
              </div>
            </div>
            <div>
              <div className="eyebrow">Peak</div>
              <div className="mt-1 flex items-baseline gap-1">
                <span className="num text-[20px] font-semibold tracking-[-0.02em]">
                  {analytics.peakLabel ?? "—"}
                </span>
                {analytics.peakKwh != null && (
                  <span className="num text-[12px] text-subtle-foreground">
                    {analytics.peakKwh.toFixed(decimals)} {analytics.unit}
                  </span>
                )}
              </div>
            </div>
            <div>
              <div className="eyebrow">vs previous</div>
              <div
                className={`num mt-1 text-[20px] font-semibold tracking-[-0.02em] ${
                  changePct == null
                    ? "text-muted-foreground"
                    : changePct > 0
                      ? "text-warning"
                      : "text-success"
                }`}
              >
                {changePct == null
                  ? "—"
                  : `${changePct >= 0 ? "+" : ""}${changePct.toFixed(1)}%`}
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

        <div
          className="h-[300px] w-full"
          role="img"
          aria-label={`${range} electricity consumption chart`}
        >
          {chartError ? (
            <EmptyState
              icon={AlertCircle}
              title="Consumption chart unavailable"
              description={chartError}
              className="h-full"
            />
          ) : hasChartData ? (
            <ResponsiveContainer width="100%" height="100%">
              <AreaChart data={series} margin={{ top: 8, right: 8, left: -18, bottom: 0 }}>
                <defs>
                  <linearGradient id="usage-fill" x1="0" y1="0" x2="0" y2="1">
                    <stop offset="0%" stopColor="var(--chart-1)" stopOpacity={0.18} />
                    <stop offset="95%" stopColor="var(--chart-1)" stopOpacity={0} />
                  </linearGradient>
                </defs>
                <CartesianGrid stroke="var(--chart-grid)" vertical={false} />
                <XAxis
                  dataKey="label"
                  tickLine={false}
                  axisLine={false}
                  dy={6}
                  tick={{ fill: "var(--subtle-foreground)", fontSize: 11 }}
                />
                <YAxis
                  tickLine={false}
                  axisLine={false}
                  tick={{ fill: "var(--subtle-foreground)", fontSize: 11 }}
                />
                <Tooltip
                  content={<ConsumptionTooltip />}
                  cursor={{ stroke: "var(--border-strong)", strokeWidth: 1 }}
                />
                <Area
                  type="monotone"
                  dataKey="previousKwh"
                  name="Previous"
                  stroke="var(--chart-4)"
                  strokeDasharray="4 4"
                  fill="none"
                  strokeWidth={1.5}
                  dot={false}
                  activeDot={false}
                />
                <Area
                  type="monotone"
                  dataKey="currentKwh"
                  name="Current"
                  stroke="var(--chart-1)"
                  fill="url(#usage-fill)"
                  strokeWidth={2}
                  dot={false}
                  activeDot={{
                    r: 4,
                    fill: "var(--card)",
                    stroke: "var(--chart-1)",
                    strokeWidth: 2,
                  }}
                />
              </AreaChart>
            </ResponsiveContainer>
          ) : (
            <EmptyState
              title={
                loadedRange !== range
                  ? "Loading consumption data…"
                  : "No consumption data"
              }
              description="No consumption readings are available for this period."
              className="h-full"
            />
          )}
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
