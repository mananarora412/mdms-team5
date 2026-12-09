import { apiClient } from "../../../services/http";
import type { PagedResult } from "../../../shared/types/api";
import type { AlertSortColumn, ZoneAlertsPageResult, ZoneAlertsQuery } from "../types/alert";
import type { ZoneAlert } from "../types/zone";

interface AlertListItemDto {
  alertId: number;
  zoneId: number;
  zoneName: string;
  meterId: number | null;
  meterNumber: string | null;
  title: string;
  description: string | null;
  severity: string;
  status: string;
  createdAt: string | null;
  ruleType: string;
  ownerName: string | null;
}

interface AlertDto {
  alertId: number;
  zoneId: number;
  meterId: number | null;
  title: string;
  description: string | null;
  severity: string;
  status: string;
  createdAt: string | null;
}

function toAlert(dto: AlertListItemDto): ZoneAlert {
  return {
    id: String(dto.alertId),
    alertId: dto.alertId,
    zoneId: dto.zoneId,
    meterId: dto.meterId ?? 0,
    meterNumber: dto.meterNumber ?? undefined,
    ruleType: dto.ruleType,
    ownerName: dto.ownerName ?? undefined,
    title: dto.title,
    description: dto.description ?? "",
    severity: dto.severity,
    status: dto.status,
    createdAt: dto.createdAt ?? "",
  };
}

function toSortBy(column?: AlertSortColumn | null): string {
  return column === "zoneName" ? "zoneName" : column ?? "createdAt";
}

export async function getZoneAlertsPage(query: ZoneAlertsQuery): Promise<ZoneAlertsPageResult> {
  const params: Record<string, string | number> = {
    zoneId: query.zoneId,
    page: query.page,
    pageSize: query.pageSize,
    sortBy: toSortBy(query.sortColumn),
    sortDir: query.sortDirection ?? "desc",
  };
  if (query.severity && query.severity !== "all") params.severity = query.severity;
  if (query.ruleType && query.ruleType !== "all") params.ruleType = query.ruleType;
  if (query.status && query.status !== "all") params.status = query.status;
  if (query.from) params.from = query.from;
  if (query.to) params.to = query.to;
  if (query.search?.trim()) params.search = query.search.trim();

  const [page, total] = await Promise.all([
    apiClient.get<PagedResult<AlertListItemDto>>("/api/alerts/paged", { params }),
    apiClient.get<PagedResult<AlertListItemDto>>("/api/alerts/paged", {
      params: { zoneId: query.zoneId, page: 1, pageSize: 1, sortBy: "createdAt", sortDir: "desc" },
    }),
  ]);

  return {
    rows: page.data.items.map(toAlert),
    totalRecords: page.data.totalCount,
    totalZoneAlerts: total.data.totalCount,
  };
}

export async function acknowledgeZoneAlert(
  alertId: number,
  notes?: string,
): Promise<ZoneAlert> {
  const trimmedNotes = notes?.trim();
  const { data } = await apiClient.patch<AlertDto>(
    `/api/alerts/${alertId}/acknowledge`,
    trimmedNotes ? { status: "Acknowledged", notes: trimmedNotes } : {},
  );
  return {
    id: String(data.alertId),
    alertId: data.alertId,
    zoneId: data.zoneId,
    meterId: data.meterId ?? 0,
    title: data.title,
    description: data.description ?? "",
    severity: data.severity,
    status: data.status,
    createdAt: data.createdAt ?? "",
  };
}

export async function resolveZoneAlert(
  alertId: number,
  notes?: string,
): Promise<ZoneAlert> {
  const trimmedNotes = notes?.trim();
  const { data } = await apiClient.patch<AlertDto>(
    `/api/alerts/${alertId}/resolve`,
    trimmedNotes ? { status: "Resolved", notes: trimmedNotes } : {},
  );
  return {
    id: String(data.alertId),
    alertId: data.alertId,
    zoneId: data.zoneId,
    meterId: data.meterId ?? 0,
    title: data.title,
    description: data.description ?? "",
    severity: data.severity,
    status: data.status,
    createdAt: data.createdAt ?? "",
  };
}
