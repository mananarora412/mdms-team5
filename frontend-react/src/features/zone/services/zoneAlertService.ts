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
}

function toAlert(dto: AlertListItemDto): ZoneAlert {
  return {
    id: String(dto.alertId),
    alertId: dto.alertId,
    zoneId: dto.zoneId,
    meterId: dto.meterId ?? 0,
    meterNumber: dto.meterNumber ?? undefined,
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
  if (query.status && query.status !== "all") params.status = query.status;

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
