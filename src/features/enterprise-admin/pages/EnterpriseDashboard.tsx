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
  ChartTooltipCard,
  EmptyState,
  PageHeader,
  Skeleton,
  StatCard,
  StatusBadge,
} from "../../../shared/components";

import API from "../../../services/http";

import {
  Bar,
  BarChart,
  CartesianGrid,
  Cell,
  LabelList,
  ReferenceLine,
  ResponsiveContainer,
  Tooltip,
  XAxis,
  YAxis,
} from "recharts";

interface Zone {
  id: string;
  zoneId: number;
  zoneName: string;
  location: string;
  status: string;
  adminUserId?: number;
}

interface Meter {
  id: string;
  meterId: number;
  zoneId: number;
  status: string;
  lastReading?: number;
}

interface Alert {
  id: string;
  alertId: number;
  zoneId: number;
  meterNumber?: string;
  title?: string;
  description?: string;
  severity: string;
  status: string;
  createdAt?: string;
}

interface ConsumptionSeries {
  id: string;
  scope: string;
  scopeId: number;
  zoneId?: number;
  timeRange: string;
  label: string;
  currentKwh: number;
  previousKwh?: number;
}

export default function EnterpriseDashboard() {
  const [zones, setZones] = useState<Zone[]>([]);
  const [meters, setMeters] = useState<Meter[]>([]);
  const [alerts, setAlerts] = useState<Alert[]>([]);
  const [consumption, setConsumption] = useState<ConsumptionSeries[]>([]);
  const [activeZoneIdx, setActiveZoneIdx] = useState<number | null>(null);

  const [loading, setLoading] = useState(true);
  const [error, setError] = useState<string | null>(null);

  useEffect(() => {
    const fetchDashboardData = async () => {
      try {
        setLoading(true);

        const [
          zonesResponse,
          metersResponse,
          alertsResponse,
          consumptionResponse,
        ] = await Promise.all([
          API.get("/zones"),
          API.get("/meters"),
          API.get("/alerts"),
          API.get("/consumptionSeries?scope=zone&timeRange=Month"),
        ]);

        setZones(zonesResponse.data);
        setMeters(metersResponse.data);
        setAlerts(alertsResponse.data);
        setConsumption(consumptionResponse.data);
      } catch (err) {
        console.error("Failed to load Enterprise Dashboard:", err);
        setError("Unable to load dashboard data. Please check the API server.");
      } finally {
        setLoading(false);
      }
    };

    fetchDashboardData();
  }, []);

  const activeZones = zones.filter(
    (zone) => zone.status?.toLowerCase() === "active",
  ).length;

  const activeMeters = meters.filter(
    (meter) => meter.status?.toLowerCase() === "active",
  ).length;

  const criticalAlerts = useMemo(
    () =>
      alerts
        .filter((alert) => alert.severity?.toLowerCase() === "critical")
        .sort((a, b) =>
          (b.createdAt ?? "").localeCompare(a.createdAt ?? ""),
        ),
    [alerts],
  );

  const openCriticalCount = criticalAlerts.filter(
    (alert) => alert.status?.toLowerCase() === "open",
  ).length;

  const zoneChartData = useMemo(() => {
    return zones.map((zone) => {
      const zoneSeries = consumption.filter(
        (item) =>
          Number(item.zoneId ?? item.scopeId) === Number(zone.zoneId),
      );
      const zoneMeters = meters.filter(
        (meter) => Number(meter.zoneId) === Number(zone.zoneId),
      );
      const meterCount = Math.max(zoneMeters.length, 1);

      const totalCurrent = zoneSeries.reduce(
        (sum, item) => sum + Number(item.currentKwh || 0),
        0,
      );
      const totalPrevious = zoneSeries.reduce(
        (sum, item) => sum + Number(item.previousKwh || 0),
        0,
      );

      const avgCurrent = Number((totalCurrent / meterCount).toFixed(1));
      const avgPrevious = Number((totalPrevious / meterCount).toFixed(1));
      const changePct =
        avgPrevious > 0
          ? ((avgCurrent - avgPrevious) / avgPrevious) * 100
          : 0;

      return {
        zoneId: zone.zoneId,
        zone: zone.zoneName,
        meterCount: zoneMeters.length,
        current: avgCurrent,
        previous: avgPrevious,
        changePct,
      };
    });
  }, [zones, consumption, meters]);

  const networkAverage = useMemo(() => {
    if (zoneChartData.length === 0) return 0;
    const sum = zoneChartData.reduce((acc, item) => acc + item.current, 0);
    return Number((sum / zoneChartData.length).toFixed(1));
  }, [zoneChartData]);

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
          value={zones.length}
          icon={Building2}
          caption={`${activeZones} active distribution zones`}
        />

        <StatCard
          label="Total Meters"
          value={meters.length}
          icon={Gauge}
          caption={`${activeMeters} active across all zones`}
        />

        <StatCard
          label="Critical Alerts"
          value={criticalAlerts.length}
          icon={AlertTriangle}
          tone="alert"
          caption={`${openCriticalCount} currently open`}
        />
      </div>

      {/* Average Consumption per Zone (ZoneConsumptionChart pattern) */}
      <ChartCard
        title="Average consumption by zone"
        description="kWh per meter (monthly) · Current vs previous period"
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
                <span className="flex items-center gap-1.5">
                  <span className="h-0 w-3 border-t border-dashed border-primary" />{" "}
                  Network avg{" "}
                  <span className="num font-medium text-foreground">
                    {networkAverage} kWh
                  </span>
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
                      content={({ active, payload, label }) => {
                        if (!active || !payload?.length) return null;
                        const cur = Number(
                          payload.find((p) => p.dataKey === "current")?.value ?? 0,
                        );
                        const prev = Number(
                          payload.find((p) => p.dataKey === "previous")?.value ??
                            0,
                        );
                        const change = prev ? ((cur - prev) / prev) * 100 : 0;
                        return (
                          <ChartTooltipCard
                            title={String(label)}
                            rows={[
                              {
                                label: "This period",
                                value: `${cur} kWh`,
                                color: "var(--chart-2)",
                              },
                              {
                                label: "Previous",
                                value: `${prev} kWh`,
                                color: "var(--chart-5)",
                              },
                              {
                                label: "Change",
                                value: `${change >= 0 ? "+" : ""}${change.toFixed(1)}%`,
                                color: "transparent",
                              },
                            ]}
                          />
                        );
                      }}
                    />
                    <ReferenceLine
                      y={networkAverage}
                      stroke="var(--primary)"
                      strokeDasharray="4 4"
                      strokeWidth={1}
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
              const zone = zones.find(
                (z) => Number(z.zoneId) === Number(alert.zoneId),
              );
              return (
                <div
                  key={alert.id}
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
                    <span>{zone?.zoneName ?? `Zone ${alert.zoneId}`}</span>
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
