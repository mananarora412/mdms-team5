import API from "../../../services/http";
import {
  MeterAccessError,
  type MeterConsumptionPoint,
  type MeterDetailsMetadata,
  type MeterRecentReadingRow,
  type MeterRecentReadingsPage,
  type MeterUsageRange,
} from "../types/meterDetails";
import type { PaginatedResponse, ZoneMeter, ZoneUser } from "../types/zone";

interface ConsumptionSeriesRecord {
  seriesId: number;
  scope: string;
  scopeId: number;
  timeRange: MeterUsageRange;
  bucketIndex: number;
  label: string;
  periodStart: string;
  periodEnd: string;
  currentKwh: number;
  previousKwh: number;
  isPartial: boolean;
}

interface HourlyMeterReadingRecord {
  id: string;
  readingId: number;
  meterId: number;
  readingTime: string;
  readingValue: number;
  consumption: number;
  notes?: string;
}

interface DailyMeterReadingRecord {
  id: string;
  dailyReadingId: number;
  meterId: number;
  readingDate: string;
  meterReading: number;
  consumption: number;
  notes?: string;
  isPartial?: boolean;
}

/**
 * Fetches meter metadata and its owner, enforcing current-zone scoping.
 */
export async function getZoneMeterDetails(
  meterId: number,
  zoneId: number,
): Promise<MeterDetailsMetadata> {
  if (!Number.isInteger(meterId) || meterId <= 0) {
    throw new MeterAccessError(
      "INVALID_ID",
      "The requested meter identifier is invalid.",
    );
  }

  const meterRes = await API.get<ZoneMeter[]>("/meters", {
    params: { meterId },
  });
  const meter = meterRes.data[0];

  if (!meter) {
    throw new MeterAccessError(
      "NOT_FOUND",
      `Meter #${meterId} could not be found.`,
    );
  }

  if (meter.zoneId !== zoneId) {
    throw new MeterAccessError(
      "OUT_OF_ZONE",
      `Meter ${meter.meterNumber} does not belong to the currently selected zone.`,
    );
  }

  const ownerRes = await API.get<ZoneUser[]>("/users", {
    params: { userId: meter.ownerUserId },
  });

  return {
    meter,
    owner: ownerRes.data[0] ?? null,
  };
}

/**
 * Fetches meter-level consumption series for the selected time range.
 */
export async function getMeterConsumptionSeries(
  meterId: number,
  timeRange: MeterUsageRange,
): Promise<MeterConsumptionPoint[]> {
  const response = await API.get<ConsumptionSeriesRecord[]>(
    "/consumptionSeries",
    {
      params: {
        scope: "meter",
        scopeId: meterId,
        timeRange,
        _sort: "bucketIndex",
      },
    },
  );

  return response.data.map((row) => ({
    bucketIndex: row.bucketIndex,
    label: row.label,
    periodStart: row.periodStart,
    periodEnd: row.periodEnd,
    currentKwh: row.currentKwh,
    previousKwh: row.previousKwh,
    isPartial: Boolean(row.isPartial),
  }));
}

/**
 * Fetches paginated recent readings for a meter, most recent first.
 * Uses hourly `meterReadings` when available and falls back to historical
 * `meterDailyReadings` when hourly telemetry is unavailable.
 */
export async function getMeterRecentReadingsPage(
  meterId: number,
  page: number,
  pageSize: number,
): Promise<MeterRecentReadingsPage> {
  const hourlyRes = await API.get<PaginatedResponse<HourlyMeterReadingRecord>>(
    "/meterReadings",
    {
      params: {
        meterId,
        _sort: "-readingTime",
        _page: page,
        _per_page: pageSize,
      },
    },
  );

  if (hourlyRes.data.items > 0) {
    const rows: MeterRecentReadingRow[] = hourlyRes.data.data.map((r) => ({
      id: `hourly-${r.readingId ?? r.id}`,
      timestamp: r.readingTime,
      readingValue:
        typeof r.readingValue === "number" ? r.readingValue : null,
      consumption: typeof r.consumption === "number" ? r.consumption : null,
      notes: r.notes ?? "Hourly telemetry",
      isPartial: false,
    }));

    return {
      granularity: "hourly",
      rows,
      totalRecords: hourlyRes.data.items,
    };
  }

  const dailyRes = await API.get<PaginatedResponse<DailyMeterReadingRecord>>(
    "/meterDailyReadings",
    {
      params: {
        meterId,
        _sort: "-readingDate",
        _page: page,
        _per_page: pageSize,
      },
    },
  );

  if (dailyRes.data.items > 0) {
    const rows: MeterRecentReadingRow[] = dailyRes.data.data.map((r) => ({
      id: `daily-${r.dailyReadingId ?? r.id}`,
      timestamp: r.readingDate,
      readingValue:
        typeof r.meterReading === "number" ? r.meterReading : null,
      consumption: typeof r.consumption === "number" ? r.consumption : null,
      notes: r.notes ?? "Daily summary",
      isPartial: Boolean(r.isPartial),
    }));

    return {
      granularity: "daily",
      rows,
      totalRecords: dailyRes.data.items,
    };
  }

  return {
    granularity: "none",
    rows: [],
    totalRecords: 0,
  };
}
