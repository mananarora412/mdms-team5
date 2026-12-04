import { apiClient } from "../../../services/http";
import type {
  ZoneCustomerRow,
  ZoneUserQuery,
  ZoneUsersPageResult,
} from "../types/user";
import type { ZoneMeter } from "../types/zone";

interface ApiPagedResult<T> {
  items: T[];
  page: number;
  pageSize: number;
  totalCount: number;
  totalPages: number;
  hasPrevious: boolean;
  hasNext: boolean;
}

interface UserListItemDto {
  userId: number;
  fullName: string;
  email: string;
  phone: string | null;
  role: string;
  status: string;
  zoneId: number | null;
  zoneName: string | null;
  meterCount: number;
  createdAt: string | null;
}

interface MeterListItemDto {
  meterId: number;
  meterNumber: string;
  ownerUserId: number;
  ownerName: string;
  zoneId: number;
  zoneName: string;
  address: string | null;
  status: string;
  installedDate: string | null;
  tariffCategory: string | null;
  lastReading: number | null;
}

function toCustomerRow(user: UserListItemDto): ZoneCustomerRow {
  return {
    userId: user.userId,
    zoneId: user.zoneId,
    fullName: user.fullName,
    email: user.email,
    phone: user.phone ?? "",
    role: "Consumer",
    status: user.status,
    createdAt: user.createdAt ?? "",
    meterCount: user.meterCount,
  };
}

/** Fetches the assigned-zone customers with API-side search, sorting and paging. */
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

  const params: Record<string, string | number> = {
    zoneId,
    role: "Consumer",
    page,
    pageSize,
  };
  if (search.trim()) params.search = search.trim();
  if (sortColumn && sortDirection) {
    params.sortBy = sortColumn;
    params.sortDir = sortDirection;
  }

  const totalParams = { zoneId, role: "Consumer", page: 1, pageSize: 1 };
  const [pageResponse, totalResponse] = await Promise.all([
    apiClient.get<ApiPagedResult<UserListItemDto>>("/api/users/paged", { params }),
    apiClient.get<ApiPagedResult<UserListItemDto>>("/api/users/paged", {
      params: totalParams,
    }),
  ]);

  return {
    rows: pageResponse.data.items.map(toCustomerRow),
    totalRecords: pageResponse.data.totalCount,
    totalZoneConsumers: totalResponse.data.totalCount,
  };
}

/** Fetches the customer's meters within the current zone for the details modal. */
export async function getZoneCustomerMeters(
  zoneId: number,
  ownerUserId: number,
): Promise<ZoneMeter[]> {
  const response = await apiClient.get<ApiPagedResult<MeterListItemDto>>("/api/meters/paged", {
    params: {
      zoneId,
      userId: ownerUserId,
      page: 1,
      pageSize: 100,
      sortBy: "meterNumber",
      sortDir: "asc",
    },
  });

  return response.data.items.map((meter) => ({
    meterId: meter.meterId,
    meterNumber: meter.meterNumber,
    ownerUserId: meter.ownerUserId,
    zoneId: meter.zoneId,
    address: meter.address ?? "",
    status: meter.status,
    installedDate: meter.installedDate ?? "",
    tariffCategory: meter.tariffCategory ?? "",
    lastReading: meter.lastReading ?? 0,
  }));
}
