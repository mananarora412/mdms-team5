import { apiClient } from "../../../services/http";
import { isApiError, type PagedResult } from "../../../shared/types/api";
import {
  MeterAccessError,
  type MeterConsumptionSeries,
  type MeterDetailsMetadata,
  type MeterRecentReadingRow,
  type MeterRecentReadingsPage,
  type MeterUsageRange,
} from "../types/meterDetails";
import type { ZoneMeter, ZoneUser } from "../types/zone";

interface MeterDetailDto {
  meterId: number;
  meterNumber: string;
  ownerUserId: number;
  ownerName: string;
  ownerEmail: string;
  ownerPhone: string | null;
  zoneId: number;
  zoneName: string;
  address: string | null;
  status: string;
  installedDate: string | null;
  tariffCategory: string | null;
  lastReading: number | null;
  lastSyncedAt: string | null;
  lastReadingSource: string | null;
}

interface UserDto {
  userId: number;
  fullName: string;
  email: string;
  phone: string | null;
  role: "ZoneAdmin" | "Consumer" | "EnterpriseAdmin";
  status: string;
  zoneId: number | null;
  createdAt: string | null;
}

interface ChartSeriesDto {
  from: string;
  to: string;
  previousFrom: string;
  previousTo: string;
  unit: string;
  granularity: string;
  points: Array<{
    label: string;
    periodStart: string;
    periodEnd: string;
    currentKwh: number;
    previousKwh: number;
    hasData: boolean;
  }>;
}

interface MeterReadingListItemDto {
  readingId: number;
  meterId: number;
  meterNumber: string;
  ownerUserId: number;
  ownerName: string;
  zoneId: number;
  zoneName: string;
  readingTime: string;
  readingValue: number;
  consumption: number | null;
  source: string | null;
  notes: string | null;
}

function toZoneMeter(dto: MeterDetailDto): ZoneMeter {
  return {
    meterId: dto.meterId,
    meterNumber: dto.meterNumber,
    ownerUserId: dto.ownerUserId,
    zoneId: dto.zoneId,
    address: dto.address ?? "",
    status: dto.status,
    installedDate: dto.installedDate ?? "",
    tariffCategory: dto.tariffCategory ?? "",
    lastReading: dto.lastReading ?? 0,
    lastSynced: dto.lastSyncedAt ?? undefined,
    dataSource: dto.lastReadingSource ?? undefined,
  };
}

function toZoneUser(dto: UserDto): ZoneUser {
  return {
    userId: dto.userId,
    zoneId: dto.zoneId,
    fullName: dto.fullName,
    email: dto.email,
    phone: dto.phone ?? "",
    role: dto.role,
    status: dto.status,
    createdAt: dto.createdAt ?? "",
  };
}

/** Loads a meter detail and verifies it belongs to the currently selected zone. */
export async function getZoneMeterDetails(
  meterId: number,
  zoneId: number,
): Promise<MeterDetailsMetadata> {
  if (!Number.isInteger(meterId) || meterId <= 0) {
    throw new MeterAccessError("INVALID_ID", "The requested meter identifier is invalid.");
  }

  let meterDto: MeterDetailDto;
  try {
    const response = await apiClient.get<MeterDetailDto>(`/api/meters/${meterId}/details`, {
      params: { zoneId },
    });
    meterDto = response.data;
  } catch (error) {
    if (isApiError(error) && error.status === 404) {
      throw new MeterAccessError("NOT_FOUND", `Meter #${meterId} could not be found.`);
    }
    throw error;
  }

  if (meterDto.zoneId !== zoneId) {
    throw new MeterAccessError(
      "OUT_OF_ZONE",
      `Meter ${meterDto.meterNumber} does not belong to the currently selected zone.`,
    );
  }

  const ownerResponse = await apiClient.get<UserDto>(`/api/users/${meterDto.ownerUserId}`);
  return {
    meter: toZoneMeter(meterDto),
    owner: toZoneUser(ownerResponse.data),
  };
}

/** Loads the API-aggregated consumption series for the selected meter and range. */
export async function getMeterConsumptionSeries(
  meterId: number,
  timeRange: MeterUsageRange,
): Promise<MeterConsumptionSeries> {
  const response = await apiClient.get<ChartSeriesDto>("/api/analytics/consumption", {
    params: {
      scope: "meter",
      scopeId: meterId,
      meterId,
      timeRange,
    },
  });

  return {
    from: response.data.from,
    to: response.data.to,
    previousFrom: response.data.previousFrom,
    previousTo: response.data.previousTo,
    unit: response.data.unit,
    granularity: response.data.granularity,
    points: response.data.points.map((point, index) => ({
      bucketIndex: index + 1,
      label: point.label,
      periodStart: point.periodStart,
      periodEnd: point.periodEnd,
      currentKwh: point.currentKwh,
      previousKwh: point.previousKwh,
      isPartial: false,
    })),
  };
}

/** Loads recent readings from the server-paged readings endpoint. */
export async function getMeterRecentReadingsPage(
  meterId: number,
  page: number,
  pageSize: number,
): Promise<MeterRecentReadingsPage> {
  const response = await apiClient.get<PagedResult<MeterReadingListItemDto>>(
    "/api/meterreadings/paged",
    {
      params: {
        meterId,
        page,
        pageSize,
        sortBy: "readingTime",
        sortDir: "desc",
      },
    },
  );

  const rows: MeterRecentReadingRow[] = response.data.items.map((reading) => ({
    id: String(reading.readingId),
    timestamp: reading.readingTime,
    readingValue: reading.readingValue,
    consumption: reading.consumption,
    notes: reading.notes ?? reading.source ?? "Meter reading",
    isPartial: false,
  }));

  return {
    granularity: rows.length > 0 ? "hourly" : "none",
    rows,
    totalRecords: response.data.totalCount,
  };
}
