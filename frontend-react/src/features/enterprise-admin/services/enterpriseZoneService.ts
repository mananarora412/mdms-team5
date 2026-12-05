import { apiClient } from "../../../services/http";
import type { PagedResult } from "../../../shared/types/api";
import type {
  Alert as ZoneDetailAlert,
  ConsumptionSeries as ZoneDetailConsumptionSeries,
  Meter as ZoneDetailMeter,
  User as ZoneDetailUser,
  Zone as ZoneDetailZone,
} from "../types/EnterpriseZoneDetails";

export interface EnterpriseZoneListItemDto {
  zoneId: number;
  zoneName: string;
  location: string | null;
  pincode: string | null;
  description: string | null;
  status: string;
  createdAt: string | null;
  adminUserId: number | null;
  adminName: string | null;
  meterCount: number;
  activeMeterCount: number;
  customerCount: number;
  latitude?: number | null;
  longitude?: number | null;
}

interface EnterpriseMapSummaryDto { zones: Array<{ zoneId: number; latitude: number | null; longitude: number | null }> }

export interface EnterpriseZoneAdminDto {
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

export interface EnterpriseOverviewCounts {
  totalZones: number;
  activeZones: number;
  totalMeters: number;
}

export interface EnterpriseZoneListQuery {
  page: number;
  pageSize: number;
  search?: string;
  status?: string;
  sortBy?: string;
  sortDir?: "asc" | "desc";
}

export async function getZoneManagementData(query: EnterpriseZoneListQuery) {
  const [zonePage, admins, overview, consumers, mapSummary] = await Promise.all([
    apiClient.get<PagedResult<EnterpriseZoneListItemDto>>("/api/zones/paged", {
      params: query,
    }),
    apiClient.get<PagedResult<EnterpriseZoneAdminDto>>("/api/users/paged", {
      params: { role: "ZoneAdmin", page: 1, pageSize: 100, sortBy: "fullName", sortDir: "asc" },
    }),
    apiClient.get<EnterpriseOverviewCounts>("/api/dashboards/enterprise"),
    apiClient.get<PagedResult<EnterpriseZoneAdminDto>>("/api/users/paged", {
      params: { role: "Consumer", page: 1, pageSize: 1 },
    }),
    apiClient.get<EnterpriseMapSummaryDto>("/api/dashboards/enterprise/map"),
  ]);

  const coordinates = new Map(mapSummary.data.zones.map((zone) => [zone.zoneId, zone]));
  const zoneItems = zonePage.data.items.map((zone) => ({ ...zone, latitude: coordinates.get(zone.zoneId)?.latitude ?? null, longitude: coordinates.get(zone.zoneId)?.longitude ?? null }));

  return {
    zones: { ...zonePage.data, items: zoneItems },
    zoneAdmins: admins.data.items,
    overview: overview.data,
    totalConsumers: consumers.data.totalCount,
  };
}

export interface EnterpriseZoneDetailsQuery {
  usersPage: number;
  metersPage: number;
  alertsPage: number;
  usersSortBy: string;
  usersSortDir: "asc" | "desc";
  metersSortBy: string;
  metersSortDir: "asc" | "desc";
  alertsSortBy: string;
  alertsSortDir: "asc" | "desc";
}

export const ENTERPRISE_ZONE_USERS_PAGE_SIZE = 8;
export const ENTERPRISE_ZONE_METERS_PAGE_SIZE = 8;
export const ENTERPRISE_ZONE_ALERTS_PAGE_SIZE = 5;

export async function getEnterpriseZoneDetailsData(
  zoneId: number,
  query: EnterpriseZoneDetailsQuery,
) {
  const zoneResponse = await apiClient.get<{
    zoneId: number;
    zoneName: string;
    location: string | null;
    pincode: string | null;
    description: string | null;
    status: string;
    adminUserId: number | null;
    meterCount: number;
    activeMeterCount: number;
    customerCount: number;
  }>(`/api/zones/${zoneId}/details`);

  const [usersResponse, metersResponse, alertsResponse, dashboardResponse, adminResponse] = await Promise.all([
    apiClient.get<PagedResult<EnterpriseZoneAdminDto & { phone?: string | null }>>("/api/users/paged", {
      params: { zoneId, page: query.usersPage, pageSize: ENTERPRISE_ZONE_USERS_PAGE_SIZE, sortBy: query.usersSortBy, sortDir: query.usersSortDir },
    }),
    apiClient.get<PagedResult<{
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
    }>>("/api/meters/paged", {
      params: { zoneId, page: query.metersPage, pageSize: ENTERPRISE_ZONE_METERS_PAGE_SIZE, sortBy: query.metersSortBy, sortDir: query.metersSortDir },
    }),
    apiClient.get<PagedResult<{
      alertId: number;
      zoneId: number;
      meterId: number | null;
      meterNumber: string | null;
      title: string;
      description: string | null;
      severity: string;
      status: string;
      createdAt: string | null;
    }>>("/api/alerts/paged", {
      params: { zoneId, page: query.alertsPage, pageSize: ENTERPRISE_ZONE_ALERTS_PAGE_SIZE, sortBy: query.alertsSortBy, sortDir: query.alertsSortDir },
    }),
    apiClient.get<{
      currentTotalKwh: number;
      previousAvgPerMeterKwh: number | null;
      currentPeriodLabel: string | null;
      comparisonPeriodLabel: string | null;
    }>("/api/dashboards/zone", { params: { zoneId } }),
    zoneResponse.data.adminUserId
      ? apiClient.get<{
          userId: number;
          fullName: string;
          email: string;
          phone: string | null;
          role: string;
          status: string;
          zoneId: number | null;
        }>(`/api/users/${zoneResponse.data.adminUserId}`)
      : Promise.resolve(null),
  ]);

  const zone: ZoneDetailZone = {
    id: String(zoneId),
    ...zoneResponse.data,
    location: zoneResponse.data.location ?? "",
    pincode: zoneResponse.data.pincode ?? undefined,
    description: zoneResponse.data.description ?? undefined,
    adminUserId: zoneResponse.data.adminUserId ?? undefined,
  };
  const users: ZoneDetailUser[] = usersResponse.data.items.map((user) => ({
    id: String(user.userId),
    userId: user.userId,
    zoneId: user.zoneId ?? undefined,
    fullName: user.fullName,
    email: user.email,
    phone: user.phone ?? "",
    role: user.role,
    status: user.status,
  }));
  const zoneAdmin: ZoneDetailUser | undefined = adminResponse?.data ? {
    id: String(adminResponse.data.userId),
    userId: adminResponse.data.userId,
    zoneId: adminResponse.data.zoneId ?? undefined,
    fullName: adminResponse.data.fullName,
    email: adminResponse.data.email,
    phone: adminResponse.data.phone ?? "",
    role: adminResponse.data.role,
    status: adminResponse.data.status,
  } : undefined;
  const meters: ZoneDetailMeter[] = metersResponse.data.items.map((meter) => ({
    id: String(meter.meterId),
    meterId: meter.meterId,
    ownerUserId: meter.ownerUserId,
    zoneId: meter.zoneId,
    meterNumber: meter.meterNumber,
    ownerName: meter.ownerName,
    address: meter.address ?? "",
    status: meter.status,
    installedDate: meter.installedDate ?? undefined,
    tariffCategory: meter.tariffCategory ?? undefined,
    lastReading: meter.lastReading ?? undefined,
  }));
  const alerts: ZoneDetailAlert[] = alertsResponse.data.items.map((alert) => ({
    id: String(alert.alertId),
    zoneId: alert.zoneId,
    meterId: alert.meterId ?? undefined,
    meterNumber: alert.meterNumber ?? undefined,
    title: alert.title,
    description: alert.description ?? undefined,
    severity: alert.severity,
    status: alert.status,
    createdAt: alert.createdAt ?? undefined,
  }));
  const consumptionSeries: ZoneDetailConsumptionSeries[] = [{
    id: `zone-${zoneId}`,
    zoneId,
    scope: "zone",
    scopeId: zoneId,
    currentKwh: dashboardResponse.data.currentTotalKwh,
    previousKwh: dashboardResponse.data.previousAvgPerMeterKwh ?? 0,
    label: dashboardResponse.data.currentPeriodLabel ?? "Current period",
    timeRange: dashboardResponse.data.comparisonPeriodLabel ?? "Previous period",
  }];

  return {
    zones: [zone],
    zoneAdmin,
    users: { ...usersResponse.data, items: users },
    meters: { ...metersResponse.data, items: meters },
    alerts: { ...alertsResponse.data, items: alerts },
    consumptionSeries,
  };
}
