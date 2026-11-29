import { useEffect, useMemo, useState } from "react";
import {
  PageHeader,
  StatCard,
  ChartCard,
  DataTable,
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
      cell: (row: (typeof zoneConsumption)[number]) => row.zoneName,
    },
    {
      key: "current",
      header: "Current Consumption",
      cell: (row: (typeof zoneConsumption)[number]) =>
        `${formatNumber(row.current)} kWh`,
    },
    {
      key: "previous",
      header: "Previous Consumption",
      cell: (row: (typeof zoneConsumption)[number]) =>
        `${formatNumber(row.previous)} kWh`,
    },
    {
      key: "change",
      header: "Change",
      cell: (row: (typeof zoneConsumption)[number]) => {
        const positive = row.change >= 0;

        return (
          <span
            className={`font-semibold ${
              positive ? "text-rose-600" : "text-emerald-600"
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
            <label className="text-sm font-medium text-slate-600">
              Zone
            </label>

            <select
              value={selectedZone}
              onChange={(event) => setSelectedZone(event.target.value)}
              className="rounded-xl border border-slate-200 bg-white px-3 py-2 text-sm outline-none focus:border-blue-500"
            >
              <option value="all">All Zones</option>

              {zones.map((zone) => (
                <option key={zone.zoneId} value={String(zone.zoneId)}>
                  {zone.zoneName}
                </option>
              ))}
            </select>
          </div>
        }
      />

      {/* Summary Cards */}
      <div className="grid grid-cols-1 gap-4 sm:grid-cols-2 xl:grid-cols-4">
        <StatCard
          label="Total Consumption"
          value={loading ? "..." : formatNumber(totalConsumption)}
          unit="kWh"
          caption="Across selected zones"
          tone="default"
        />

        <StatCard
          label="Consumption Change"
          value={loading ? "..." : `${consumptionChange.toFixed(2)}%`}
          caption="Compared with previous consumption"
          tone="alert"
        />

        <StatCard
          label="Total Meters"
          value={loading ? "..." : filteredMeters.length}
          caption="Meters in selected zones"
          tone="default"
        />

        <StatCard
          label="Total Consumers"
          value={loading ? "..." : consumers.length}
          caption="Consumers in selected zones"
          tone="default"
        />
      </div>

      {/* Zone Consumption */}
      <ChartCard
        title="Zone-wise Consumption"
        description="Comparison of current and previous consumption by zone."
      >
        <div className="space-y-5 py-2">
          {zoneConsumption.map((zone) => {
            const maxValue = Math.max(zone.current, zone.previous, 1);

            return (
              <div key={zone.zoneName} className="space-y-2">
                <div className="flex items-center justify-between gap-3">
                  <span className="text-sm font-semibold text-slate-700">
                    {zone.zoneName}
                  </span>

                  <span className="text-sm text-slate-500">
                    {formatNumber(zone.current)} kWh
                  </span>
                </div>

                <div className="space-y-1.5">
                  <div className="h-3 overflow-hidden rounded-full bg-slate-100">
                    <div
                      className="h-full rounded-full bg-blue-500 transition-all"
                      style={{
                        width: `${(zone.current / maxValue) * 100}%`,
                      }}
                    />
                  </div>

                  <div className="h-2.5 overflow-hidden rounded-full bg-slate-100">
                    <div
                      className="h-full rounded-full bg-slate-400 transition-all"
                      style={{
                        width: `${(zone.previous / maxValue) * 100}%`,
                      }}
                    />
                  </div>
                </div>

                <div className="flex justify-between text-xs text-slate-500">
                  <span>Current: {formatNumber(zone.current)} kWh</span>
                  <span>Previous: {formatNumber(zone.previous)} kWh</span>
                </div>
              </div>
            );
          })}
        </div>

        <div className="mt-4 flex gap-4 text-xs text-slate-500">
          <span className="flex items-center gap-2">
            <span className="h-2.5 w-2.5 rounded-full bg-blue-500" />
            Current
          </span>

          <span className="flex items-center gap-2">
            <span className="h-2.5 w-2.5 rounded-full bg-slate-400" />
            Previous
          </span>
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
                    <div className="mb-1 flex items-center justify-between">
                      <span className="text-sm font-medium text-slate-700">
                        {zone.zoneName}
                      </span>

                      <span className="text-sm text-slate-500">
                        {count} meters
                      </span>
                    </div>

                    <div className="h-2.5 overflow-hidden rounded-full bg-slate-100">
                      <div
                        className="h-full rounded-full bg-indigo-500"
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
                    <div className="mb-1 flex items-center justify-between">
                      <span className="text-sm font-medium text-slate-700">
                        {zone.zoneName}
                      </span>

                      <span className="text-sm text-slate-500">
                        {count} consumers
                      </span>
                    </div>

                    <div className="h-2.5 overflow-hidden rounded-full bg-slate-100">
                      <div
                        className="h-full rounded-full bg-emerald-500"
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