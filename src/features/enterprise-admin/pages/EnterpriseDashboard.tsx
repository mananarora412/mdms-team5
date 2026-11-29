import { useEffect, useMemo, useState } from "react";

import {
  AlertTriangle,
  Building2,
  Gauge,
  Users,
} from "lucide-react";

import {
  PageHeader,
  StatCard,
  ChartCard,
  ChartTooltipCard,
  EmptyState,
  Skeleton,
  StatusBadge,
} from "../../../shared/components";

import API from "../../../services/http";

import {
  ResponsiveContainer,
  BarChart,
  Bar,
  XAxis,
  YAxis,
  CartesianGrid,
  Tooltip,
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

interface User {
  id: string;
  userId: number;
  zoneId?: number;
  fullName: string;
  role: string;
  status: string;
}

interface Alert {
  id: string;
  alertId: number;
  zoneId: number;
  severity: string;
  status: string;
}

interface ConsumptionSeries {
  id: string;
  scope: string;
  scopeId: number;
  timeRange: string;
  label: string;
  currentKwh: number;
  previousKwh?: number;
}

export default function EnterpriseDashboard() {
  const [zones, setZones] = useState<Zone[]>([]);
  const [meters, setMeters] = useState<Meter[]>([]);
  const [users, setUsers] = useState<User[]>([]);
  const [alerts, setAlerts] = useState<Alert[]>([]);
  const [consumption, setConsumption] = useState<ConsumptionSeries[]>([]);

  const [loading, setLoading] = useState(true);
  const [error, setError] = useState<string | null>(null);

  useEffect(() => {
    const fetchDashboardData = async () => {
      try {
        setLoading(true);

        const [
          zonesResponse,
          metersResponse,
          usersResponse,
          alertsResponse,
          consumptionResponse,
        ] = await Promise.all([
          API.get("/zones"),
          API.get("/meters"),
          API.get("/users"),
          API.get("/alerts"),
          API.get("/consumptionSeries"),
        ]);

        setZones(zonesResponse.data);
        setMeters(metersResponse.data);
        setUsers(usersResponse.data);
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

  const activeMeters = meters.filter(
    (meter) => meter.status?.toLowerCase() === "active",
  ).length;

  const activeUsers = users.filter(
    (user) => user.status?.toLowerCase() === "active",
  ).length;

  const openAlerts = alerts.filter(
    (alert) => alert.status?.toLowerCase() === "open",
  ).length;

  const criticalAlerts = alerts.filter(
    (alert) => alert.severity?.toLowerCase() === "critical",
  ).length;

  const chartData = useMemo(() => {
    const dailyMeterData = consumption.filter(
      (item) => item.timeRange === "Day",
    );

    const groupedData: Record<string, number> = {};

    dailyMeterData.forEach((item) => {
      groupedData[item.label] =
        (groupedData[item.label] || 0) + Number(item.currentKwh || 0);
    });

    return Object.entries(groupedData)
      .map(([time, consumption]) => ({
        time,
        consumption: Number(consumption.toFixed(2)),
      }))
      .sort((a, b) => a.time.localeCompare(b.time));
  }, [consumption]);

  const zoneOverview = useMemo(() => {
    return zones.map((zone) => {
      const zoneMeters = meters.filter(
        (meter) => Number(meter.zoneId) === Number(zone.zoneId),
      );

      const zoneUsers = users.filter(
        (user) => Number(user.zoneId) === Number(zone.zoneId),
      );

      const zoneAlerts = alerts.filter(
        (alert) => Number(alert.zoneId) === Number(zone.zoneId),
      );

      return {
        ...zone,
        meterCount: zoneMeters.length,
        activeMeterCount: zoneMeters.filter(
          (meter) => meter.status?.toLowerCase() === "active",
        ).length,
        userCount: zoneUsers.length,
        alertCount: zoneAlerts.filter(
          (alert) => alert.status?.toLowerCase() === "open",
        ).length,
      };
    });
  }, [zones, meters, users, alerts]);

  if (loading) {
    return (
      <div className="space-y-6">
        <PageHeader
          eyebrow="Enterprise Overview"
          title="Enterprise Dashboard"
          subtitle="Monitor zones, meters, users, energy consumption and system alerts across the entire organization."
        />

        <div className="grid grid-cols-1 gap-4 sm:grid-cols-2 xl:grid-cols-4">
          {Array.from({ length: 4 }).map((_, index) => (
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

        <div className="panel p-5 space-y-4">
          <div className="space-y-1.5">
            <Skeleton className="h-4 w-40" />
            <Skeleton className="h-3.5 w-64" />
          </div>
          <Skeleton className="h-[300px] w-full rounded-lg" />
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
          subtitle="Monitor zones, meters, users, energy consumption and system alerts across the entire organization."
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
      {/* Page Header */}

      <PageHeader
        eyebrow="Enterprise Overview"
        title="Enterprise Dashboard"
        subtitle="Monitor zones, meters, users, energy consumption and system alerts across the entire organization."
      />

      {/* Statistics */}

      <div className="grid grid-cols-1 gap-4 sm:grid-cols-2 xl:grid-cols-4">
        <StatCard
          label="Total Zones"
          value={zones.length}
          icon={Building2}
          caption="Distribution zones"
        />

        <StatCard
          label="Total Meters"
          value={meters.length}
          icon={Gauge}
          caption={`${activeMeters} active meters`}
        />

        <StatCard
          label="Total Users"
          value={users.length}
          icon={Users}
          caption={`${activeUsers} active accounts`}
        />

        <StatCard
          label="Open Alerts"
          value={openAlerts}
          icon={AlertTriangle}
          tone="alert"
          caption={`${criticalAlerts} critical alerts`}
        />
      </div>

      {/* Consumption Chart */}

      <ChartCard
        title="Energy Consumption"
        description="Hourly consumption across available meter data"
      >
        <div className="h-[300px]">
          {chartData.length > 0 ? (
            <ResponsiveContainer width="100%" height="100%">
              <BarChart
                data={chartData}
                margin={{ top: 8, right: 8, left: -12, bottom: 0 }}
              >
                <CartesianGrid vertical={false} stroke="var(--chart-grid)" />

                <XAxis
                  dataKey="time"
                  tickLine={false}
                  axisLine={false}
                  dy={8}
                  tick={{ fill: "var(--subtle-foreground)", fontSize: 11 }}
                />

                <YAxis
                  tickLine={false}
                  axisLine={false}
                  width={52}
                  tick={{ fill: "var(--subtle-foreground)", fontSize: 11 }}
                  tickFormatter={(v: number) => `${v}`}
                />

                <Tooltip
                  cursor={{ fill: "var(--surface-hover)", opacity: 0.6 }}
                  content={({ active, payload, label }) => {
                    if (!active || !payload?.length) return null;
                    const value = Number(payload[0]?.value ?? 0);
                    return (
                      <ChartTooltipCard
                        title={String(label)}
                        rows={[
                          {
                            label: "Consumption",
                            value: `${value.toFixed(2)} kWh`,
                            color: "var(--chart-1)",
                          },
                        ]}
                      />
                    );
                  }}
                />

                <Bar
                  dataKey="consumption"
                  name="Consumption"
                  fill="var(--chart-1)"
                  radius={[4, 4, 1, 1]}
                  maxBarSize={30}
                />
              </BarChart>
            </ResponsiveContainer>
          ) : (
            <EmptyState
              title="No consumption data available"
              description="Hourly meter consumption readings will appear here once recorded."
              className="h-full"
            />
          )}
        </div>
      </ChartCard>

      {/* Zone Overview */}

      <ChartCard
        title="Zone Overview"
        description="Operational summary of all distribution zones"
      >
        <div className="space-y-3">
          {zoneOverview.map((zone) => (
            <div
              key={zone.id}
              className="grid grid-cols-1 gap-4 rounded-xl border border-border bg-surface/50 p-4 transition-soft hover:border-border-strong hover:bg-surface-hover sm:grid-cols-[minmax(140px,1.1fr)_2fr_auto] sm:items-center sm:gap-6"
            >
              <div className="min-w-0">
                <div className="truncate text-[13.5px] font-semibold text-foreground">
                  {zone.zoneName}
                </div>

                <div className="mt-0.5 truncate text-xs text-muted-foreground">
                  {zone.location}
                </div>
              </div>

              <div className="grid grid-cols-2 gap-4 sm:grid-cols-4 sm:gap-6">
                <div>
                  <div className="eyebrow">Meters</div>
                  <div className="num mt-0.5 text-[15px] font-semibold text-foreground">
                    {zone.meterCount}
                  </div>
                </div>

                <div>
                  <div className="eyebrow">Active</div>
                  <div className="num mt-0.5 text-[15px] font-semibold text-foreground">
                    {zone.activeMeterCount}
                  </div>
                </div>

                <div>
                  <div className="eyebrow">Users</div>
                  <div className="num mt-0.5 text-[15px] font-semibold text-foreground">
                    {zone.userCount}
                  </div>
                </div>

                <div>
                  <div className="eyebrow">Open Alerts</div>
                  <div className="num mt-0.5 text-[15px] font-semibold text-foreground">
                    {zone.alertCount}
                  </div>
                </div>
              </div>

              <div className="sm:justify-self-end">
                <StatusBadge status={zone.status} />
              </div>
            </div>
          ))}
        </div>
      </ChartCard>
    </div>
  );
}