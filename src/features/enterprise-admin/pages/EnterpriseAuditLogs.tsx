import { useEffect, useMemo, useState } from "react";
import {
  PageHeader,
  StatCard,
  DataTable,
  ChartCard,
} from "../../../shared/components";
import { enterpriseAdminService } from "../services/enterpriseAdminService";

type AuditLog = {
  id: string;
  logId: number;
  userId: number;
  userName: string;
  userRole: string;
  zoneId: number | null;
  action: string;
  resource: string;
  status: string;
  timestamp: string;
};

type Zone = {
  id: string;
  zoneId: number;
  zoneName: string;
};

const getStatusStyle = (status?: string) => {
  switch (status?.toLowerCase()) {
    case "success":
      return "bg-green-100 text-green-700";
    case "failed":
      return "bg-red-100 text-red-700";
    case "denied":
      return "bg-orange-100 text-orange-700";
    case "warning":
      return "bg-amber-100 text-amber-700";
    default:
      return "bg-slate-100 text-slate-700";
  }
};

const formatDate = (timestamp?: string) => {
  if (!timestamp) return "—";

  const date = new Date(timestamp);

  if (Number.isNaN(date.getTime())) {
    return "—";
  }

  return date.toLocaleString("en-IN", {
    dateStyle: "medium",
    timeStyle: "short",
  });
};

export default function EnterpriseAuditLogs() {
  const [auditLogs, setAuditLogs] = useState<AuditLog[]>([]);
  const [zones, setZones] = useState<Zone[]>([]);
  const [loading, setLoading] = useState(true);

  const [search, setSearch] = useState("");
  const [roleFilter, setRoleFilter] = useState("all");
  const [statusFilter, setStatusFilter] = useState("all");
  const [zoneFilter, setZoneFilter] = useState("all");

  useEffect(() => {
    const loadData = async () => {
      try {
        setLoading(true);

        const [logsRes, zonesRes] = await Promise.all([
          enterpriseAdminService.getAuditLogs(),
          enterpriseAdminService.getZones(),
        ]);

        setAuditLogs(logsRes.data);
        setZones(zonesRes.data);
      } catch (error) {
        console.error("Failed to load audit logs:", error);
      } finally {
        setLoading(false);
      }
    };

    loadData();
  }, []);

  const successCount = auditLogs.filter(
    (log) => log.status.toLowerCase() === "success",
  ).length;

  const failedCount = auditLogs.filter(
    (log) => log.status.toLowerCase() === "failed",
  ).length;

  const deniedCount = auditLogs.filter(
    (log) => log.status.toLowerCase() === "denied",
  ).length;

  const warningCount = auditLogs.filter(
    (log) => log.status.toLowerCase() === "warning",
  ).length;

  const filteredLogs = useMemo(() => {
    return auditLogs.filter((log) => {
      const searchText = search.toLowerCase();

      const matchesSearch =
        !search ||
        log.userName?.toLowerCase().includes(searchText) ||
        log.action?.toLowerCase().includes(searchText) ||
        log.resource?.toLowerCase().includes(searchText) ||
        String(log.userId).includes(searchText);

      const matchesRole =
        roleFilter === "all" ||
        log.userRole.toLowerCase() === roleFilter.toLowerCase();

      const matchesStatus =
        statusFilter === "all" ||
        log.status.toLowerCase() === statusFilter.toLowerCase();

      const matchesZone =
        zoneFilter === "all" || String(log.zoneId) === zoneFilter;

      return matchesSearch && matchesRole && matchesStatus && matchesZone;
    });
  }, [auditLogs, search, roleFilter, statusFilter, zoneFilter]);

  const statusData = [
    {
      label: "Success",
      count: successCount,
      color: "bg-green-500",
      text: "text-green-600",
    },
    {
      label: "Failed",
      count: failedCount,
      color: "bg-red-500",
      text: "text-red-600",
    },
    {
      label: "Denied",
      count: deniedCount,
      color: "bg-orange-500",
      text: "text-orange-600",
    },
    {
      label: "Warning",
      count: warningCount,
      color: "bg-amber-500",
      text: "text-amber-600",
    },
  ];

  const columns = [
    {
      key: "userName",
      header: "User",
      cell: (row: AuditLog) => (
        <div>
          <p className="font-semibold text-slate-800">{row.userName}</p>
          <p className="mt-1 text-xs text-slate-500">User ID: {row.userId}</p>
        </div>
      ),
    },
    {
      key: "userRole",
      header: "Role",
      cell: (row: AuditLog) => (
        <span className="rounded-full bg-slate-100 px-2.5 py-1 text-xs font-medium text-slate-700">
          {row.userRole}
        </span>
      ),
    },
    {
      key: "zone",
      header: "Zone",
      cell: (row: AuditLog) => {
        if (row.zoneId === null) {
          return "Enterprise-wide";
        }

        const zone = zones.find(
          (item) => Number(item.zoneId) === Number(row.zoneId),
        );

        return zone?.zoneName || `Zone ${row.zoneId}`;
      },
    },
    {
      key: "action",
      header: "Action",
      cell: (row: AuditLog) => (
        <span className="font-medium text-slate-800">{row.action}</span>
      ),
    },
    {
      key: "resource",
      header: "Resource",
      cell: (row: AuditLog) => row.resource || "—",
    },
    {
      key: "status",
      header: "Status",
      cell: (row: AuditLog) => (
        <span
          className={`inline-flex rounded-full px-2.5 py-1 text-xs font-semibold capitalize ${getStatusStyle(
            row.status,
          )}`}
        >
          {row.status}
        </span>
      ),
    },
    {
      key: "timestamp",
      header: "Timestamp",
      cell: (row: AuditLog) => formatDate(row.timestamp),
    },
  ];

  return (
    <div className="space-y-6">
      <PageHeader
        title="Enterprise Audit Logs"
        subtitle="Monitor user activity, security events, and system operations across the enterprise."
      />

      {/* Summary Cards */}
      <div className="grid grid-cols-1 gap-4 sm:grid-cols-2 xl:grid-cols-4">
        <StatCard
          label="Total Activities"
          value={loading ? "..." : auditLogs.length}
          caption="Recorded audit events"
          tone="default"
        />

        <StatCard
          label="Successful"
          value={loading ? "..." : successCount}
          caption="Successfully completed"
          tone="default"
        />

        <StatCard
          label="Failed"
          value={loading ? "..." : failedCount}
          caption="Failed operations"
          tone="alert"
        />

        <StatCard
          label="Denied"
          value={loading ? "..." : deniedCount}
          caption={`${warningCount} warning events`}
          tone="alert"
        />
      </div>

      {/* Activity Status Overview */}
      <ChartCard
        title="Activity Status Overview"
        description="Distribution of recorded activities by result status."
      >
        <div className="grid grid-cols-1 gap-4 sm:grid-cols-2 lg:grid-cols-4">
          {statusData.map((item) => {
            const percentage =
              auditLogs.length > 0 ? (item.count / auditLogs.length) * 100 : 0;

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
                  {percentage.toFixed(1)}% of all activities
                </p>
              </div>
            );
          })}
        </div>
      </ChartCard>

      {/* Audit Log Management */}
      <ChartCard
        title="Audit Log Management"
        description="Search and filter enterprise activity records."
      >
        {/* Filters */}
        <div className="mb-5 grid grid-cols-1 gap-3 md:grid-cols-2 xl:grid-cols-4">
          <input
            type="text"
            placeholder="Search user, action, resource..."
            value={search}
            onChange={(event) => setSearch(event.target.value)}
            className="rounded-xl border border-slate-200 px-3 py-2 text-sm outline-none focus:border-blue-500"
          />

          <select
            value={roleFilter}
            onChange={(event) => setRoleFilter(event.target.value)}
            className="rounded-xl border border-slate-200 px-3 py-2 text-sm outline-none focus:border-blue-500"
          >
            <option value="all">All Roles</option>
            <option value="EnterpriseAdmin">Enterprise Admin</option>
            <option value="ZoneAdmin">Zone Admin</option>
            <option value="Consumer">Consumer</option>
          </select>

          <select
            value={statusFilter}
            onChange={(event) => setStatusFilter(event.target.value)}
            className="rounded-xl border border-slate-200 px-3 py-2 text-sm outline-none focus:border-blue-500"
          >
            <option value="all">All Statuses</option>
            <option value="Success">Success</option>
            <option value="Failed">Failed</option>
            <option value="Denied">Denied</option>
            <option value="Warning">Warning</option>
          </select>

          <select
            value={zoneFilter}
            onChange={(event) => setZoneFilter(event.target.value)}
            className="rounded-xl border border-slate-200 px-3 py-2 text-sm outline-none focus:border-blue-500"
          >
            <option value="all">All Zones</option>
            <option value="null">Enterprise-wide</option>

            {zones.map((zone) => (
              <option key={zone.zoneId} value={String(zone.zoneId)}>
                {zone.zoneName}
              </option>
            ))}
          </select>
        </div>

        {/* Table */}
        <DataTable
          columns={columns}
          rows={filteredLogs}
          getRowKey={(row: AuditLog) => row.id}
          loading={loading}
        />

        <div className="mt-4 text-sm text-slate-500">
          Showing {filteredLogs.length} of {auditLogs.length} audit logs
        </div>
      </ChartCard>
    </div>
  );
}
