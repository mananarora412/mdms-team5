import { apiClient } from "../../../services/http";
import type { PagedResult } from "../../../shared/types/api";
import { downloadAuthenticatedFile, triggerBrowserDownload } from "../../zone/utils/csvDownload";

export interface AuditLogListItemDto {
  logId: number;
  userId: number | null;
  userName: string | null;
  userEmail: string | null;
  userRole: string | null;
  action: string;
  resource: string | null;
  status: string | null;
  timestamp: string | null;
}

export interface EnterpriseAuditQuery {
  page: number;
  pageSize: number;
  search?: string;
  userId?: number;
  action?: string;
  resource?: string;
  status?: string;
  from?: string;
  to?: string;
  sortBy?: string;
  sortDir?: "asc" | "desc";
}

export async function getEnterpriseAuditLogsData(query: EnterpriseAuditQuery) {
  const pageParams = { ...query };
  const countParams = { ...query, page: 1, pageSize: 1, search: undefined, status: undefined };
  const [page, total, success, rejected, failed, ignored] = await Promise.all([
    apiClient.get<PagedResult<AuditLogListItemDto>>("/api/auditlogs/paged", { params: pageParams }),
    apiClient.get<PagedResult<AuditLogListItemDto>>("/api/auditlogs/paged", { params: { ...countParams, status: undefined } }),
    apiClient.get<PagedResult<AuditLogListItemDto>>("/api/auditlogs/paged", { params: { ...countParams, status: "Success" } }),
    apiClient.get<PagedResult<AuditLogListItemDto>>("/api/auditlogs/paged", { params: { ...countParams, status: "Rejected" } }),
    apiClient.get<PagedResult<AuditLogListItemDto>>("/api/auditlogs/paged", { params: { ...countParams, status: "Failed" } }),
    apiClient.get<PagedResult<AuditLogListItemDto>>("/api/auditlogs/paged", { params: { ...countParams, status: "Ignored" } }),
  ]);

  return {
    logs: page.data,
    counts: {
      total: total.data.totalCount,
      success: success.data.totalCount,
      rejected: rejected.data.totalCount,
      failed: failed.data.totalCount,
      ignored: ignored.data.totalCount,
    },
  };
}

export async function exportEnterpriseAuditLogs(query: EnterpriseAuditQuery, format: "csv" | "pdf") {
  const filters: Omit<EnterpriseAuditQuery, "page" | "pageSize"> = query;
  const file = await downloadAuthenticatedFile(
    "/api/auditlogs/export",
    `audit-logs-export.${format}`,
    { ...filters, format },
    `Could not export audit logs as ${format.toUpperCase()}.`,
    format === "pdf" ? "application/pdf" : "text/csv",
  );
  triggerBrowserDownload(file);
}
