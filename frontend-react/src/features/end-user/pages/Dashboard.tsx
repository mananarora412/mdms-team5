import { useCallback, useEffect, useState } from "react";
import { useTranslation } from "react-i18next";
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
import { RealtimeEventTypes, useRealtimeInvalidation } from "../../../shared/realtime";
import { formatLocalizedDate, formatLocalizedNumber, translateStatusLabel } from "../../../shared/i18n/format";
import { formatChartDateRange, formatGranularityLabel } from "../../../shared/utils/chartContext";
import { isApiError } from "../../../shared/types/api";
import { ConsumptionTooltip } from "../components/ConsumptionTooltip";
import { getConsumptionAnalytics, getEndUserDashboard } from "../services/endUserService";
import type { ConsumptionAnalytics, EndUserDashboard } from "../types/endUser";
import { formatCurrency, formatDate } from "../utils";

export default function Dashboard() {
  const { t, i18n } = useTranslation();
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
          isApiError(error) ? error.message : t("endUser.dashboard.loadError"),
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
          isApiError(error) ? error.message : t("endUser.dashboard.chartLoadError"),
        );
      })
      .finally(() => {
        if (!cancelled) setLoadedRange(range);
      });

    return () => {
      cancelled = true;
    };
  }, [userId, range]);

  const refreshLiveDashboard = useCallback(async () => {
    if (!userId) return;
    const [nextDashboard, nextAnalytics] = await Promise.all([
      getEndUserDashboard(userId),
      getConsumptionAnalytics({ userId, timeRange: range }),
    ]);
    setDashboardError(null);
    setDashboard(nextDashboard);
    setChartError(null);
    setAnalytics(nextAnalytics);
    setLoadedRange(range);
  }, [userId, range]);

  useRealtimeInvalidation({
    eventTypes: [
      RealtimeEventTypes.ReadingIngested,
      RealtimeEventTypes.BillGenerated,
      RealtimeEventTypes.BillOverdue,
      RealtimeEventTypes.PaymentCompleted,
    ],
    onInvalidate: refreshLiveDashboard,
    enabled: Boolean(userId),
    debounceMs: 600,
  });

  if (dashboardError) {
    return (
      <div className="panel">
        <EmptyState
          icon={AlertCircle}
          title={t("endUser.dashboard.unableToLoad")}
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
                      isApiError(err) ? err.message : t("endUser.dashboard.loadError"),
                    ),
                  );
              }}
            >
              {t("common.retry")}
            </Button>
          }
        />
      </div>
    );
  }

  const today = formatLocalizedDate(
    new Date(),
    {
      weekday: "long",
      day: "numeric",
      month: "long",
      year: "numeric",
    },
    i18n.language,
  );

  const series = analytics?.points ?? [];
  const hasChartData = Boolean(analytics?.hasData && series.length > 0);
  const decimals = range === "Day" ? 2 : range === "Year" ? 0 : 1;
  const changePct = analytics?.changePercent ?? null;
  const currentRangeLabel = formatChartDateRange(analytics?.from, analytics?.to, i18n.language);
  const previousRangeLabel = formatChartDateRange(
    analytics?.previousFrom,
    analytics?.previousTo,
    i18n.language,
  );
  const chartDescription = analytics
    ? `${formatGranularityLabel(analytics.granularity)} (${analytics.unit})`
    : t("endUser.dashboard.consumptionOverviewDesc");
  const currentLegendLabel = currentRangeLabel
    ? `${t("common.current")} (${currentRangeLabel})`
    : t("common.current");
  const previousLegendLabel = previousRangeLabel
    ? `${t("common.previous")} (${previousRangeLabel})`
    : t("common.previous");

  const primaryMeterNumber =
    dashboard?.sourceMeterNumber ?? dashboard?.meters[0]?.meterNumber ?? t("endUser.dashboard.noMeters");
  const extraMeters =
    dashboard && dashboard.meterCount > 1
      ? ` ${t("endUser.dashboard.moreMeters", { count: dashboard.meterCount - 1 })}`
      : "";

  return (
    <div className="space-y-6">
      <section className="panel flex flex-col justify-between gap-5 p-5 sm:flex-row sm:items-center sm:p-6">
        <div>
          <p className="eyebrow mb-2">{today}</p>
          {dashboard ? (
            <>
              <h1 className="text-2xl font-semibold tracking-tight text-foreground">
                {t("endUser.dashboard.welcome", { name: dashboard.customerName })}
              </h1>
              <p className="mt-1 flex items-center gap-1.5 text-sm text-muted-foreground">
                <MapPin className="size-3.5" />
                {dashboard.zoneName
                  ? t("endUser.dashboard.zoneCustomerAccount", { zone: dashboard.zoneName })
                  : t("endUser.dashboard.customerAccount")}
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
              <div className="flex items-center justify-between gap-2 text-xs text-muted-foreground">
                <span>
                  {t("endUser.dashboard.lastSynced", {
                    time: dashboard.lastSyncedAt
                      ? formatDate(dashboard.lastSyncedAt, {
                          day: "2-digit",
                          month: "short",
                          hour: "2-digit",
                          minute: "2-digit",
                        })
                      : "—",
                  })}
                </span>
                <span className="inline-flex items-center gap-1 rounded-full bg-primary-soft px-2 py-0.5 text-[10px] font-medium text-primary">
                  <span className="size-1.5 animate-pulse rounded-full bg-primary" />
                  {t("endUser.dashboard.liveBadge")}
                </span>
              </div>
              <p className="mt-1 flex items-center gap-2 font-medium text-foreground">
                <Gauge className="size-4 text-primary" />
                {primaryMeterNumber}
                {extraMeters}
              </p>
              {dashboard.lastReadingSource && (
                <p className="mt-0.5 text-[11px] text-muted-foreground">
                  {t("endUser.dashboard.source", { source: dashboard.lastReadingSource })}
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
          label={t("endUser.dashboard.currentConsumption")}
          value={
            dashboard
              ? formatLocalizedNumber(
                  dashboard.currentConsumptionKwh,
                  { minimumFractionDigits: 1, maximumFractionDigits: 1 },
                  i18n.language,
                )
              : "—"
          }
          unit={dashboard?.unit ?? t("meters.unitKwh")}
          icon={Zap}
          caption={
            dashboard?.latestReadingDate
              ? t("endUser.dashboard.latestDayCaption", {
                  value: formatLocalizedNumber(
                    dashboard.latestDayConsumptionKwh,
                    { minimumFractionDigits: 1, maximumFractionDigits: 1 },
                    i18n.language,
                  ),
                  unit: dashboard.unit,
                  date: formatDate(dashboard.latestReadingDate),
                })
              : t("endUser.dashboard.noRecentReadings")
          }
          link={
            <Link
              className="inline-flex items-center gap-1 text-xs font-medium text-primary"
              to="/user/meter-data"
            >
              › {t("nav.items.Meter Data")}
            </Link>
          }
        />
        <StatCard
          label={t("endUser.dashboard.thisMonthsBill")}
          value={
            dashboard?.currentBillAmount != null
              ? formatCurrency(dashboard.currentBillAmount, dashboard.currency)
              : "—"
          }
          icon={FileText}
          caption={
            dashboard?.currentBillDueDate
              ? t("endUser.dashboard.billDueCaption", {
                  date: formatDate(dashboard.currentBillDueDate),
                  status: translateStatusLabel(dashboard.currentBillStatus ?? "Pending", t),
                })
              : t("endUser.dashboard.noBillAvailable")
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
              › {t("endUser.dashboard.billDetailsLink")}
            </Link>
          }
        />
        <StatCard
          label={t("endUser.dashboard.outstandingBalance")}
          value={dashboard ? formatCurrency(dashboard.outstandingBalance, dashboard.currency) : "—"}
          icon={CreditCard}
          tone={dashboard && dashboard.outstandingBalance > 0 ? "alert" : "default"}
          caption={
            dashboard
              ? dashboard.unpaidBillCount === 0
                ? t("endUser.dashboard.allBillsPaid")
                : t("endUser.dashboard.unpaidBillsCount", { count: dashboard.unpaidBillCount })
              : t("endUser.dashboard.totalUnpaidBills")
          }
          link={
            <Link
              className="inline-flex items-center gap-1 text-xs font-medium text-primary"
              to="/user/bills"
            >
              › {t("endUser.dashboard.paymentLink")}
            </Link>
          }
        />
        <StatCard
          label={t("endUser.dashboard.lastPayment")}
          value={
            dashboard?.lastPaymentAmount != null
              ? formatCurrency(dashboard.lastPaymentAmount, dashboard.currency)
              : "—"
          }
          icon={Activity}
          caption={
            dashboard?.lastPaidOn
              ? t("endUser.dashboard.paidOn", { date: formatDate(dashboard.lastPaidOn) })
              : t("endUser.dashboard.noPaymentRecorded")
          }
          link={
            <Link
              className="inline-flex items-center gap-1 text-xs font-medium text-primary"
              to="/user/bills?tab=history"
            >
              › {t("endUser.dashboard.paymentHistoryLink")}
            </Link>
          }
        />
      </div>

      <ChartCard
        title={t("endUser.dashboard.consumptionOverview")}
        description={chartDescription}
        controls={<TimeRangeToggle<TimeRange> value={range} onChange={setRange} />}
      >
        {analytics && hasChartData && (
          <div className="mb-5 flex flex-wrap items-end gap-x-8 gap-y-3">
            <div>
              <div className="eyebrow">{t("common.total")}</div>
              <div className="mt-1 flex items-baseline gap-1">
                <span className="num text-[20px] font-semibold tracking-[-0.02em]">
                  {formatLocalizedNumber(
                    analytics.totalCurrentKwh,
                    {
                      minimumFractionDigits: range === "Year" ? 0 : 1,
                      maximumFractionDigits: range === "Year" ? 0 : 1,
                    },
                    i18n.language,
                  )}
                </span>
                <span className="num text-[12px] text-subtle-foreground">
                  {analytics.unit}
                </span>
              </div>
            </div>
            <div>
              <div className="eyebrow">
                {range === "Day"
                  ? t("endUser.dashboard.avgPerHour")
                  : range === "Year"
                    ? t("endUser.dashboard.avgPerMonth")
                    : t("endUser.dashboard.avgPerBucket")}
              </div>
              <div className="mt-1 flex items-baseline gap-1">
                <span className="num text-[20px] font-semibold tracking-[-0.02em]">
                  {formatLocalizedNumber(
                    analytics.averagePerBucketKwh,
                    {
                      minimumFractionDigits: range === "Day" ? 2 : 1,
                      maximumFractionDigits: range === "Day" ? 2 : 1,
                    },
                    i18n.language,
                  )}
                </span>
                <span className="num text-[12px] text-subtle-foreground">
                  {analytics.unit}
                </span>
              </div>
            </div>
            <div>
              <div className="eyebrow">{t("endUser.dashboard.peak")}</div>
              <div className="mt-1 flex items-baseline gap-1">
                <span className="num text-[20px] font-semibold tracking-[-0.02em]">
                  {analytics.peakLabel ?? "—"}
                </span>
                {analytics.peakKwh != null && (
                  <span className="num text-[12px] text-subtle-foreground">
                    {formatLocalizedNumber(
                      analytics.peakKwh,
                      { minimumFractionDigits: decimals, maximumFractionDigits: decimals },
                      i18n.language,
                    )}{" "}
                    {analytics.unit}
                  </span>
                )}
              </div>
            </div>
            <div>
              <div className="eyebrow">
                {previousRangeLabel ? `vs. ${previousRangeLabel}` : t("endUser.dashboard.vsPrevious")}
              </div>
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
                  : `${changePct > 0 ? "↑ " : changePct < 0 ? "↓ " : ""}${formatLocalizedNumber(Math.abs(changePct), { minimumFractionDigits: 1, maximumFractionDigits: 1 }, i18n.language)}%`}
              </div>
            </div>
            <div className="ml-auto hidden items-center gap-4 text-[11.5px] text-muted-foreground md:flex">
              <span className="flex items-center gap-1.5">
                <span className="h-0.5 w-3 rounded-full bg-chart-1" /> {currentLegendLabel}
              </span>
              <span className="flex items-center gap-1.5">
                <span className="w-3 border-t border-dashed border-chart-4" /> {previousLegendLabel}
              </span>
            </div>
          </div>
        )}

        <div
          className="h-[300px] w-full"
          role="img"
          aria-label={t("endUser.dashboard.consumptionChartAria", {
            range: t(`common.${range.toLowerCase()}`, { defaultValue: range }),
          })}
        >
          {chartError ? (
            <EmptyState
              icon={AlertCircle}
              title={t("endUser.dashboard.chartUnavailable")}
              description={chartError}
              className="h-full"
            />
          ) : hasChartData ? (
            <ResponsiveContainer width="100%" height="100%">
              <AreaChart data={series} margin={{ top: 8, right: 8, left: 0, bottom: 0 }}>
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
                  width={58}
                  unit={` ${analytics?.unit ?? "kWh"}`}
                  tick={{ fill: "var(--subtle-foreground)", fontSize: 11 }}
                />
                <Tooltip
                  content={
                    <ConsumptionTooltip
                      currentLabel={currentLegendLabel}
                      previousLabel={previousLegendLabel}
                    />
                  }
                  cursor={{ stroke: "var(--border-strong)", strokeWidth: 1 }}
                />
                <Area
                  type="monotone"
                  dataKey="previousKwh"
                  name={t("common.previous")}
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
                  name={t("common.current")}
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
                  ? t("endUser.dashboard.loadingConsumption")
                  : t("endUser.dashboard.noConsumptionData")
              }
              description={t("endUser.dashboard.noConsumptionReadings")}
              className="h-full"
            />
          )}
        </div>
      </ChartCard>

      <section aria-label={t("endUser.dashboard.quickActions")} className="space-y-3">
        <h2 className="text-sm font-semibold text-foreground">{t("endUser.dashboard.quickActions")}</h2>
        <div className="grid gap-3 sm:grid-cols-2 xl:grid-cols-4">
          {[
            { label: t("endUser.dashboard.payBill"), to: "/user/bills" },
            { label: t("endUser.dashboard.viewBillHistory"), to: "/user/bills" },
            { label: t("endUser.dashboard.viewDetailedUsage"), to: "/user/meter-data" },
            { label: t("endUser.dashboard.manageNotifications"), to: "/user/alerts" },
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
