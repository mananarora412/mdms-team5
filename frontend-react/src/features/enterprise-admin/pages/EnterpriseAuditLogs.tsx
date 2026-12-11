import { useCallback, useEffect, useState } from "react";
import { useTranslation } from "react-i18next";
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
import { PermissionButton } from "../../../shared/components/PermissionButton";
import { formatLocalizedDateTime, formatLocalizedNumber, translateStatusLabel } from "../../../shared/i18n/format";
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

const formatDate = (timestamp: string | null | undefined, language: string) => {
  if (!timestamp) return "—";
  return formatLocalizedDateTime(
    timestamp,
    {
      dateStyle: "medium",
      timeStyle: "short",
    },
    language,
  );
};

export default function EnterpriseAuditLogs() {
  const { t, i18n } = useTranslation();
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
      toast.success(t("enterprise.auditLogs.exportSuccess", { format: format.toUpperCase() }));
    } catch (exportError) {
      toast.error(exportError instanceof Error ? exportError.message : t("enterprise.auditLogs.exportError"));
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
        setError(t("enterprise.auditLogs.loadError"));
      } finally {
        setLoading(false);
      }
    };

    loadData();
  }, [currentPage, search, actorId, actionFilter, resourceFilter, statusFilter, fromFilter, toFilter, sortColumn, sortDirection, retryKey, t]);

  const successCount = counts.success;
  const rejectedCount = counts.rejected;
  const failedCount = counts.failed;
  const ignoredCount = counts.ignored;

  const statusData = [
    {
      label: t("status.success"),
      count: successCount,
      color: "bg-success",
      text: "text-success",
    },
    {
      label: t("status.failed"),
      count: failedCount,
      color: "bg-destructive",
      text: "text-destructive",
    },
    {
      label: t("status.rejected"),
      count: rejectedCount,
      color: "bg-primary",
      text: "text-destructive",
    },
    {
      label: t("status.ignored"),
      count: ignoredCount,
      color: "bg-muted-foreground",
      text: "text-muted-foreground",
    },
  ];

  const columns = [
    {
      key: "logId",
      header: t("enterprise.auditLogs.logId"),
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
      header: t("enterprise.auditLogs.user"),
      sortable: true,
      cell: (row: AuditLog) => (
        <div>
          <p className="font-medium text-foreground">{row.userName ?? t("enterprise.auditLogs.unknownUser")}</p>
          <p className="num mt-0.5 text-xs text-muted-foreground">
            {t("enterprise.auditLogs.userIdPrefix", { id: row.userId })}
          </p>
        </div>
      ),
    },
    {
      key: "userRole",
      header: t("common.role"),
      cell: (row: AuditLog) => (
        <StatusBadge tone="neutral" dot={false} size="sm">
          {row.userRole ?? t("enterprise.auditLogs.unknownRole")}
        </StatusBadge>
      ),
    },
    {
      key: "action",
      header: t("enterprise.auditLogs.action"),
      sortable: true,
      cell: (row: AuditLog) => (
        <span className="font-medium text-foreground">{row.action}</span>
      ),
    },
    {
      key: "resource",
      header: t("enterprise.auditLogs.resource"),
      sortable: true,
      cell: (row: AuditLog) => (
        <span className="text-muted-foreground">{row.resource || "—"}</span>
      ),
    },
    {
      key: "status",
      header: t("common.status"),
      sortable: true,
      cell: (row: AuditLog) => (
        <StatusBadge tone={getStatusTone(row.status)}>
          <span className="capitalize">{row.status ? translateStatusLabel(row.status, t) : t("common.unknown")}</span>
        </StatusBadge>
      ),
    },
    {
      key: "timestamp",
      header: t("enterprise.auditLogs.timestamp"),
      sortable: true,
      cell: (row: AuditLog) => (
        <span className="num text-muted-foreground">
          {formatDate(row.timestamp, i18n.language)}
        </span>
      ),
    },
  ];

  return (
    <div className="space-y-6">
      <PageHeader
        eyebrow={t("roles.enterprise.label")}
        title={t("enterprise.auditLogs.title")}
        subtitle={t("enterprise.auditLogs.subtitle")}
        actions={<div className="flex gap-2"><PermissionButton permission="reports.export" size="sm" variant="outline" disabled={loading || exporting !== null} onClick={() => void exportLogs("csv")}><Download className="mr-1.5 size-4" />{exporting === "csv" ? t("zone.reports.exportingCsv") : t("zone.reports.exportCsv")}</PermissionButton><PermissionButton permission="reports.export" size="sm" variant="outline" disabled={loading || exporting !== null} onClick={() => void exportLogs("pdf")}><Download className="mr-1.5 size-4" />{exporting === "pdf" ? t("zone.reports.exportingPdf") : t("zone.reports.exportPdf")}</PermissionButton></div>}
      />

      {error && <div role="alert" className="panel flex flex-wrap items-center justify-between gap-3 border border-destructive/30 p-4 text-sm text-destructive"><span className="flex items-center gap-2"><AlertTriangle className="size-4" />{error}</span><Button size="sm" variant="outline" onClick={() => setRetryKey((key) => key + 1)}>{t("common.retry")}</Button></div>}

      {/* Summary Cards */}
      <div className="grid grid-cols-1 gap-4 sm:grid-cols-2 xl:grid-cols-4">
        <StatCard
          label={t("enterprise.auditLogs.totalActivities")}
          value={loading ? "..." : formatLocalizedNumber(counts.total, undefined, i18n.language)}
          icon={Activity}
          caption={t("enterprise.auditLogs.totalActivitiesCaption")}
          tone="default"
        />

        <StatCard
          label={t("enterprise.auditLogs.successful")}
          value={loading ? "..." : formatLocalizedNumber(successCount, undefined, i18n.language)}
          icon={CheckCircle2}
          caption={t("enterprise.auditLogs.successfulCaption")}
          tone="default"
        />

        <StatCard
          label={t("status.failed")}
          value={loading ? "..." : formatLocalizedNumber(failedCount, undefined, i18n.language)}
          icon={XCircle}
          caption={t("enterprise.auditLogs.failedCaption")}
          tone="alert"
        />

        <StatCard
          label={t("status.rejected")}
          value={loading ? "..." : formatLocalizedNumber(rejectedCount, undefined, i18n.language)}
          icon={ShieldAlert}
          caption={t("enterprise.auditLogs.ignoredCaption", { count: ignoredCount })}
          tone="alert"
        />
      </div>

      {/* Activity Status Overview */}
      <ChartCard
        title={t("enterprise.auditLogs.statusOverviewTitle")}
        description={t("enterprise.auditLogs.statusOverviewDesc")}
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
                    {formatLocalizedNumber(item.count, undefined, i18n.language)}
                  </span>
                </div>

                <div className="mt-3 h-2 overflow-hidden rounded-full bg-muted">
                  <div
                    className={`h-full rounded-full ${item.color} transition-soft`}
                    style={{ width: `${percentage}%` }}
                  />
                </div>

                <p className="num mt-2 text-xs text-muted-foreground">
                  {t("enterprise.auditLogs.percentOfActivities", {
                    percent: formatLocalizedNumber(percentage, { minimumFractionDigits: 1, maximumFractionDigits: 1 }, i18n.language),
                  })}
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
        searchPlaceholder={t("enterprise.auditLogs.searchPlaceholder")}
        filters={
          <div className="flex flex-wrap items-center gap-2">
            <Select value={statusFilter} onValueChange={(value) => updateParams({ status: value === "all" ? null : value, page: null })}>
              <SelectTrigger className="w-[145px]" aria-label={t("zone.alerts.filterByStatusAria")}>
                <SelectValue placeholder={t("meters.allStatuses")} />
              </SelectTrigger>
              <SelectContent>
                <SelectItem value="all">{t("meters.allStatuses")}</SelectItem>
                <SelectItem value="Success">{t("status.success")}</SelectItem>
                <SelectItem value="Failed">{t("status.failed")}</SelectItem>
                <SelectItem value="Rejected">{t("status.rejected")}</SelectItem>
                <SelectItem value="Ignored">{t("status.ignored")}</SelectItem>
              </SelectContent>
            </Select>
            <Input type="number" min="1" value={actorIdText} onChange={(event) => updateParams({ userId: event.target.value || null, page: null }, true)} placeholder={t("enterprise.auditLogs.actorIdPlaceholder")} aria-label={t("enterprise.auditLogs.actorIdAria")} className="w-[120px]" />
            <Input value={actionFilter} onChange={(event) => updateParams({ action: event.target.value || null, page: null }, true)} placeholder={t("enterprise.auditLogs.exactActionPlaceholder")} aria-label={t("enterprise.auditLogs.exactActionAria")} className="w-[150px]" />
            <Input value={resourceFilter} onChange={(event) => updateParams({ resource: event.target.value || null, page: null }, true)} placeholder={t("enterprise.auditLogs.resource")} aria-label={t("enterprise.auditLogs.resourceAria")} className="w-[150px]" />
            <Input
              type="date"
              value={fromFilter}
              onChange={(event) => updateParams({ from: event.target.value || null, page: null })}
              aria-label={t("enterprise.auditLogs.fromDateAria")}
              className="w-[155px]"
            />
            <Input type="date" value={toFilter} onChange={(event) => updateParams({ to: event.target.value || null, page: null })} aria-label={t("enterprise.auditLogs.toDateAria")} className="w-[155px]" />
          </div>
        }
        empty={
          <EmptyState
            icon={Activity}
            title={t("enterprise.auditLogs.emptyTitle")}
            description={t("enterprise.auditLogs.emptyDesc")}
          />
        }
      />
    </div>
  );
}
