import { apiClient } from "../../../services/http";
import type { PagedResult } from "../../../shared/types/api";
import type { UserRow, Zone } from "../types/EnterpriseUsers";
import { formatLocalizedDateTime } from "../../../shared/i18n/format";
import { getIntlLocale } from "../../../shared/i18n/i18n";
import { resolveEnterpriseTimeZone } from "../../../shared/i18n/enterpriseConfig";

export type EnterpriseUserRole = "EnterpriseAdmin" | "ZoneAdmin" | "Consumer";

export interface EnterpriseUserQuery {
  role: EnterpriseUserRole;
  page: number;
  pageSize: number;
  search?: string;
  zoneId?: number;
  status?: string;
  year?: number;
  sortBy?: string;
  sortDir?: "asc" | "desc";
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

interface ZoneListItemDto {
  zoneId: number;
  zoneName: string;
  location: string | null;
}

interface UserStatusAnalyticsDto {
  year: number;
  totalUsers: number;
  activeUsers: number;
  deactivatedUsers: number;
  pendingUsers: number;
  availableYears: number[];
  breakdown: Array<{ status: string; count: number; percentage: number }>;
}

export async function getEnterpriseUsersData(query: EnterpriseUserQuery) {
  const [users, zones, analytics, enterpriseAdmins, zoneAdmins, consumers] = await Promise.all([
    apiClient.get<PagedResult<UserListItemDto>>("/api/users/paged", { params: query }),
    apiClient.get<PagedResult<ZoneListItemDto>>("/api/zones/paged", {
      params: { page: 1, pageSize: 100, sortBy: "zoneName", sortDir: "asc" },
    }),
    apiClient.get<UserStatusAnalyticsDto>("/api/analytics/user-status", {
      params: { year: query.year, role: query.role },
    }),
    apiClient.get<PagedResult<UserListItemDto>>("/api/users/paged", { params: { role: "EnterpriseAdmin", page: 1, pageSize: 1 } }),
    apiClient.get<PagedResult<UserListItemDto>>("/api/users/paged", { params: { role: "ZoneAdmin", page: 1, pageSize: 1 } }),
    apiClient.get<PagedResult<UserListItemDto>>("/api/users/paged", { params: { role: "Consumer", page: 1, pageSize: 1 } }),
  ]);

  const rows: UserRow[] = users.data.items.map((user) => {
    const joinedYear = user.createdAt
      ? new Intl.DateTimeFormat(getIntlLocale(), {
        year: "numeric",
        timeZone: resolveEnterpriseTimeZone(),
      }).format(new Date(user.createdAt))
      : "—";
    return {
      id: String(user.userId),
      userId: user.userId,
      fullName: user.fullName,
      email: user.email,
      phone: user.phone ?? "—",
      role: user.role,
      zoneName: user.zoneName ?? "Enterprise",
      status: user.status,
      createdAt: user.createdAt
        ? formatLocalizedDateTime(user.createdAt, { day: "2-digit", month: "2-digit", year: "numeric" })
        : "—",
      joinedYear,
    };
  });
  const mappedZones: Zone[] = zones.data.items.map((zone) => ({
    id: String(zone.zoneId),
    zoneId: zone.zoneId,
    zoneName: zone.zoneName,
    location: zone.location ?? "",
  }));

  return {
    rows,
    page: users.data,
    zones: mappedZones,
    analytics: analytics.data,
    roleCounts: {
      EnterpriseAdmin: enterpriseAdmins.data.totalCount,
      ZoneAdmin: zoneAdmins.data.totalCount,
      Consumer: consumers.data.totalCount,
    },
  };
}
