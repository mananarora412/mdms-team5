import API from "../../../services/http";
import type {
  AlertSortColumn,
  AlertSortDirection,
  ZoneAlertsPageResult,
  ZoneAlertsQuery,
} from "../types/alert";
import type { PaginatedResponse, ZoneAlert } from "../types/zone";

function buildSortParam(
  sortColumn?: AlertSortColumn | null,
  sortDirection?: AlertSortDirection | null,
): string {
  if (!sortColumn || !sortDirection) {
    return "-createdAt";
  }
  return sortDirection === "desc" ? `-${sortColumn}` : sortColumn;
}

/**
 * Fetches zone-scoped alerts with server-side severity/status filtering,
 * sorting, and pagination via JSON Server (`_page`, `_per_page`, `_sort`).
 */
export async function getZoneAlertsPage(
  query: ZoneAlertsQuery,
): Promise<ZoneAlertsPageResult> {
  const {
    zoneId,
    severity = "all",
    status = "all",
    sortColumn,
    sortDirection,
    page,
    pageSize,
  } = query;

  const params: Record<string, string | number> = {
    zoneId,
    _sort: buildSortParam(sortColumn, sortDirection),
    _page: page,
    _per_page: pageSize,
  };

  if (severity !== "all") {
    params.severity = severity;
  }
  if (status !== "all") {
    params.status = status;
  }

  const [alertsRes, totalZoneRes] = await Promise.all([
    API.get<PaginatedResponse<ZoneAlert>>("/alerts", { params }),
    API.get<PaginatedResponse<ZoneAlert>>("/alerts", {
      params: { zoneId, _page: 1, _per_page: 1 },
    }),
  ]);

  return {
    rows: alertsRes.data.data,
    totalRecords: alertsRes.data.items,
    totalZoneAlerts: totalZoneRes.data.items,
  };
}
