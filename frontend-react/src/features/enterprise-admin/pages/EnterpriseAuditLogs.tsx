import { useCallback, useEffect, useState } from "react";
import { useSearchParams } from "react-router-dom";
import { Activity, AlertTriangle, CheckCircle2, Download, ShieldAlert, XCircle } from "lucide-react";
import {
  ChartCard,
  Button,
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
import { exportEnterpriseAuditLogs, getEnterpriseAuditLogsData } from "../services/enterpriseAuditLogService";
import type { AuditLog } from "../types/EnterpriseAuditLogs";
import { toast } from "sonner";



const getStatusTone = (status?: string | null): BadgeTone => {
  switch (status?.toLowerCase()) {
    case "success":
      return "success";
    case "failed":
    case "rejected":
      return "danger";
    case "ignored":
      return "neutral";
    default:
      return "neutral";
  }
};

const formatDate = (timestamp?: string | null) => {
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
  const [searchParams, setSearchParams] = useSearchParams();
  const [auditLogs, setAuditLogs] = useState<AuditLog[]>([]);
  const [totalCount, setTotalCount] = useState(0);
  const [counts, setCounts] = useState({ total: 0, success: 0, rejected: 0, failed: 0, ignored: 0 });
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState<string | null>(null);
  const [retryKey, setRetryKey] = useState(0);
  const [exporting, setExporting] = useState<"csv" | "pdf" | null>(null);
  const search = searchParams.get("search") ?? "";
  const statusFilter = searchParams.get("status") ?? "all";
  const actorIdText = searchParams.get("userId") ?? "";
  const actorIdValue = Number(actorIdText);
  const actorId = Number.isInteger(actorIdValue) && actorIdValue > 0 ? actorIdValue : undefined;
  const actionFilter = searchParams.get("action") ?? "";
  const resourceFilter = searchParams.get("resource") ?? "";
  const fromFilter = searchParams.get("from") ?? "";
  const toFilter = searchParams.get("to") ?? "";
  const pageValue = Number(searchParams.get("page"));
  const currentPage = Number.isInteger(pageValue) && pageValue > 0 ? pageValue : 1;
  const sortColumn = searchParams.get("sortBy") ?? "timestamp";
  const sortDirection = searchParams.get("sortDir") === "asc" ? "asc" : "desc";
  const updateParams = useCallback((updates: Record<string, string | null>, replace = false) => {
    const next = new URLSearchParams(searchParams);
    for (const [key, value] of Object.entries(updates)) {
      if (value) next.set(key, value);
      else next.delete(key);
    }
    if (next.toString() !== searchParams.toString()) setSearchParams(next, { replace });
  }, [searchParams, setSearchParams]);

  const exportLogs = async (format: "csv" | "pdf") => {
    setExporting(format);
    try {
      await exportEnterpriseAuditLogs({
        page: currentPage,
        pageSize: 10,
        search: search || undefined,
        userId: actorId,
        action: actionFilter || undefined,
        resource: resourceFilter || undefined,
        status: statusFilter === "all" ? undefined : statusFilter,
        from: fromFilter || undefined,
        to: toFilter || undefined,
        sortBy: sortColumn,
        sortDir: sortDirection,
      }, format);
      toast.success(`Audit logs exported as ${format.toUpperCase()}.`);
    } catch (exportError) {
      toast.error(exportError instanceof Error ? exportError.message : "Unable to export audit logs.");
    } finally {
      setExporting(null);
    }
  };

  useEffect(() => {
    const loadData = async () => {
      try {
        setLoading(true);
        setError(null);

        const result = await getEnterpriseAuditLogsData({
          page: currentPage,
          pageSize: 10,
          search,
          userId: actorId,
          action: actionFilter || undefined,
          resource: resourceFilter || undefined,
          status: statusFilter === "all" ? undefined : statusFilter,
          from: fromFilter || undefined,
          to: toFilter || undefined,
          sortBy: sortColumn,
          sortDir: sortDirection,
        });
        setAuditLogs(result.logs.items.map((log) => ({
          id: String(log.logId),
          logId: log.logId,
          userId: log.userId,
          userName: log.userName,
          userRole: log.userRole,
          action: log.action,
          resource: log.resource,
          status: log.status,
          timestamp: log.timestamp,
        })));
        setTotalCount(result.logs.totalCount);
        setCounts(result.counts);
      } catch (error) {
        console.error("Failed to load audit logs:", error);
        setError("Unable to load audit logs. Check the API connection and retry.");
      } finally {
        setLoading(false);
      }
    };

    loadData();
  }, [currentPage, search, actorId, actionFilter, resourceFilter, statusFilter, fromFilter, toFilter, sortColumn, sortDirection, retryKey]);

  const successCount = counts.success;
  const rejectedCount = counts.rejected;
  const failedCount = counts.failed;
  const ignoredCount = counts.ignored;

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
      label: "Rejected",
      count: rejectedCount,
      color: "bg-primary",
      text: "text-destructive",
    },
    {
      label: "Ignored",
      count: ignoredCount,
      color: "bg-muted-foreground",
      text: "text-muted-foreground",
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
      sortable: true,
      cell: (row: AuditLog) => (
        <div>
          <p className="font-medium text-foreground">{row.userName ?? "Unknown user"}</p>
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
          {row.userRole ?? "Unknown role"}
        </StatusBadge>
      ),
    },
    {
      key: "action",
      header: "Action",
      sortable: true,
      cell: (row: AuditLog) => (
        <span className="font-medium text-foreground">{row.action}</span>
      ),
    },
    {
      key: "resource",
      header: "Resource",
      sortable: true,
      cell: (row: AuditLog) => (
        <span className="text-muted-foreground">{row.resource || "—"}</span>
      ),
    },
    {
      key: "status",
      header: "Status",
      sortable: true,
      cell: (row: AuditLog) => (
        <StatusBadge tone={getStatusTone(row.status)}>
          <span className="capitalize">{row.status ?? "Unknown"}</span>
        </StatusBadge>
      ),
    },
    {
      key: "timestamp",
      header: "Timestamp",
      sortable: true,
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
        actions={<div className="flex gap-2"><Button size="sm" variant="outline" disabled={loading || exporting !== null} onClick={() => void exportLogs("csv")}><Download className="mr-1.5 size-4" />{exporting === "csv" ? "Exporting…" : "Export CSV"}</Button><Button size="sm" variant="outline" disabled={loading || exporting !== null} onClick={() => void exportLogs("pdf")}><Download className="mr-1.5 size-4" />{exporting === "pdf" ? "Exporting…" : "Export PDF"}</Button></div>}
      />

      {error && <div role="alert" className="panel flex flex-wrap items-center justify-between gap-3 border border-destructive/30 p-4 text-sm text-destructive"><span className="flex items-center gap-2"><AlertTriangle className="size-4" />{error}</span><Button size="sm" variant="outline" onClick={() => setRetryKey((key) => key + 1)}>Retry</Button></div>}

      {/* Summary Cards */}
      <div className="grid grid-cols-1 gap-4 sm:grid-cols-2 xl:grid-cols-4">
        <StatCard
          label="Total Activities"
          value={loading ? "..." : counts.total}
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
          label="Rejected"
          value={loading ? "..." : rejectedCount}
          icon={ShieldAlert}
          caption={`${ignoredCount} ignored events`}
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
              counts.total > 0 ? (item.count / counts.total) * 100 : 0;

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
        rows={auditLogs}
        getRowKey={(row: AuditLog) => row.id}
        loading={loading}
        currentPage={currentPage}
        pageSize={10}
        totalRecords={totalCount}
        onPageChange={(nextPage) => updateParams({ page: nextPage > 1 ? String(nextPage) : null })}
        sortColumn={sortColumn}
        sortDirection={sortDirection}
        onSortChange={(column, direction) => updateParams({ sortBy: direction ? column : null, sortDir: direction, page: null })}
        showPagination
        searchValue={search}
        onSearchChange={(value) => updateParams({ search: value || null, page: null }, true)}
        searchPlaceholder="Search user, action, resource..."
        filters={
          <div className="flex flex-wrap items-center gap-2">
            <Select value={statusFilter} onValueChange={(value) => updateParams({ status: value === "all" ? null : value, page: null })}>
              <SelectTrigger className="w-[145px]" aria-label="Filter by status">
                <SelectValue placeholder="All Statuses" />
              </SelectTrigger>
              <SelectContent>
                <SelectItem value="all">All Statuses</SelectItem>
                <SelectItem value="Success">Success</SelectItem>
                <SelectItem value="Failed">Failed</SelectItem>
                <SelectItem value="Rejected">Rejected</SelectItem>
                <SelectItem value="Ignored">Ignored</SelectItem>
              </SelectContent>
            </Select>
            <Input type="number" min="1" value={actorIdText} onChange={(event) => updateParams({ userId: event.target.value || null, page: null }, true)} placeholder="Actor ID" aria-label="Filter by actor user ID" className="w-[120px]" />
            <Input value={actionFilter} onChange={(event) => updateParams({ action: event.target.value || null, page: null }, true)} placeholder="Exact action" aria-label="Filter by exact action" className="w-[150px]" />
            <Input value={resourceFilter} onChange={(event) => updateParams({ resource: event.target.value || null, page: null }, true)} placeholder="Resource" aria-label="Filter by resource" className="w-[150px]" />
            <Input
              type="date"
              value={fromFilter}
              onChange={(event) => updateParams({ from: event.target.value || null, page: null })}
              aria-label="Filter from date"
              className="w-[155px]"
            />
            <Input type="date" value={toFilter} onChange={(event) => updateParams({ to: event.target.value || null, page: null })} aria-label="Filter to date" className="w-[155px]" />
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
