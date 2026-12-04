import { apiClient } from "../../../services/http";
import type { PagedResult } from "../../../shared/types/api";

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
  status?: string;
  from?: string;
  to?: string;
  sortBy?: string;
  sortDir?: "asc" | "desc";
}

export async function getEnterpriseAuditLogsData(query: EnterpriseAuditQuery) {
  const pageParams = { ...query };
  const countParams = { ...query, page: 1, pageSize: 1, search: undefined, from: undefined, to: undefined };
  const [page, total, success, failed, denied, warning] = await Promise.all([
    apiClient.get<PagedResult<AuditLogListItemDto>>("/api/auditlogs/paged", { params: pageParams }),
    apiClient.get<PagedResult<AuditLogListItemDto>>("/api/auditlogs/paged", { params: { ...countParams, status: undefined } }),
    apiClient.get<PagedResult<AuditLogListItemDto>>("/api/auditlogs/paged", { params: { ...countParams, status: "Success" } }),
    apiClient.get<PagedResult<AuditLogListItemDto>>("/api/auditlogs/paged", { params: { ...countParams, status: "Failed" } }),
    apiClient.get<PagedResult<AuditLogListItemDto>>("/api/auditlogs/paged", { params: { ...countParams, status: "Denied" } }),
    apiClient.get<PagedResult<AuditLogListItemDto>>("/api/auditlogs/paged", { params: { ...countParams, status: "Warning" } }),
  ]);

  return {
    logs: page.data,
    counts: {
      total: total.data.totalCount,
      success: success.data.totalCount,
      failed: failed.data.totalCount,
      denied: denied.data.totalCount,
      warning: warning.data.totalCount,
    },
  };
}
