import { apiClient } from "../../../services/http";
import type { PagedResult } from "../../../shared/types/api";
import type { Alert, Zone } from "../types/EnterpriseAlerts";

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
}

interface ZoneListItemDto {
  zoneId: number;
  zoneName: string;
}

export interface EnterpriseAlertQuery {
  page: number;
  pageSize: number;
  search?: string;
  severity?: string;
  status?: string;
  zoneId?: number;
  sortBy?: string;
  sortDir?: "asc" | "desc";
}

function toAlert(dto: AlertListItemDto): Alert {
  return {
    id: String(dto.alertId),
    alertId: dto.alertId,
    zoneId: dto.zoneId,
    zoneName: dto.zoneName,
    meterId: dto.meterId ?? undefined,
    meterNumber: dto.meterNumber ?? undefined,
    title: dto.title,
    description: dto.description ?? undefined,
    severity: dto.severity,
    status: dto.status,
    createdAt: dto.createdAt ?? undefined,
  };
}

export async function getEnterpriseAlertsData(query: EnterpriseAlertQuery) {
  const countQuery = { ...query, page: 1, pageSize: 1, search: undefined, sortBy: undefined, sortDir: undefined };
  const [page, zones, total, critical, warning, info, open] = await Promise.all([
    apiClient.get<PagedResult<AlertListItemDto>>("/api/alerts/paged", { params: query }),
    apiClient.get<PagedResult<ZoneListItemDto>>("/api/zones/paged", {
      params: { page: 1, pageSize: 100, sortBy: "zoneName", sortDir: "asc" },
    }),
    apiClient.get<PagedResult<AlertListItemDto>>("/api/alerts/paged", { params: { ...countQuery, severity: undefined, status: undefined } }),
    apiClient.get<PagedResult<AlertListItemDto>>("/api/alerts/paged", { params: { ...countQuery, severity: "Critical", status: undefined } }),
    apiClient.get<PagedResult<AlertListItemDto>>("/api/alerts/paged", { params: { ...countQuery, severity: "Warning", status: undefined } }),
    apiClient.get<PagedResult<AlertListItemDto>>("/api/alerts/paged", { params: { ...countQuery, severity: "Info", status: undefined } }),
    apiClient.get<PagedResult<AlertListItemDto>>("/api/alerts/paged", { params: { ...countQuery, severity: undefined, status: "Open" } }),
  ]);

  return {
    alerts: page.data,
    rows: page.data.items.map(toAlert),
    zones: zones.data.items.map((zone) => ({ id: String(zone.zoneId), zoneId: zone.zoneId, zoneName: zone.zoneName } satisfies Zone)),
    counts: {
      total: total.data.totalCount,
      critical: critical.data.totalCount,
      warning: warning.data.totalCount,
      info: info.data.totalCount,
      open: open.data.totalCount,
    },
  };
}

export async function acknowledgeEnterpriseAlert(alertId: number, notes?: string): Promise<void> {
  const trimmedNotes = notes?.trim();
  await apiClient.patch(`/api/alerts/${alertId}/acknowledge`, {
    status: "Acknowledged",
    ...(trimmedNotes ? { notes: trimmedNotes } : {}),
  });
}

export async function resolveEnterpriseAlert(alertId: number, notes?: string): Promise<void> {
  const trimmedNotes = notes?.trim();
  await apiClient.patch(`/api/alerts/${alertId}/resolve`, {
    status: "Resolved",
    ...(trimmedNotes ? { notes: trimmedNotes } : {}),
  });
}
