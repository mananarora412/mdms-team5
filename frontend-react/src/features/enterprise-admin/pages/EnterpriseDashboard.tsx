import { useCallback, useEffect, useMemo, useState } from "react";
import { useTranslation } from "react-i18next";
import { Link } from "react-router-dom";
import {
  AlertTriangle,
  ArrowRight,
  Building2,
  Gauge,
} from "lucide-react";

import {
  Button,
  ChartCard,
  EmptyState,
  PageHeader,
  Skeleton,
  StatCard,
  StatusBadge,
  TimeRangeToggle,
  type TimeRange,
} from "../../../shared/components";

import {
  getEnterpriseConsumptionHeatmap,
  getEnterpriseDashboardData,
  type EnterpriseHeatmapDto,
} from "../services/enterpriseDashboardService";
import {
  EnterpriseConsumptionHeatmap,
  type HeatmapPeriod,
} from "../components/EnterpriseConsumptionHeatmap";
import { EnterpriseConsumptionTooltip } from "../components/EnterpriseConsumptionTooltip";
import { EnterpriseZoneMap } from "../components/EnterpriseZoneMap";
import { formatChartDateRange } from "../../../shared/utils/chartContext";

import { formatLocalizedDate, formatLocalizedNumber, translateStatusLabel } from "../../../shared/i18n/format";
import type { EnterpriseDashboardPageDto } from "../services/enterpriseDashboardService";
import { useRealtimeInvalidation } from "../../../shared/realtime/useRealtimeInvalidation";
import { RealtimeEventTypes } from "../../../shared/types/realtime";
import {
  Bar,
  BarChart,
  CartesianGrid,
  Cell,
  LabelList,
  ResponsiveContainer,
  Tooltip,
  XAxis,
  YAxis,
} from "recharts";
export default function EnterpriseDashboard() {
  const { t, i18n } = useTranslation();
  const [dashboard, setDashboard] = useState<EnterpriseDashboardPageDto | null>(null);
  const [activeZoneIdx, setActiveZoneIdx] = useState<number | null>(null);
  const [period, setPeriod] = useState<TimeRange>("Month");
  const [heatmapPeriod, setHeatmapPeriod] = useState<HeatmapPeriod>("Month");
  const [heatmapData, setHeatmapData] = useState<EnterpriseHeatmapDto | null>(null);
  const [heatmapLoading, setHeatmapLoading] = useState(true);
  const [heatmapError, setHeatmapError] = useState<string | null>(null);

  const [loading, setLoading] = useState(true);
  const [error, setError] = useState<string | null>(null);

  const refreshDashboard = useCallback(async () => {
    try { setDashboard(await getEnterpriseDashboardData(period)); setError(null); }
    catch { setError(t("enterprise.dashboard.loadError")); }
  }, [period, t]);
  useRealtimeInvalidation({ eventTypes: [RealtimeEventTypes.ReadingIngested, RealtimeEventTypes.AlertCreated, RealtimeEventTypes.AlertLifecycleChanged], onInvalidate: refreshDashboard });

  useEffect(() => {
    const fetchDashboardData = async () => {
      try {
        setLoading(true);
        setError(null);

        setDashboard(await getEnterpriseDashboardData(period));
      } catch (err) {
        console.error("Failed to load Enterprise Dashboard:", err);
        setError(t("enterprise.dashboard.loadError"));
      } finally {
        setLoading(false);
      }
    };

    fetchDashboardData();
  }, [period, t]);

  useEffect(() => {
    let active = true;
    const fetchHeatmap = async () => {
      try {
        setHeatmapLoading(true);
        setHeatmapError(null);
        const data = await getEnterpriseConsumptionHeatmap(heatmapPeriod);
        if (active) {
          setHeatmapData(data);
        }
      } catch (err) {
        console.error("Failed to load zone consumption heat-map:", err);
        if (active) {
          setHeatmapError(t("heatmap.errorDesc"));
        }
      } finally {
        if (active) {
          setHeatmapLoading(false);
        }
      }
    };

    void fetchHeatmap();
    return () => {
      active = false;
    };
  }, [heatmapPeriod, t]);

  const zoneChartData = useMemo(
    () => (dashboard?.zoneComparison.zones ?? []).map((zone) => ({
      zoneId: zone.zoneId,
      zone: zone.zoneName,
      meterCount: zone.meterCount,
      current: zone.currentTotalKwh,
      previous: zone.previousTotalKwh,
      changePct: zone.changePercent ?? 0,
    })),
    [dashboard],
  );
  const criticalAlerts = dashboard?.recentCriticalAlerts ?? [];
  const currentComparisonPeriod = formatChartDateRange(
    dashboard?.zoneComparison.from,
    dashboard?.zoneComparison.to,
    i18n.language,
  );
  const previousComparisonPeriod = formatChartDateRange(
    dashboard?.zoneComparison.previousFrom,
    dashboard?.zoneComparison.previousTo,
    i18n.language,
  );

  if (loading) {
    return (
      <div className="space-y-6">
        <PageHeader
          eyebrow={t("pages.enterpriseOverview")}
          title={t("pages.enterpriseDashboard")}
          subtitle={t("pages.enterpriseDashboardSubtitle")}
        />

        <div className="grid grid-cols-1 gap-4 md:grid-cols-3">
          {Array.from({ length: 3 }).map((_, index) => (
            <div key={index} className="panel space-y-4 p-4">
              <div className="flex items-center gap-2">
                <Skeleton className="size-6 rounded-md" />
                <Skeleton className="h-3.5 w-24" />
              </div>
              <Skeleton className="h-7 w-20" />
              <Skeleton className="h-3 w-28" />
            </div>
          ))}
        </div>

        <div className="panel space-y-4 p-5">
          <div className="space-y-1.5">
            <Skeleton className="h-4 w-48" />
            <Skeleton className="h-3.5 w-64" />
          </div>
          <Skeleton className="h-[264px] w-full rounded-lg" />
        </div>
        <EnterpriseZoneMap zones={[]} unit="kWh" periodLabel={null} loading />
      </div>
    );
  }

  if (error) {
    return (
      <div className="space-y-6">
        <PageHeader
          eyebrow={t("pages.enterpriseOverview")}
          title={t("pages.enterpriseDashboard")}
          subtitle={t("pages.enterpriseDashboardSubtitle")}
        />

        <div className="panel">
          <EmptyState
            icon={AlertTriangle}
            title={t("enterprise.dashboard.unableToLoad")}
            description={error}
          />
        </div>
      </div>
    );
  }

  return (
    <div className="space-y-6">
      <PageHeader
        eyebrow="Enterprise Overview"
        title="Enterprise Dashboard"
        subtitle="Monitor distribution zones, smart meters, average consumption, and critical alerts."
      />

      {/* 3 Required StatCards per §3.8 */}
      <div className="grid grid-cols-1 gap-4 md:grid-cols-3">
        <StatCard
          label={t("enterprise.dashboard.totalZones")}
          value={formatLocalizedNumber(dashboard?.totalZones ?? 0, undefined, i18n.language)}
          icon={Building2}
          caption={t("enterprise.dashboard.activeZonesCaption", {
            count: dashboard?.activeZones ?? 0,
          })}
        />

        <StatCard
          label={t("enterprise.dashboard.totalMeters")}
          value={formatLocalizedNumber(dashboard?.totalMeters ?? 0, undefined, i18n.language)}
          icon={Gauge}
          caption={t("enterprise.dashboard.activeMetersCaption", {
            count: dashboard?.activeMeters ?? 0,
          })}
        />

        <StatCard
          label={t("enterprise.dashboard.criticalAlerts")}
          value={formatLocalizedNumber(dashboard?.totalCriticalAlerts ?? 0, undefined, i18n.language)}
          icon={AlertTriangle}
          tone="alert"
          caption={t("enterprise.dashboard.openAlertsCaption", {
            count: dashboard?.openCriticalAlerts ?? 0,
          })}
        />
      </div>

      {/* Average Consumption per Zone (ZoneConsumptionChart pattern) */}
      <ChartCard
        title={t("enterprise.dashboard.consumptionByZone")}
        description={`Average per meter (${t("meters.unitKwh")})`}
        controls={<TimeRangeToggle options={["Week", "Month", "Year"]} value={period} onChange={setPeriod} />}
      >
        {zoneChartData.length > 0 ? (
          <div className="flex flex-col gap-6 xl:flex-row">
            <div className="min-w-0 flex-1">
              <div className="mb-3 flex flex-wrap items-center gap-4 text-[11.5px] text-muted-foreground">
                <span className="flex items-center gap-1.5">
                  <span className="size-2 rounded-[3px] bg-chart-2" />{" "}
                  {formatChartDateRange(dashboard?.zoneComparison.from, dashboard?.zoneComparison.to, i18n.language)
                    ? `${t("common.current")} (${formatChartDateRange(dashboard?.zoneComparison.from, dashboard?.zoneComparison.to, i18n.language)})`
                    : t("enterprise.dashboard.thisPeriod", {
                        period: t(`common.${period.toLowerCase()}`, { defaultValue: period }).toLowerCase(),
                      })}
                </span>
                <span className="flex items-center gap-1.5">
                  <span className="size-2 rounded-[3px] bg-chart-5" />{" "}
                  {formatChartDateRange(dashboard?.zoneComparison.previousFrom, dashboard?.zoneComparison.previousTo, i18n.language)
                    ? `${t("common.previous")} (${formatChartDateRange(dashboard?.zoneComparison.previousFrom, dashboard?.zoneComparison.previousTo, i18n.language)})`
                    : t("common.previous")}
                </span>
              </div>

              <div className="h-[264px]">
                <ResponsiveContainer width="100%" height="100%">
                  <BarChart
                    data={zoneChartData}
                    barGap={4}
                    barCategoryGap="30%"
                    margin={{ top: 22, right: 4, left: -12, bottom: 0 }}
                    onMouseMove={(state) =>
                      setActiveZoneIdx(
                        typeof state?.activeTooltipIndex === "number"
                          ? state.activeTooltipIndex
                          : null,
                      )
                    }
                    onMouseLeave={() => setActiveZoneIdx(null)}
                  >
                    <CartesianGrid vertical={false} stroke="var(--chart-grid)" />
                    <XAxis
                      dataKey="zone"
                      tickLine={false}
                      axisLine={false}
                      dy={8}
                      tick={{
                        fill: "var(--muted-foreground)",
                        fontSize: 12,
                        fontWeight: 500,
                      }}
                    />
                    <YAxis
                      tickLine={false}
                      axisLine={false}
                      width={62}
                      unit={` ${t("meters.unitKwh")}`}
                      tick={{ fill: "var(--subtle-foreground)", fontSize: 11 }}
                    />
                    <Tooltip
                      cursor={{ fill: "var(--surface-hover)", opacity: 0.6 }}
                      content={
                        <EnterpriseConsumptionTooltip
                          currentLabel={currentComparisonPeriod ? `${t("common.current")} (${currentComparisonPeriod})` : undefined}
                          previousLabel={previousComparisonPeriod ? `${t("common.previous")} (${previousComparisonPeriod})` : undefined}
                        />
                      }
                    />
                    <Bar
                      dataKey="previous"
                      radius={[4, 4, 1, 1]}
                      maxBarSize={30}
                    >
                      {zoneChartData.map((d, i) => (
                        <Cell
                          key={d.zone}
                          fill="var(--chart-5)"
                          fillOpacity={
                            activeZoneIdx === null || activeZoneIdx === i
                              ? 1
                              : 0.5
                          }
                        />
                      ))}
                    </Bar>
                    <Bar
                      dataKey="current"
                      radius={[4, 4, 1, 1]}
                      maxBarSize={30}
                    >
                      {zoneChartData.map((d, i) => (
                        <Cell
                          key={d.zone}
                          fill="var(--chart-2)"
                          fillOpacity={
                            activeZoneIdx === null || activeZoneIdx === i
                              ? 1
                              : 0.4
                          }
                        />
                      ))}
                      <LabelList
                        dataKey="current"
                        position="top"
                        offset={8}
                        style={{
                          fill: "var(--foreground)",
                          fontSize: 11.5,
                          fontWeight: 600,
                        }}
                      />
                    </Bar>
                  </BarChart>
                </ResponsiveContainer>
              </div>
            </div>

            <ul className="grid grid-cols-2 gap-x-6 gap-y-1 xl:w-[220px] xl:grid-cols-1 xl:border-l xl:border-border xl:pl-6">
              {zoneChartData.map((d, i) => (
                <li
                  key={d.zone}
                  onMouseEnter={() => setActiveZoneIdx(i)}
                  onMouseLeave={() => setActiveZoneIdx(null)}
                  className={`-mx-2 rounded-lg px-2 py-2 transition-soft ${
                    activeZoneIdx === i ? "bg-surface-hover" : ""
                  }`}
                >
                  <div className="flex items-baseline justify-between gap-2">
                    <span className="text-[13px] font-medium text-foreground">
                      {d.zone}
                    </span>
                    <span className="num text-[13px] font-semibold text-foreground">
                      {formatLocalizedNumber(d.current, undefined, i18n.language)}
                      <span className="ml-0.5 text-[11px] font-normal text-subtle-foreground">
                        {t("meters.unitKwh")}
                      </span>
                    </span>
                  </div>
                  <div className="num mt-0.5 flex items-center justify-between gap-2 text-[11.5px] text-muted-foreground">
                    <span>{t("heatmap.metersLabel", { count: d.meterCount })}</span>
                    <span>
                      {d.changePct >= 0 ? "+" : ""}
                      {formatLocalizedNumber(d.changePct, { minimumFractionDigits: 1, maximumFractionDigits: 1 }, i18n.language)}%
                    </span>
                  </div>
                </li>
              ))}
            </ul>
          </div>
        ) : (
          <EmptyState
            title={t("enterprise.dashboard.noZoneDataTitle")}
            description={t("enterprise.dashboard.noZoneDataDesc")}
          />
        )}
      </ChartCard>

      <EnterpriseConsumptionHeatmap
        period={heatmapPeriod}
        onPeriodChange={setHeatmapPeriod}
        heatmap={heatmapData}
        loading={heatmapLoading}
        error={heatmapError}
      />

      <EnterpriseZoneMap
        zones={dashboard?.zoneMap?.zones ?? []}
        unit={dashboard?.zoneMap?.unit ?? t("meters.unitKwh")}
        periodLabel={dashboard?.zoneMap?.currentPeriodLabel ?? t("enterprise.dashboard.currentMonth")}
        error={dashboard?.zoneMapError}
      />

      {/* Recent Critical Alerts (§3.8) */}
      <ChartCard
        title={t("enterprise.dashboard.recentCriticalAlerts")}
        description={t("enterprise.dashboard.recentCriticalAlertsDesc")}
        actions={
          <Button asChild variant="outline" size="sm">
            <Link to="/enterprise/alerts">
              {t("enterprise.dashboard.viewAllAlerts")}
              <ArrowRight className="ml-1.5 size-3.5" />
            </Link>
          </Button>
        }
      >
        {criticalAlerts.length > 0 ? (
          <div className="space-y-2.5">
            {criticalAlerts.slice(0, 5).map((alert) => {
              return (
                <div
                  key={alert.alertId}
                  className="grid grid-cols-1 gap-3 rounded-xl border border-border bg-surface/50 p-4 transition-soft hover:border-border-strong hover:bg-surface-hover sm:grid-cols-[1fr_auto] sm:items-center"
                >
                  <div className="min-w-0">
                    <div className="flex flex-wrap items-center gap-2">
                      <span className="text-[13.5px] font-semibold text-foreground">
                        {alert.title || t("enterprise.dashboard.criticalAlertFallback")}
                      </span>
                      <StatusBadge status="Critical" size="sm" />
                      <StatusBadge
                        tone={
                          alert.status?.toLowerCase() === "open"
                            ? "danger"
                            : "success"
                        }
                        size="sm"
                      >
                        <span className="capitalize">{translateStatusLabel(alert.status ?? "", t)}</span>
                      </StatusBadge>
                    </div>
                    <p className="mt-1 text-xs text-muted-foreground">
                      {alert.description || t("enterprise.dashboard.criticalEventFallback")}
                    </p>
                  </div>

                  <div className="flex flex-wrap items-center gap-4 text-xs text-muted-foreground sm:justify-end">
                      <span>{alert.zoneName}</span>
                    {alert.meterNumber && (
                      <span className="font-mono text-foreground">
                        {alert.meterNumber}
                      </span>
                    )}
                    {alert.createdAt && (
                      <span className="num">
                        {formatLocalizedDate(
                          alert.createdAt,
                          { day: "2-digit", month: "short" },
                          i18n.language,
                        )}
                      </span>
                    )}
                  </div>
                </div>
              );
            })}
          </div>
        ) : (
          <EmptyState
            icon={AlertTriangle}
            title={t("enterprise.dashboard.noCriticalAlertsTitle")}
            description={t("enterprise.dashboard.noCriticalAlertsDesc")}
          />
        )}
      </ChartCard>
    </div>
  );
}
