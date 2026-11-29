import { useEffect, useMemo, useState } from "react";
import { Gauge, TrendingUp, Users, Zap } from "lucide-react";
import {
  ChartCard,
  DataTable,
  EmptyState,
  PageHeader,
  Select,
  SelectContent,
  SelectItem,
  SelectTrigger,
  SelectValue,
  StatCard,
} from "../../../shared/components";
import { enterpriseAdminService } from "../services/enterpriseAdminService";

type Zone = {
  id: string;
  zoneId: number;
  zoneName: string;
  location?: string;
  status?: string;
};

type Meter = {
  id: string;
  meterId: number;
  zoneId: number;
  ownerUserId: number;
  status?: string;
};

type User = {
  id: string;
  userId: number;
  zoneId?: number;
  role?: string;
  status?: string;
};

type Consumption = {
  id: string;
  zoneId?: number;
  scope?: string;
  scopeId?: number;
  label?: string;
  currentKwh?: number;
  previousKwh?: number;
  timeRange?: string;
};

const formatNumber = (value: number) =>
  new Intl.NumberFormat("en-IN", {
    maximumFractionDigits: 2,
  }).format(value);

export default function EnterpriseReports() {
  const [zones, setZones] = useState<Zone[]>([]);
  const [meters, setMeters] = useState<Meter[]>([]);
  const [users, setUsers] = useState<User[]>([]);
  const [consumption, setConsumption] = useState<Consumption[]>([]);
  const [loading, setLoading] = useState(true);
  const [selectedZone, setSelectedZone] = useState("all");

  useEffect(() => {
    const loadData = async () => {
      try {
        setLoading(true);

        const [zonesRes, metersRes, usersRes, consumptionRes] =
          await Promise.all([
            enterpriseAdminService.getZones(),
            enterpriseAdminService.getMeters(),
            enterpriseAdminService.getUsers(),
            enterpriseAdminService.getConsumptionSeries(),
          ]);

        setZones(zonesRes.data);
        setMeters(metersRes.data);
        setUsers(usersRes.data);
        setConsumption(consumptionRes.data);
      } catch (error) {
        console.error("Failed to load enterprise reports:", error);
      } finally {
        setLoading(false);
      }
    };

    loadData();
  }, []);

  const filteredMeters = useMemo(
    () =>
      selectedZone === "all"
        ? meters
        : meters.filter((meter) => String(meter.zoneId) === selectedZone),
    [meters, selectedZone]
  );

  const filteredUsers = useMemo(
    () =>
      selectedZone === "all"
        ? users
        : users.filter((user) => String(user.zoneId) === selectedZone),
    [users, selectedZone]
  );

  const filteredConsumption = useMemo(
    () =>
      selectedZone === "all"
        ? consumption
        : consumption.filter((item) => String(item.zoneId) === selectedZone),
    [consumption, selectedZone]
  );

  const totalConsumption = useMemo(
    () =>
      filteredConsumption.reduce(
        (total, item) => total + Number(item.currentKwh || 0),
        0
      ),
    [filteredConsumption]
  );

  const previousConsumption = useMemo(
    () =>
      filteredConsumption.reduce(
        (total, item) => total + Number(item.previousKwh || 0),
        0
      ),
    [filteredConsumption]
  );

  const consumptionChange =
    previousConsumption > 0
      ? ((totalConsumption - previousConsumption) / previousConsumption) * 100
      : 0;

  const consumers = filteredUsers.filter(
    (user) => user.role === "Consumer" || user.role === "EndUser"
  );

  const zoneConsumption = useMemo(() => {
    return zones
      .filter(
        (zone) => selectedZone === "all" || String(zone.zoneId) === selectedZone
      )
      .map((zone) => {
        const zoneData = consumption.filter(
          (item) => Number(item.zoneId) === Number(zone.zoneId)
        );

        const current = zoneData.reduce(
          (sum, item) => sum + Number(item.currentKwh || 0),
          0
        );

        const previous = zoneData.reduce(
          (sum, item) => sum + Number(item.previousKwh || 0),
          0
        );

        return {
          zoneName: zone.zoneName,
          current,
          previous,
          change:
            previous > 0 ? ((current - previous) / previous) * 100 : 0,
        };
      });
  }, [zones, consumption, selectedZone]);

  const zoneTableColumns = [
    {
      key: "zoneName",
      header: "Zone",
      cell: (row: (typeof zoneConsumption)[number]) => (
        <span className="font-medium text-foreground">{row.zoneName}</span>
      ),
    },
    {
      key: "current",
      header: "Current Consumption",
      align: "right" as const,
      cell: (row: (typeof zoneConsumption)[number]) => (
        <span className="num">{formatNumber(row.current)} kWh</span>
      ),
    },
    {
      key: "previous",
      header: "Previous Consumption",
      align: "right" as const,
      cell: (row: (typeof zoneConsumption)[number]) => (
        <span className="num text-muted-foreground">
          {formatNumber(row.previous)} kWh
        </span>
      ),
    },
    {
      key: "change",
      header: "Change",
      align: "right" as const,
      cell: (row: (typeof zoneConsumption)[number]) => {
        const positive = row.change >= 0;

        return (
          <span
            className={`num font-medium ${
              positive ? "text-destructive" : "text-success"
            }`}
          >
            {positive ? "+" : ""}
            {formatNumber(row.change)}%
          </span>
        );
      },
    },
  ];

  return (
    <div className="space-y-6">
      <PageHeader
        title="Reports & Analytics"
        subtitle="Enterprise-wide electricity consumption and infrastructure analytics."
        actions={
          <div className="flex items-center gap-2">
            <span className="text-[12.5px] font-medium text-muted-foreground">
              Zone
            </span>

            <Select value={selectedZone} onValueChange={setSelectedZone}>
              <SelectTrigger className="w-[170px]" aria-label="Filter by zone">
                <SelectValue placeholder="All Zones" />
              </SelectTrigger>
              <SelectContent>
                <SelectItem value="all">All Zones</SelectItem>
                {zones.map((zone) => (
                  <SelectItem key={zone.zoneId} value={String(zone.zoneId)}>
                    {zone.zoneName}
                  </SelectItem>
                ))}
              </SelectContent>
            </Select>
          </div>
        }
      />

      {/* Summary Cards */}
      <div className="grid grid-cols-1 gap-4 sm:grid-cols-2 xl:grid-cols-4">
        <StatCard
          label="Total Consumption"
          value={loading ? "..." : formatNumber(totalConsumption)}
          unit="kWh"
          icon={Zap}
          caption="Across selected zones"
          tone="default"
        />

        <StatCard
          label="Consumption Change"
          value={loading ? "..." : `${consumptionChange.toFixed(2)}%`}
          icon={TrendingUp}
          caption="Compared with previous consumption"
          tone={consumptionChange > 0 ? "alert" : "default"}
        />

        <StatCard
          label="Total Meters"
          value={loading ? "..." : filteredMeters.length}
          icon={Gauge}
          caption="Meters in selected zones"
          tone="default"
        />

        <StatCard
          label="Total Consumers"
          value={loading ? "..." : consumers.length}
          icon={Users}
          caption="Consumers in selected zones"
          tone="default"
        />
      </div>

      {/* Zone Consumption */}
      <ChartCard
        title="Zone-wise Consumption"
        description="Comparison of current and previous consumption by zone."
      >
        <div className="mb-4 flex items-center gap-4 text-[11.5px] text-muted-foreground">
          <span className="flex items-center gap-1.5">
            <span className="size-2 rounded-[3px] bg-chart-2" />
            Current
          </span>

          <span className="flex items-center gap-1.5">
            <span className="size-2 rounded-[3px] bg-chart-5" />
            Previous
          </span>
        </div>

        <div className="space-y-5 py-1">
          {zoneConsumption.map((zone) => {
            const maxValue = Math.max(zone.current, zone.previous, 1);

            return (
              <div key={zone.zoneName} className="space-y-2">
                <div className="flex items-center justify-between gap-3">
                  <span className="text-[13px] font-medium text-foreground">
                    {zone.zoneName}
                  </span>

                  <span className="num text-[13px] font-semibold text-foreground">
                    {formatNumber(zone.current)}{" "}
                    <span className="text-[11px] font-normal text-subtle-foreground">
                      kWh
                    </span>
                  </span>
                </div>

                <div className="space-y-1.5">
                  <div className="h-2.5 overflow-hidden rounded-full bg-muted">
                    <div
                      className="h-full rounded-full bg-chart-2 transition-soft"
                      style={{
                        width: `${(zone.current / maxValue) * 100}%`,
                      }}
                    />
                  </div>

                  <div className="h-2 overflow-hidden rounded-full bg-muted">
                    <div
                      className="h-full rounded-full bg-chart-5 transition-soft"
                      style={{
                        width: `${(zone.previous / maxValue) * 100}%`,
                      }}
                    />
                  </div>
                </div>

                <div className="num flex justify-between text-[11.5px] text-muted-foreground">
                  <span>Current: {formatNumber(zone.current)} kWh</span>
                  <span>Previous: {formatNumber(zone.previous)} kWh</span>
                </div>
              </div>
            );
          })}
        </div>
      </ChartCard>

      {/* Zone Consumption Table */}
      <ChartCard
        title="Consumption Comparison"
        description="Detailed consumption comparison across enterprise zones."
      >
        <DataTable
          columns={zoneTableColumns}
          rows={zoneConsumption}
          getRowKey={(row) => row.zoneName}
          loading={loading}
          empty={
            <EmptyState
              title="No consumption data"
              description="Zone consumption comparison data will appear here."
            />
          }
        />
      </ChartCard>

      {/* Infrastructure Distribution */}
      <div className="grid grid-cols-1 gap-4 xl:grid-cols-2">
        <ChartCard
          title="Meter Distribution"
          description="Number of meters deployed in each zone."
        >
          <div className="space-y-4">
            {zones
              .filter(
                (zone) =>
                  selectedZone === "all" ||
                  String(zone.zoneId) === selectedZone
              )
              .map((zone) => {
                const count = meters.filter(
                  (meter) => meter.zoneId === zone.zoneId
                ).length;

                const percentage =
                  filteredMeters.length > 0
                    ? (count / filteredMeters.length) * 100
                    : 0;

                return (
                  <div key={zone.zoneId}>
                    <div className="mb-1.5 flex items-center justify-between">
                      <span className="text-[13px] font-medium text-foreground">
                        {zone.zoneName}
                      </span>

                      <span className="num text-[12.5px] text-muted-foreground">
                        {count} meters
                      </span>
                    </div>

                    <div className="h-2 overflow-hidden rounded-full bg-muted">
                      <div
                        className="h-full rounded-full bg-chart-1 transition-soft"
                        style={{ width: `${percentage}%` }}
                      />
                    </div>
                  </div>
                );
              })}
          </div>
        </ChartCard>

        <ChartCard
          title="Consumer Distribution"
          description="Consumers registered in each zone."
        >
          <div className="space-y-4">
            {zones
              .filter(
                (zone) =>
                  selectedZone === "all" ||
                  String(zone.zoneId) === selectedZone
              )
              .map((zone) => {
                const count = users.filter(
                  (user) =>
                    user.zoneId === zone.zoneId &&
                    (user.role === "Consumer" || user.role === "EndUser")
                ).length;

                const percentage =
                  consumers.length > 0
                    ? (count / consumers.length) * 100
                    : 0;

                return (
                  <div key={zone.zoneId}>
                    <div className="mb-1.5 flex items-center justify-between">
                      <span className="text-[13px] font-medium text-foreground">
                        {zone.zoneName}
                      </span>

                      <span className="num text-[12.5px] text-muted-foreground">
                        {count} consumers
                      </span>
                    </div>

                    <div className="h-2 overflow-hidden rounded-full bg-muted">
                      <div
                        className="h-full rounded-full bg-chart-4 transition-soft"
                        style={{ width: `${percentage}%` }}
                      />
                    </div>
                  </div>
                );
              })}
          </div>
        </ChartCard>
      </div>
    </div>
  );
}