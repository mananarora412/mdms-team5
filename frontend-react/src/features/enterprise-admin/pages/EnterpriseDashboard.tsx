import { useEffect, useMemo, useState } from "react";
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

import type { EnterpriseDashboardPageDto } from "../services/enterpriseDashboardService";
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
  const [dashboard, setDashboard] = useState<EnterpriseDashboardPageDto | null>(null);
  const [activeZoneIdx, setActiveZoneIdx] = useState<number | null>(null);
  const [period, setPeriod] = useState<TimeRange>("Month");
  const [heatmapPeriod, setHeatmapPeriod] = useState<HeatmapPeriod>("Month");
  const [heatmapData, setHeatmapData] = useState<EnterpriseHeatmapDto | null>(null);
  const [heatmapLoading, setHeatmapLoading] = useState(true);
  const [heatmapError, setHeatmapError] = useState<string | null>(null);

  const [loading, setLoading] = useState(true);
  const [error, setError] = useState<string | null>(null);

  useEffect(() => {
    const fetchDashboardData = async () => {
      try {
        setLoading(true);
        setError(null);

        setDashboard(await getEnterpriseDashboardData(period));
      } catch (err) {
        console.error("Failed to load Enterprise Dashboard:", err);
        setError("Unable to load dashboard data. Please check the API server.");
      } finally {
        setLoading(false);
      }
    };

    fetchDashboardData();
  }, [period]);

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
          setHeatmapError("Unable to load zone consumption heat-map data.");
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
  }, [heatmapPeriod]);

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

  if (loading) {
    return (
      <div className="space-y-6">
        <PageHeader
          eyebrow="Enterprise Overview"
          title="Enterprise Dashboard"
          subtitle="Monitor distribution zones, smart meters, average consumption, and critical alerts."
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
          eyebrow="Enterprise Overview"
          title="Enterprise Dashboard"
          subtitle="Monitor distribution zones, smart meters, average consumption, and critical alerts."
        />

        <div className="panel">
          <EmptyState
            icon={AlertTriangle}
            title="Unable to load dashboard data"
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
          label="Total Zones"
          value={dashboard?.totalZones ?? 0}
          icon={Building2}
          caption={`${dashboard?.activeZones ?? 0} active distribution zones`}
        />

        <StatCard
          label="Total Meters"
          value={dashboard?.totalMeters ?? 0}
          icon={Gauge}
          caption={`${dashboard?.activeMeters ?? 0} active across all zones`}
        />

        <StatCard
          label="Critical Alerts"
          value={dashboard?.totalCriticalAlerts ?? 0}
          icon={AlertTriangle}
          tone="alert"
          caption={`${dashboard?.openCriticalAlerts ?? 0} currently open`}
        />
      </div>

      {/* Average Consumption per Zone (ZoneConsumptionChart pattern) */}
      <ChartCard
        title="Consumption by zone"
        description={`Current vs previous ${period.toLowerCase()} period · ${dashboard?.zoneComparison.from ?? ""} to ${dashboard?.zoneComparison.to ?? ""}`}
        controls={<TimeRangeToggle options={["Week", "Month", "Year"]} value={period} onChange={setPeriod} />}
      >
        {zoneChartData.length > 0 ? (
          <div className="flex flex-col gap-6 xl:flex-row">
            <div className="min-w-0 flex-1">
              <div className="mb-3 flex flex-wrap items-center gap-4 text-[11.5px] text-muted-foreground">
                <span className="flex items-center gap-1.5">
                  <span className="size-2 rounded-[3px] bg-chart-2" /> This period
                </span>
                <span className="flex items-center gap-1.5">
                  <span className="size-2 rounded-[3px] bg-chart-5" /> Previous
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
                      width={44}
                      tick={{ fill: "var(--subtle-foreground)", fontSize: 11 }}
                    />
                    <Tooltip
                      cursor={{ fill: "var(--surface-hover)", opacity: 0.6 }}
                      content={<EnterpriseConsumptionTooltip />}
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
                      {d.current}
                      <span className="ml-0.5 text-[11px] font-normal text-subtle-foreground">
                        kWh
                      </span>
                    </span>
                  </div>
                  <div className="num mt-0.5 flex items-center justify-between gap-2 text-[11.5px] text-muted-foreground">
                    <span>{d.meterCount} meters</span>
                    <span>
                      {d.changePct >= 0 ? "+" : ""}
                      {d.changePct.toFixed(1)}%
                    </span>
                  </div>
                </li>
              ))}
            </ul>
          </div>
        ) : (
          <EmptyState
            title="No zone consumption data"
            description="Average consumption per zone will appear here once readings are available."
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
        unit={dashboard?.zoneMap?.unit ?? "kWh"}
        periodLabel={dashboard?.zoneMap?.currentPeriodLabel ?? "Current month"}
        error={dashboard?.zoneMapError}
      />

      {/* Recent Critical Alerts (§3.8) */}
      <ChartCard
        title="Recent Critical Alerts"
        description="Latest critical severity incidents across all distribution zones"
        actions={
          <Button asChild variant="outline" size="sm">
            <Link to="/enterprise/alerts">
              View all alerts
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
                        {alert.title || "Critical Alert"}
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
                        <span className="capitalize">{alert.status}</span>
                      </StatusBadge>
                    </div>
                    <p className="mt-1 text-xs text-muted-foreground">
                      {alert.description || "Critical meter event detected."}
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
                        {new Date(alert.createdAt).toLocaleDateString("en-IN", {
                          day: "2-digit",
                          month: "short",
                        })}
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
            title="No critical alerts"
            description="There are no critical alerts reported across any zone."
          />
        )}
      </ChartCard>
    </div>
  );
}
