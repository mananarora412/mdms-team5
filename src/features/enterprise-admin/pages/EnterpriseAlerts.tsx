import { useEffect, useMemo, useState } from "react";
import { AlertTriangle, Bell, ShieldAlert } from "lucide-react";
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
  StatusBadge,
  type BadgeTone,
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

const getSeverityTone = (severity?: string): BadgeTone => {
  switch (severity?.toLowerCase()) {
    case "critical":
      return "danger";
    case "high":
      return "primary";
    case "medium":
      return "warning";
    case "low":
      return "info";
    default:
      return "neutral";
  }
};

const getAlertStatusTone = (status?: string): BadgeTone => {
  switch (status?.toLowerCase()) {
    case "open":
      return "danger";
    case "resolved":
      return "success";
    case "acknowledged":
      return "info";
    default:
      return "neutral";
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
      color: "bg-destructive",
      text: "text-destructive",
    },
    {
      label: "High",
      count: highCount,
      color: "bg-primary",
      text: "text-primary",
    },
    {
      label: "Medium",
      count: mediumCount,
      color: "bg-warning",
      text: "text-warning",
    },
    {
      label: "Low",
      count: lowCount,
      color: "bg-info",
      text: "text-info",
    },
  ];

  const columns = [
    {
      key: "title",
      header: "Alert",
      cell: (row: Alert) => (
        <div>
          <p className="font-medium text-foreground">
            {row.title || "Untitled Alert"}
          </p>

          <p className="mt-0.5 max-w-md text-xs text-muted-foreground">
            {row.description || "No description available"}
          </p>
        </div>
      ),
    },
    {
      key: "meterNumber",
      header: "Meter",
      cell: (row: Alert) => (
        <span className="font-mono text-xs">{row.meterNumber || "—"}</span>
      ),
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
        <StatusBadge
          tone={getSeverityTone(row.severity)}
          pulse={row.severity?.toLowerCase() === "critical"}
        >
          <span className="capitalize">{row.severity || "Unknown"}</span>
        </StatusBadge>
      ),
    },
    {
      key: "status",
      header: "Status",
      cell: (row: Alert) => (
        <StatusBadge tone={getAlertStatusTone(row.status)}>
          <span className="capitalize">{row.status || "Unknown"}</span>
        </StatusBadge>
      ),
    },
    {
      key: "createdAt",
      header: "Created",
      cell: (row: Alert) => (
        <span className="num text-muted-foreground">
          {formatDate(row.createdAt)}
        </span>
      ),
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
          icon={Bell}
          caption="All enterprise alerts"
          tone="default"
        />

        <StatCard
          label="Critical"
          value={loading ? "..." : criticalCount}
          icon={ShieldAlert}
          caption="Critical severity"
          tone="alert"
        />

        <StatCard
          label="High"
          value={loading ? "..." : highCount}
          icon={AlertTriangle}
          caption="High severity"
          tone="alert"
        />

        <StatCard
          label="Medium"
          value={loading ? "..." : mediumCount}
          icon={AlertTriangle}
          caption="Medium severity"
          tone="default"
        />

        <StatCard
          label="Open Alerts"
          value={loading ? "..." : openCount}
          icon={Bell}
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
                className="rounded-xl border border-border bg-surface/50 p-4"
              >
                <div className="flex items-center justify-between">
                  <span className="text-[12.5px] font-medium text-muted-foreground">
                    {item.label}
                  </span>

                  <span className={`num text-2xl font-semibold ${item.text}`}>
                    {item.count}
                  </span>
                </div>

                <div className="mt-3 h-2 overflow-hidden rounded-full bg-muted">
                  <div
                    className={`h-full rounded-full ${item.color} transition-soft`}
                    style={{ width: `${percentage}%` }}
                  />
                </div>

                <p className="num mt-2 text-xs text-muted-foreground">
                  {percentage.toFixed(1)}% of all alerts
                </p>
              </div>
            );
          })}
        </div>
      </ChartCard>

      {/* Alert Management */}
      <DataTable
        columns={columns}
        rows={filteredAlerts}
        getRowKey={(row) => row.id}
        loading={loading}
        pageSize={10}
        showPagination
        searchValue={search}
        onSearchChange={setSearch}
        searchPlaceholder="Search alerts, meters..."
        filters={
          <div className="flex flex-wrap items-center gap-2">
            <Select value={severityFilter} onValueChange={setSeverityFilter}>
              <SelectTrigger className="w-[150px]" aria-label="Filter by severity">
                <SelectValue placeholder="All Severities" />
              </SelectTrigger>
              <SelectContent>
                <SelectItem value="all">All Severities</SelectItem>
                <SelectItem value="critical">Critical</SelectItem>
                <SelectItem value="high">High</SelectItem>
                <SelectItem value="medium">Medium</SelectItem>
                <SelectItem value="low">Low</SelectItem>
              </SelectContent>
            </Select>

            <Select value={statusFilter} onValueChange={setStatusFilter}>
              <SelectTrigger className="w-[145px]" aria-label="Filter by status">
                <SelectValue placeholder="All Statuses" />
              </SelectTrigger>
              <SelectContent>
                <SelectItem value="all">All Statuses</SelectItem>
                <SelectItem value="open">Open</SelectItem>
                <SelectItem value="resolved">Resolved</SelectItem>
                <SelectItem value="acknowledged">Acknowledged</SelectItem>
              </SelectContent>
            </Select>

            <Select value={zoneFilter} onValueChange={setZoneFilter}>
              <SelectTrigger className="w-[155px]" aria-label="Filter by zone">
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
        empty={
          <EmptyState
            icon={Bell}
            title="No alerts found"
            description="No enterprise alerts match your current search or filter criteria."
          />
        }
      />
    </div>
  );
}
