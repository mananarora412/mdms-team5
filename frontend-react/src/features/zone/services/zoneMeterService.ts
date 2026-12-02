import API from "../../../services/http";
import type {
  ZoneConsumerOption,
  ZoneMeterPageResult,
  ZoneMeterQuery,
  ZoneMeterRow,
} from "../types/meter";
import { toZoneConsumerOption } from "../types/meter";
import type { PaginatedResponse, ZoneMeter, ZoneUser } from "../types/zone";

/**
 * Fetches all Consumer users belonging to the given zone.
 * Used both to resolve meter owner names without N+1 requests and to populate
 * the zone-scoped owner dropdown in the Add/Edit Meter form.
 */
export async function getZoneConsumers(
  zoneId: number,
): Promise<ZoneConsumerOption[]> {
  const response = await API.get<ZoneUser[]>("/users", {
    params: {
      zoneId,
      role: "Consumer",
      _sort: "fullName",
    },
  });

  return response.data.map(toZoneConsumerOption);
}

function buildOwnerNameMap(consumers: ZoneConsumerOption[]): Map<number, string> {
  const map = new Map<number, string>();
  for (const consumer of consumers) {
    map.set(consumer.userId, consumer.fullName);
  }
  return map;
}

function attachOwnerName(
  meter: ZoneMeter,
  ownerMap: Map<number, string>,
): ZoneMeterRow {
  return {
    ...meter,
    ownerName: ownerMap.get(meter.ownerUserId) ?? `Customer #${meter.ownerUserId}`,
  };
}

function buildJsonServerSortParam(
  sortColumn?: ZoneMeterQuery["sortColumn"],
  sortDirection?: ZoneMeterQuery["sortDirection"],
): string | undefined {
  if (!sortColumn || !sortDirection || sortColumn === "ownerName") {
    return undefined;
  }
  return sortDirection === "desc" ? `-${sortColumn}` : sortColumn;
}

function sortRowsLocally(
  rows: ZoneMeterRow[],
  sortColumn?: ZoneMeterQuery["sortColumn"],
  sortDirection?: ZoneMeterQuery["sortDirection"],
): ZoneMeterRow[] {
  if (!sortColumn || !sortDirection) {
    return rows;
  }
  const factor = sortDirection === "desc" ? -1 : 1;
  return [...rows].sort((a, b) => {
    const valA = a[sortColumn];
    const valB = b[sortColumn];
    if (typeof valA === "number" && typeof valB === "number") {
      return (valA - valB) * factor;
    }
    return String(valA).localeCompare(String(valB)) * factor;
  });
}

/**
 * Fetches zone-scoped meters with search, status filtering, sorting, and pagination.
 *
 * Uses JSON Server server-side filtering (`zoneId`, `status`), sorting (`_sort`),
 * and pagination (`_page`, `_per_page`) whenever the query does not require
 * cross-resource owner-name matching or sorting.
 *
 * When a search term (matching either `meterNumber` or resolved `ownerName`) or
 * `ownerName` sort is active, fetches the zone-scoped, status-filtered meters
 * and resolves against the provided zone consumers map before slicing the page.
 */
export async function getZoneMetersPage(
  query: ZoneMeterQuery,
  consumers: ZoneConsumerOption[],
): Promise<ZoneMeterPageResult> {
  const {
    zoneId,
    search = "",
    status = "all",
    sortColumn,
    sortDirection,
    page,
    pageSize,
  } = query;

  const trimmedSearch = search.trim().toLowerCase();
  const ownerMap = buildOwnerNameMap(consumers);
  const needsOwnerResolutionForQuery =
    trimmedSearch.length > 0 || sortColumn === "ownerName";

  const baseParams: Record<string, string | number> = { zoneId };
  if (status !== "all") {
    baseParams.status = status;
  }

  const serverSort = buildJsonServerSortParam(sortColumn, sortDirection);
  if (serverSort) {
    baseParams._sort = serverSort;
  }

  // Track total meters in the zone (unfiltered) so the UI can distinguish
  // an empty zone from a filter/search with zero matches.
  const totalZonePromise = API.get<PaginatedResponse<ZoneMeter>>("/meters", {
    params: { zoneId, _page: 1, _per_page: 1 },
  });

  if (!needsOwnerResolutionForQuery) {
    const [metersRes, totalZoneRes] = await Promise.all([
      API.get<PaginatedResponse<ZoneMeter>>("/meters", {
        params: {
          ...baseParams,
          _page: page,
          _per_page: pageSize,
        },
      }),
      totalZonePromise,
    ]);

    return {
      rows: metersRes.data.data.map((m) => attachOwnerName(m, ownerMap)),
      totalRecords: metersRes.data.items,
      totalZoneMeters: totalZoneRes.data.items,
    };
  }

  // Fallback for combined meterNumber/ownerName search or ownerName sorting:
  // still strictly scoped to `zoneId` and server-filtered by `status`.
  const [metersRes, totalZoneRes] = await Promise.all([
    API.get<ZoneMeter[]>("/meters", {
      params: baseParams,
    }),
    totalZonePromise,
  ]);

  let resolved = metersRes.data.map((m) => attachOwnerName(m, ownerMap));

  if (trimmedSearch.length > 0) {
    resolved = resolved.filter(
      (row) =>
        row.meterNumber.toLowerCase().includes(trimmedSearch) ||
        row.ownerName.toLowerCase().includes(trimmedSearch),
    );
  }

  if (sortColumn === "ownerName" && sortDirection) {
    resolved = sortRowsLocally(resolved, sortColumn, sortDirection);
  }

  const totalRecords = resolved.length;
  const start = Math.max(0, (page - 1) * pageSize);
  const pagedRows = resolved.slice(start, start + pageSize);

  return {
    rows: pagedRows,
    totalRecords,
    totalZoneMeters: totalZoneRes.data.items,
  };
}
