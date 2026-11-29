import API from "../../../services/http";
import type {
  ZoneCustomerRow,
  ZoneUserQuery,
  ZoneUsersPageResult,
} from "../types/user";
import type { PaginatedResponse, ZoneMeter, ZoneUser } from "../types/zone";

function buildMeterCountMap(meters: ZoneMeter[]): Map<number, number> {
  const counts = new Map<number, number>();
  for (const meter of meters) {
    counts.set(meter.ownerUserId, (counts.get(meter.ownerUserId) ?? 0) + 1);
  }
  return counts;
}

function attachMeterCount(
  user: ZoneUser,
  meterCountMap: Map<number, number>,
): ZoneCustomerRow {
  return {
    ...user,
    meterCount: meterCountMap.get(user.userId) ?? 0,
  };
}

function buildJsonServerSortParam(
  sortColumn?: ZoneUserQuery["sortColumn"],
  sortDirection?: ZoneUserQuery["sortDirection"],
): string | undefined {
  if (!sortColumn || !sortDirection || sortColumn === "meterCount") {
    return undefined;
  }
  return sortDirection === "desc" ? `-${sortColumn}` : sortColumn;
}

function sortCustomerRows(
  rows: ZoneCustomerRow[],
  sortColumn?: ZoneUserQuery["sortColumn"],
  sortDirection?: ZoneUserQuery["sortDirection"],
): ZoneCustomerRow[] {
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
 * Fetches zone-scoped Consumer users with derived meter counts, search,
 * sorting, and pagination.
 *
 * Avoids N+1 meter-count requests by fetching zone-scoped meters once per query
 * and aggregating counts by `ownerUserId`.
 */
export async function getZoneUsersPage(
  query: ZoneUserQuery,
): Promise<ZoneUsersPageResult> {
  const {
    zoneId,
    search = "",
    sortColumn,
    sortDirection,
    page,
    pageSize,
  } = query;

  const trimmedSearch = search.trim().toLowerCase();
  const needsClientResolution =
    trimmedSearch.length > 0 || sortColumn === "meterCount";

  const metersPromise = API.get<ZoneMeter[]>("/meters", {
    params: { zoneId },
  });

  const totalConsumersPromise = API.get<PaginatedResponse<ZoneUser>>(
    "/users",
    {
      params: {
        zoneId,
        role: "Consumer",
        _page: 1,
        _per_page: 1,
      },
    },
  );

  if (!needsClientResolution) {
    const serverSort = buildJsonServerSortParam(sortColumn, sortDirection);
    const params: Record<string, string | number> = {
      zoneId,
      role: "Consumer",
      _page: page,
      _per_page: pageSize,
    };
    if (serverSort) {
      params._sort = serverSort;
    }

    const [usersRes, metersRes, totalConsumersRes] = await Promise.all([
      API.get<PaginatedResponse<ZoneUser>>("/users", { params }),
      metersPromise,
      totalConsumersPromise,
    ]);

    const meterCountMap = buildMeterCountMap(metersRes.data);
    return {
      rows: usersRes.data.data.map((u) => attachMeterCount(u, meterCountMap)),
      totalRecords: usersRes.data.items,
      totalZoneConsumers: totalConsumersRes.data.items,
    };
  }

  // Fallback for multi-field search (ID, name, email, phone) or derived
  // meterCount sorting: strictly scoped to `zoneId` and `role: "Consumer"`.
  const serverSort = buildJsonServerSortParam(sortColumn, sortDirection);
  const usersParams: Record<string, string | number> = {
    zoneId,
    role: "Consumer",
  };
  if (serverSort) {
    usersParams._sort = serverSort;
  }

  const [usersRes, metersRes, totalConsumersRes] = await Promise.all([
    API.get<ZoneUser[]>("/users", { params: usersParams }),
    metersPromise,
    totalConsumersPromise,
  ]);

  const meterCountMap = buildMeterCountMap(metersRes.data);
  let resolved = usersRes.data.map((u) => attachMeterCount(u, meterCountMap));

  if (trimmedSearch.length > 0) {
    resolved = resolved.filter(
      (row) =>
        String(row.userId).includes(trimmedSearch) ||
        row.fullName.toLowerCase().includes(trimmedSearch) ||
        row.email.toLowerCase().includes(trimmedSearch) ||
        row.phone.toLowerCase().includes(trimmedSearch),
    );
  }

  if (sortColumn === "meterCount" && sortDirection) {
    resolved = sortCustomerRows(resolved, sortColumn, sortDirection);
  }

  const totalRecords = resolved.length;
  const start = Math.max(0, (page - 1) * pageSize);
  const pagedRows = resolved.slice(start, start + pageSize);

  return {
    rows: pagedRows,
    totalRecords,
    totalZoneConsumers: totalConsumersRes.data.items,
  };
}

/**
 * Fetches meters owned by a specific customer within the current zone.
 */
export async function getZoneCustomerMeters(
  zoneId: number,
  ownerUserId: number,
): Promise<ZoneMeter[]> {
  const response = await API.get<ZoneMeter[]>("/meters", {
    params: {
      zoneId,
      ownerUserId,
      _sort: "meterNumber",
    },
  });
  return response.data;
}
