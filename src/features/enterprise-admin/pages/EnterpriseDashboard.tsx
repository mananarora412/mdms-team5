import { useEffect, useMemo, useState } from "react";

import {
  Activity,
  AlertTriangle,
  Building2,
  Gauge,
  Users,
  Zap,
} from "lucide-react";

import {
  PageHeader,
  StatCard,
  ChartCard,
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
          title="Enterprise Dashboard"
          subtitle="System-wide electricity distribution overview."
        />

        <div className="grid grid-cols-1 gap-4 sm:grid-cols-2 xl:grid-cols-4">
          {Array.from({ length: 4 }).map((_, index) => (
            <div
              key={index}
              className="panel h-32 animate-pulse bg-muted/30"
            />
          ))}
        </div>
      </div>
    );
  }

  if (error) {
    return (
      <div className="space-y-6">
        <PageHeader
          title="Enterprise Dashboard"
          subtitle="System-wide electricity distribution overview."
        />

        <div className="panel p-6 text-destructive">
          {error}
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
              <BarChart data={chartData}>
                <CartesianGrid
                  strokeDasharray="3 3"
                  vertical={false}
                />

                <XAxis
                  dataKey="time"
                  tick={{ fontSize: 11 }}
                />

                <YAxis
                  tick={{ fontSize: 11 }}
                  unit=" kWh"
                />

                <Tooltip
                  formatter={(value) => [
                    `${Number(value).toFixed(2)} kWh`,
                    "Consumption",
                  ]}
                />

                <Bar
                  dataKey="consumption"
                  name="Consumption"
                  radius={[4, 4, 0, 0]}
                />
              </BarChart>
            </ResponsiveContainer>
          ) : (
            <div className="flex h-full items-center justify-center text-muted-foreground">
              No consumption data available
            </div>
          )}
        </div>
      </ChartCard>

      {/* Zone Overview */}

      <ChartCard
        title="Zone Overview"
        description="Operational summary of all distribution zones"
      >
        <div className="space-y-4">
          {zoneOverview.map((zone) => (
            <div
              key={zone.id}
              className="flex flex-col gap-3 rounded-lg border border-border p-4 sm:flex-row sm:items-center sm:justify-between"
            >
              <div>
                <div className="font-medium text-foreground">
                  {zone.zoneName}
                </div>

                <div className="text-sm text-muted-foreground">
                  {zone.location}
                </div>
              </div>

              <div className="grid grid-cols-2 gap-4 sm:grid-cols-4">
                <div>
                  <div className="text-xs text-muted-foreground">
                    Meters
                  </div>

                  <div className="font-semibold">
                    {zone.meterCount}
                  </div>
                </div>

                <div>
                  <div className="text-xs text-muted-foreground">
                    Active
                  </div>

                  <div className="font-semibold">
                    {zone.activeMeterCount}
                  </div>
                </div>

                <div>
                  <div className="text-xs text-muted-foreground">
                    Users
                  </div>

                  <div className="font-semibold">
                    {zone.userCount}
                  </div>
                </div>

                <div>
                  <div className="text-xs text-muted-foreground">
                    Open Alerts
                  </div>

                  <div className="font-semibold">
                    {zone.alertCount}
                  </div>
                </div>
              </div>

              <StatusBadge status={zone.status} />
            </div>
          ))}
        </div>
      </ChartCard>
    </div>
  );
}