import { apiClient } from "../../../services/http";
import type { PagedResult } from "../../../shared/types/api";
import type { Meter, Zone, ConsumptionSeries } from "../types/EnterpriseMeters";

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

interface ZoneListItemDto {
  zoneId: number;
  zoneName: string;
  location: string | null;
  status: string;
}

interface EnterpriseDashboardDto {
  totalMeters: number;
  activeMeters: number;
  deactivatedMeters: number;
  zoneConsumptionAverages: Array<{
    zoneId: number;
    zoneName: string;
    totalConsumptionKwh: number;
  }>;
}

export interface EnterpriseMeterQuery {
  page: number;
  pageSize: number;
  search?: string;
  status?: string;
  zoneId?: number;
  sortBy?: string;
  sortDir?: "asc" | "desc";
}

export interface BulkCommandSubmission {
  requestId: number;
  correlationId: string;
  commandType: string;
  totalCount: number;
  status: string;
  createdAtUtc: string;
}

export interface EnterpriseCommandBatch {
  requestId: number;
  correlationId: string;
  requestedByName: string;
  requestedByRole: string;
  commandType: string;
  totalCount: number;
  status: string;
  createdAtUtc: string;
  completedAtUtc: string | null;
}

export interface EnterpriseCommandSummary {
  requestId: number;
  correlationId: string;
  commandType: string;
  status: string;
  totalCount: number;
  pendingCount: number;
  queuedCount: number;
  processingCount: number;
  succeededCount: number;
  failedCount: number;
  createdAtUtc: string;
  completedAtUtc: string | null;
}

export interface EnterpriseMeterCommand {
  commandId: number;
  requestId: number;
  meterId: number;
  meterNumber: string;
  zoneId: number;
  commandType: string;
  status: string;
  attemptCount: number;
  resultSummary: string | null;
  resultPayloadJson: string | null;
  errorMessage: string | null;
  queuedAtUtc: string | null;
  claimedAtUtc: string | null;
  completedAtUtc: string | null;
}

export async function submitEnterpriseMeterCommand(commandType: "PingMeter" | "RequestLatestReading", meterIds: number[]) {
  const { data } = await apiClient.post<BulkCommandSubmission>("/api/meter-commands/bulk", { commandType, meterIds });
  return data;
}

export async function getEnterpriseCommandSummary(requestId: number) {
  const { data } = await apiClient.get<EnterpriseCommandSummary>(`/api/meter-commands/${requestId}`);
  return data;
}

export async function getEnterpriseCommandHistory(query: { page: number; pageSize: number }) {
  const { data } = await apiClient.get<PagedResult<EnterpriseCommandBatch>>("/api/meter-commands/paged", { params: query });
  return data;
}

export async function getEnterpriseCommandResults(requestId: number, query: { page: number; pageSize: number }) {
  const { data } = await apiClient.get<PagedResult<EnterpriseMeterCommand>>(`/api/meter-commands/${requestId}/commands`, { params: query });
  return data;
}

export async function getEnterpriseMetersData(query: EnterpriseMeterQuery) {
  const [meters, zones, dashboard] = await Promise.all([
    apiClient.get<PagedResult<MeterListItemDto>>("/api/meters/paged", { params: query }),
    apiClient.get<PagedResult<ZoneListItemDto>>("/api/zones/paged", {
      params: { page: 1, pageSize: 100, sortBy: "zoneName", sortDir: "asc" },
    }),
    apiClient.get<EnterpriseDashboardDto>("/api/dashboards/enterprise"),
  ]);

  const mappedMeters: Meter[] = meters.data.items.map((meter) => ({
    id: String(meter.meterId),
    meterId: meter.meterId,
    ownerUserId: meter.ownerUserId,
    ownerName: meter.ownerName,
    zoneId: meter.zoneId,
    zoneName: meter.zoneName,
    meterNumber: meter.meterNumber,
    address: meter.address ?? "",
    status: meter.status,
    installedDate: meter.installedDate ?? undefined,
    tariffCategory: meter.tariffCategory ?? undefined,
    lastReading: meter.lastReading ?? undefined,
  }));
  const mappedZones: Zone[] = zones.data.items.map((zone) => ({
    id: String(zone.zoneId),
    zoneId: zone.zoneId,
    zoneName: zone.zoneName,
    location: zone.location ?? "",
  }));
  const consumption: ConsumptionSeries[] = dashboard.data.zoneConsumptionAverages.map((zone) => ({
    id: String(zone.zoneId),
    zoneId: zone.zoneId,
    scope: "zone",
    scopeId: zone.zoneId,
    currentKwh: zone.totalConsumptionKwh,
    timeRange: "Month",
  }));

  return {
    meters: mappedMeters,
    zones: mappedZones,
    consumption,
    page: meters.data.page,
    pageSize: meters.data.pageSize,
    totalCount: meters.data.totalCount,
    overview: dashboard.data,
  };
}
