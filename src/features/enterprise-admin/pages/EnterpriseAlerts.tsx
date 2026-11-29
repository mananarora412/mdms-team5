import { useEffect, useMemo, useState } from "react";
import {
  PageHeader,
  StatCard,
  DataTable,
  ChartCard,
} from "../../../shared/components";
import { enterpriseAdminService } from "../services/enterpriseAdminService";

type Alert = {
  id: string;
  zoneId?: number;
  meterId?: number;
  meterNumber?: string;
  userId?: number;
  title?: string;
  description?: string;
  severity?: string;
  status?: string;
  createdAt?: string;
};

type Zone = {
  id: string;
  zoneId: number;
  zoneName: string;
};

const getSeverityColor = (severity?: string) => {
  switch (severity?.toLowerCase()) {
    case "critical":
      return "bg-red-100 text-red-700";
    case "high":
      return "bg-orange-100 text-orange-700";
    case "medium":
      return "bg-amber-100 text-amber-700";
    case "low":
      return "bg-blue-100 text-blue-700";
    default:
      return "bg-slate-100 text-slate-700";
  }
};

const formatDate = (date?: string) => {
  if (!date) return "—";

  const parsedDate = new Date(date);

  if (Number.isNaN(parsedDate.getTime())) {
    return "—";
  }

  return parsedDate.toLocaleString("en-IN", {
    dateStyle: "medium",
    timeStyle: "short",
  });
};

export default function EnterpriseAlerts() {
  const [alerts, setAlerts] = useState<Alert[]>([]);
  const [zones, setZones] = useState<Zone[]>([]);
  const [loading, setLoading] = useState(true);

  const [search, setSearch] = useState("");
  const [severityFilter, setSeverityFilter] = useState("all");
  const [statusFilter, setStatusFilter] = useState("all");
  const [zoneFilter, setZoneFilter] = useState("all");

  useEffect(() => {
    const loadData = async () => {
      try {
        setLoading(true);

        const [alertsRes, zonesRes] = await Promise.all([
          enterpriseAdminService.getAlerts(),
          enterpriseAdminService.getZones(),
        ]);

        setAlerts(alertsRes.data);
        setZones(zonesRes.data);
      } catch (error) {
        console.error("Failed to load enterprise alerts:", error);
      } finally {
        setLoading(false);
      }
    };

    loadData();
  }, []);

  const criticalCount = alerts.filter(
    (alert) => alert.severity?.toLowerCase() === "critical",
  ).length;

  const highCount = alerts.filter(
    (alert) => alert.severity?.toLowerCase() === "high",
  ).length;

  const mediumCount = alerts.filter(
    (alert) => alert.severity?.toLowerCase() === "medium",
  ).length;

  const lowCount = alerts.filter(
    (alert) => alert.severity?.toLowerCase() === "low",
  ).length;

  const openCount = alerts.filter(
    (alert) => alert.status?.toLowerCase() === "open",
  ).length;

  const filteredAlerts = useMemo(() => {
    return alerts.filter((alert) => {
      const searchText = search.toLowerCase();

      const matchesSearch =
        !search ||
        alert.title?.toLowerCase().includes(searchText) ||
        alert.description?.toLowerCase().includes(searchText) ||
        alert.meterNumber?.toLowerCase().includes(searchText);

      const matchesSeverity =
        severityFilter === "all" ||
        alert.severity?.toLowerCase() === severityFilter;

      const matchesStatus =
        statusFilter === "all" || alert.status?.toLowerCase() === statusFilter;

      const matchesZone =
        zoneFilter === "all" || String(alert.zoneId) === zoneFilter;

      return matchesSearch && matchesSeverity && matchesStatus && matchesZone;
    });
  }, [alerts, search, severityFilter, statusFilter, zoneFilter]);

  const severityData = [
    {
      label: "Critical",
      count: criticalCount,
      color: "bg-red-500",
      text: "text-red-600",
    },
    {
      label: "High",
      count: highCount,
      color: "bg-orange-500",
      text: "text-orange-600",
    },
    {
      label: "Medium",
      count: mediumCount,
      color: "bg-amber-500",
      text: "text-amber-600",
    },
    {
      label: "Low",
      count: lowCount,
      color: "bg-blue-500",
      text: "text-blue-600",
    },
  ];

  const columns = [
    {
      key: "title",
      header: "Alert",
      cell: (row: Alert) => (
        <div>
          <p className="font-semibold text-slate-800">
            {row.title || "Untitled Alert"}
          </p>

          <p className="mt-1 max-w-md text-xs text-slate-500">
            {row.description || "No description available"}
          </p>
        </div>
      ),
    },
    {
      key: "meterNumber",
      header: "Meter",
      cell: (row: Alert) => row.meterNumber || "—",
    },
    {
      key: "zone",
      header: "Zone",
      cell: (row: Alert) => {
        const zone = zones.find(
          (item) => Number(item.zoneId) === Number(row.zoneId),
        );

        return zone?.zoneName || `Zone ${row.zoneId ?? "—"}`;
      },
    },
    {
      key: "severity",
      header: "Severity",
      cell: (row: Alert) => (
        <span
          className={`inline-flex rounded-full px-2.5 py-1 text-xs font-semibold capitalize ${getSeverityColor(
            row.severity,
          )}`}
        >
          {row.severity || "Unknown"}
        </span>
      ),
    },
    {
      key: "status",
      header: "Status",
      cell: (row: Alert) => (
        <span
          className={`inline-flex rounded-full px-2.5 py-1 text-xs font-semibold capitalize ${
            row.status?.toLowerCase() === "open"
              ? "bg-red-100 text-red-700"
              : row.status?.toLowerCase() === "resolved"
                ? "bg-green-100 text-green-700"
                : row.status?.toLowerCase() === "acknowledged"
                  ? "bg-blue-100 text-blue-700"
                  : "bg-slate-100 text-slate-700"
          }`}
        >
          {row.status || "Unknown"}
        </span>
      ),
    },
    {
      key: "createdAt",
      header: "Created",
      cell: (row: Alert) => formatDate(row.createdAt),
    },
  ];

  return (
    <div className="space-y-6">
      <PageHeader
        title="Enterprise Alerts"
        subtitle="Monitor alerts and incidents across all enterprise zones."
      />

      {/* Summary Cards */}
      <div className="grid grid-cols-1 gap-4 sm:grid-cols-2 xl:grid-cols-5">
        <StatCard
          label="Total Alerts"
          value={loading ? "..." : alerts.length}
          caption="All enterprise alerts"
          tone="default"
        />

        <StatCard
          label="Critical"
          value={loading ? "..." : criticalCount}
          caption="Critical severity"
          tone="alert"
        />

        <StatCard
          label="High"
          value={loading ? "..." : highCount}
          caption="High severity"
          tone="alert"
        />

        <StatCard
          label="Medium"
          value={loading ? "..." : mediumCount}
          caption="Medium severity"
          tone="default"
        />

        <StatCard
          label="Open Alerts"
          value={loading ? "..." : openCount}
          caption={`${lowCount} low severity alerts`}
          tone="default"
        />
      </div>

      {/* Severity Overview */}
      <ChartCard
        title="Alert Severity Overview"
        description="Distribution of alerts by severity."
      >
        <div className="grid grid-cols-1 gap-4 sm:grid-cols-2 lg:grid-cols-4">
          {severityData.map((item) => {
            const percentage =
              alerts.length > 0 ? (item.count / alerts.length) * 100 : 0;

            return (
              <div
                key={item.label}
                className="rounded-xl border border-slate-100 p-4"
              >
                <div className="flex items-center justify-between">
                  <span className="text-sm font-medium text-slate-600">
                    {item.label}
                  </span>

                  <span className={`text-2xl font-bold ${item.text}`}>
                    {item.count}
                  </span>
                </div>

                <div className="mt-3 h-2 overflow-hidden rounded-full bg-slate-100">
                  <div
                    className={`h-full rounded-full ${item.color}`}
                    style={{ width: `${percentage}%` }}
                  />
                </div>

                <p className="mt-2 text-xs text-slate-500">
                  {percentage.toFixed(1)}% of all alerts
                </p>
              </div>
            );
          })}
        </div>
      </ChartCard>

      {/* Alert Management */}
      <ChartCard
        title="Alert Management"
        description="Search, filter, and review enterprise alerts."
      >
        {/* Filters */}
        <div className="mb-5 grid grid-cols-1 gap-3 md:grid-cols-2 xl:grid-cols-4">
          <input
            type="text"
            placeholder="Search alerts, meters..."
            value={search}
            onChange={(event) => setSearch(event.target.value)}
            className="rounded-xl border border-slate-200 px-3 py-2 text-sm outline-none focus:border-blue-500"
          />

          <select
            value={severityFilter}
            onChange={(event) => setSeverityFilter(event.target.value)}
            className="rounded-xl border border-slate-200 px-3 py-2 text-sm outline-none focus:border-blue-500"
          >
            <option value="all">All Severities</option>
            <option value="critical">Critical</option>
            <option value="high">High</option>
            <option value="medium">Medium</option>
            <option value="low">Low</option>
          </select>

          <select
            value={statusFilter}
            onChange={(event) => setStatusFilter(event.target.value)}
            className="rounded-xl border border-slate-200 px-3 py-2 text-sm outline-none focus:border-blue-500"
          >
            <option value="all">All Statuses</option>
            <option value="open">Open</option>
            <option value="resolved">Resolved</option>
            <option value="acknowledged">Acknowledged</option>
          </select>

          <select
            value={zoneFilter}
            onChange={(event) => setZoneFilter(event.target.value)}
            className="rounded-xl border border-slate-200 px-3 py-2 text-sm outline-none focus:border-blue-500"
          >
            <option value="all">All Zones</option>

            {zones.map((zone) => (
              <option key={zone.zoneId} value={String(zone.zoneId)}>
                {zone.zoneName}
              </option>
            ))}
          </select>
        </div>

        {/* Alerts Table */}
        <DataTable
          columns={columns}
          rows={filteredAlerts}
          getRowKey={(row) => row.id}
          loading={loading}
        />

        <div className="mt-4 text-sm text-slate-500">
          Showing {filteredAlerts.length} of {alerts.length} alerts
        </div>
      </ChartCard>
    </div>
  );
}
