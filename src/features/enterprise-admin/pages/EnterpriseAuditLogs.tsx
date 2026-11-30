import { useEffect, useMemo, useState } from "react";
import { Activity, CheckCircle2, ShieldAlert, XCircle } from "lucide-react";
import {
  ChartCard,
  DataTable,
  EmptyState,
  Input,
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

const getStatusTone = (status?: string): BadgeTone => {
  switch (status?.toLowerCase()) {
    case "success":
      return "success";
    case "failed":
      return "danger";
    case "denied":
      return "primary";
    case "warning":
      return "warning";
    default:
      return "neutral";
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
  const [dateFilter, setDateFilter] = useState("");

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

      const matchesDate =
        !dateFilter || log.timestamp.slice(0, 10) === dateFilter;

      return (
        matchesSearch &&
        matchesRole &&
        matchesStatus &&
        matchesZone &&
        matchesDate
      );
    });
  }, [auditLogs, search, roleFilter, statusFilter, zoneFilter, dateFilter]);

  const statusData = [
    {
      label: "Success",
      count: successCount,
      color: "bg-success",
      text: "text-success",
    },
    {
      label: "Failed",
      count: failedCount,
      color: "bg-destructive",
      text: "text-destructive",
    },
    {
      label: "Denied",
      count: deniedCount,
      color: "bg-primary",
      text: "text-primary",
    },
    {
      label: "Warning",
      count: warningCount,
      color: "bg-warning",
      text: "text-warning",
    },
  ];

  const columns = [
    {
      key: "logId",
      header: "Log ID",
      sortable: true,
      sortValue: (row: AuditLog) => row.logId,
      cell: (row: AuditLog) => (
        <span className="num font-mono text-xs text-muted-foreground">
          #{row.logId}
        </span>
      ),
    },
    {
      key: "userName",
      header: "User",
      cell: (row: AuditLog) => (
        <div>
          <p className="font-medium text-foreground">{row.userName}</p>
          <p className="num mt-0.5 text-xs text-muted-foreground">
            User ID: {row.userId}
          </p>
        </div>
      ),
    },
    {
      key: "userRole",
      header: "Role",
      cell: (row: AuditLog) => (
        <StatusBadge tone="neutral" dot={false} size="sm">
          {row.userRole}
        </StatusBadge>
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
        <span className="font-medium text-foreground">{row.action}</span>
      ),
    },
    {
      key: "resource",
      header: "Resource",
      cell: (row: AuditLog) => (
        <span className="text-muted-foreground">{row.resource || "—"}</span>
      ),
    },
    {
      key: "status",
      header: "Status",
      cell: (row: AuditLog) => (
        <StatusBadge tone={getStatusTone(row.status)}>
          <span className="capitalize">{row.status}</span>
        </StatusBadge>
      ),
    },
    {
      key: "timestamp",
      header: "Timestamp",
      cell: (row: AuditLog) => (
        <span className="num text-muted-foreground">
          {formatDate(row.timestamp)}
        </span>
      ),
    },
  ];

  return (
    <div className="space-y-6">
      <PageHeader
        eyebrow="Enterprise"
        title="Enterprise Audit Logs"
        subtitle="Monitor user activity, security events, and system operations across the enterprise."
      />

      {/* Summary Cards */}
      <div className="grid grid-cols-1 gap-4 sm:grid-cols-2 xl:grid-cols-4">
        <StatCard
          label="Total Activities"
          value={loading ? "..." : auditLogs.length}
          icon={Activity}
          caption="Recorded audit events"
          tone="default"
        />

        <StatCard
          label="Successful"
          value={loading ? "..." : successCount}
          icon={CheckCircle2}
          caption="Successfully completed"
          tone="default"
        />

        <StatCard
          label="Failed"
          value={loading ? "..." : failedCount}
          icon={XCircle}
          caption="Failed operations"
          tone="alert"
        />

        <StatCard
          label="Denied"
          value={loading ? "..." : deniedCount}
          icon={ShieldAlert}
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
                  {percentage.toFixed(1)}% of all activities
                </p>
              </div>
            );
          })}
        </div>
      </ChartCard>

      {/* Audit Log Management */}
      <DataTable
        columns={columns}
        rows={filteredLogs}
        getRowKey={(row: AuditLog) => row.id}
        loading={loading}
        pageSize={10}
        showPagination
        searchValue={search}
        onSearchChange={setSearch}
        searchPlaceholder="Search user, action, resource..."
        filters={
          <div className="flex flex-wrap items-center gap-2">
            <Select value={roleFilter} onValueChange={setRoleFilter}>
              <SelectTrigger className="w-[155px]" aria-label="Filter by role">
                <SelectValue placeholder="All Roles" />
              </SelectTrigger>
              <SelectContent>
                <SelectItem value="all">All Roles</SelectItem>
                <SelectItem value="EnterpriseAdmin">Enterprise Admin</SelectItem>
                <SelectItem value="ZoneAdmin">Zone Admin</SelectItem>
                <SelectItem value="Consumer">Consumer</SelectItem>
              </SelectContent>
            </Select>

            <Select value={statusFilter} onValueChange={setStatusFilter}>
              <SelectTrigger className="w-[145px]" aria-label="Filter by status">
                <SelectValue placeholder="All Statuses" />
              </SelectTrigger>
              <SelectContent>
                <SelectItem value="all">All Statuses</SelectItem>
                <SelectItem value="Success">Success</SelectItem>
                <SelectItem value="Failed">Failed</SelectItem>
                <SelectItem value="Denied">Denied</SelectItem>
                <SelectItem value="Warning">Warning</SelectItem>
              </SelectContent>
            </Select>

            <Select value={zoneFilter} onValueChange={setZoneFilter}>
              <SelectTrigger className="w-[160px]" aria-label="Filter by zone">
                <SelectValue placeholder="All Zones" />
              </SelectTrigger>
              <SelectContent>
                <SelectItem value="all">All Zones</SelectItem>
                <SelectItem value="null">Enterprise-wide</SelectItem>
                {zones.map((zone) => (
                  <SelectItem key={zone.zoneId} value={String(zone.zoneId)}>
                    {zone.zoneName}
                  </SelectItem>
                ))}
              </SelectContent>
            </Select>

            <Input
              type="date"
              value={dateFilter}
              onChange={(event) => setDateFilter(event.target.value)}
              aria-label="Filter by date"
              className="w-[155px]"
            />
          </div>
        }
        empty={
          <EmptyState
            icon={Activity}
            title="No audit logs found"
            description="No audit log entries match your current search or filter criteria."
          />
        }
      />
    </div>
  );
}
