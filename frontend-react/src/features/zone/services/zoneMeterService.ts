import { apiClient } from "../../../services/http";
import type {
  ZoneConsumerOption,
  ZoneMeterPageResult,
  ZoneMeterQuery,
  ZoneMeterRow,
} from "../types/meter";

interface ApiPagedResult<T> {
  items: T[];
  page: number;
  pageSize: number;
  totalCount: number;
  totalPages: number;
  hasPrevious: boolean;
  hasNext: boolean;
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

function toZoneMeterRow(meter: MeterListItemDto): ZoneMeterRow {
  return {
    meterId: meter.meterId,
    meterNumber: meter.meterNumber,
    ownerUserId: meter.ownerUserId,
    ownerName: meter.ownerName,
    zoneId: meter.zoneId,
    address: meter.address ?? "",
    status: meter.status,
    installedDate: meter.installedDate ?? "",
    tariffCategory: meter.tariffCategory ?? "",
    lastReading: meter.lastReading ?? 0,
  };
}

/** Loads the assigned-zone customer directory for the meter owner selector. */
export async function getZoneConsumers(zoneId: number): Promise<ZoneConsumerOption[]> {
  const response = await apiClient.get<ApiPagedResult<UserListItemDto>>("/api/users/paged", {
    params: {
      zoneId,
      role: "Consumer",
      page: 1,
      pageSize: 100,
      sortBy: "fullName",
      sortDir: "asc",
    },
  });

  return response.data.items.map((user) => ({
    userId: user.userId,
    fullName: user.fullName,
    email: user.email,
    status: user.status,
  }));
}

/** Fetches a server-filtered and paginated meter list for the requested zone. */
export async function getZoneMetersPage(
  query: ZoneMeterQuery,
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

  const params: Record<string, string | number> = { zoneId, page, pageSize };
  if (search.trim()) params.search = search.trim();
  if (status !== "all") params.status = status;
  if (sortColumn && sortDirection) {
    params.sortBy = sortColumn;
    params.sortDir = sortDirection;
  }

  const totalParams = { zoneId, page: 1, pageSize: 1 };
  const [pageResponse, totalResponse] = await Promise.all([
    apiClient.get<ApiPagedResult<MeterListItemDto>>("/api/meters/paged", { params }),
    apiClient.get<ApiPagedResult<MeterListItemDto>>("/api/meters/paged", {
      params: totalParams,
    }),
  ]);

  return {
    rows: pageResponse.data.items.map(toZoneMeterRow),
    totalRecords: pageResponse.data.totalCount,
    totalZoneMeters: totalResponse.data.totalCount,
  };
}
