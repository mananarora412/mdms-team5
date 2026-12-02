import API from "../../../services/http";
import type {
  ReportGranularity,
  ZoneReportBounds,
  ZoneReportBucket,
  ZoneReportData,
  ZoneReportFilters,
} from "../types/reports";
import type { PaginatedResponse, ZoneMeter } from "../types/zone";

interface DailyReadingRecord {
  dailyReadingId: number;
  meterId: number;
  zoneId: number;
  readingDate: string;
  consumption: number | null;
  isPartial?: boolean;
}

const SHORT_DAY_FORMATTER = new Intl.DateTimeFormat("en-US", {
  month: "short",
  day: "numeric",
  timeZone: "UTC",
});

const FULL_DAY_FORMATTER = new Intl.DateTimeFormat("en-US", {
  month: "short",
  day: "numeric",
  year: "numeric",
  timeZone: "UTC",
});

const MONTH_FORMATTER = new Intl.DateTimeFormat("en-US", {
  month: "short",
  year: "numeric",
  timeZone: "UTC",
});

function round2(value: number): number {
  return Math.round(value * 100) / 100;
}

function addUtcDays(isoDate: string, days: number): string {
  const date = new Date(`${isoDate}T00:00:00Z`);
  date.setUTCDate(date.getUTCDate() + days);
  return date.toISOString().slice(0, 10);
}

function diffDaysInclusive(startDate: string, endDate: string): number {
  const start = new Date(`${startDate}T00:00:00Z`).getTime();
  const end = new Date(`${endDate}T00:00:00Z`).getTime();
  return Math.floor((end - start) / 86_400_000) + 1;
}

function getMondayStart(isoDate: string): string {
  const date = new Date(`${isoDate}T00:00:00Z`);
  const day = date.getUTCDay(); // 0 = Sun, 1 = Mon, ...
  const diffToMonday = day === 0 ? -6 : 1 - day;
  date.setUTCDate(date.getUTCDate() + diffToMonday);
  return date.toISOString().slice(0, 10);
}

function chooseGranularity(startDate: string, endDate: string): ReportGranularity {
  const days = diffDaysInclusive(startDate, endDate);
  if (days <= 45) return "daily";
  if (days <= 180) return "weekly";
  return "monthly";
}

function formatBucketLabel(
  key: string,
  granularity: ReportGranularity,
): string {
  if (granularity === "daily") {
    const parsed = new Date(`${key}T00:00:00Z`);
    return Number.isNaN(parsed.getTime()) ? key : SHORT_DAY_FORMATTER.format(parsed);
  }
  if (granularity === "weekly") {
    const parsed = new Date(`${key}T00:00:00Z`);
    return Number.isNaN(parsed.getTime())
      ? key
      : `Wk ${SHORT_DAY_FORMATTER.format(parsed)}`;
  }
  const parsed = new Date(`${key}-01T00:00:00Z`);
  return Number.isNaN(parsed.getTime()) ? key : MONTH_FORMATTER.format(parsed);
}

export function formatReportPeriodRange(bucket: ZoneReportBucket, granularity: ReportGranularity): string {
  if (granularity === "daily") {
    const parsed = new Date(`${bucket.periodStart}T00:00:00Z`);
    return Number.isNaN(parsed.getTime())
      ? bucket.periodStart
      : FULL_DAY_FORMATTER.format(parsed);
  }
  if (granularity === "weekly") {
    const startParsed = new Date(`${bucket.periodStart}T00:00:00Z`);
    const endParsed = new Date(`${bucket.periodEnd}T00:00:00Z`);
    if (Number.isNaN(startParsed.getTime()) || Number.isNaN(endParsed.getTime())) {
      return `${bucket.periodStart} – ${bucket.periodEnd}`;
    }
    return `${SHORT_DAY_FORMATTER.format(startParsed)} – ${FULL_DAY_FORMATTER.format(endParsed)}`;
  }
  const parsed = new Date(`${bucket.key}-01T00:00:00Z`);
  return Number.isNaN(parsed.getTime()) ? bucket.key : MONTH_FORMATTER.format(parsed);
}

/**
 * Fetches zone-scoped meters and the earliest/latest available `meterDailyReadings`
 * dates so default report dates are derived from actual data rather than hardcoded.
 */
export async function getZoneReportBounds(
  zoneId: number,
): Promise<ZoneReportBounds> {
  const [metersRes, earliestRes, latestRes] = await Promise.all([
    API.get<ZoneMeter[]>("/meters", {
      params: { zoneId, _sort: "meterNumber" },
    }),
    API.get<PaginatedResponse<DailyReadingRecord>>("/meterDailyReadings", {
      params: { zoneId, _sort: "readingDate", _page: 1, _per_page: 1 },
    }),
    API.get<PaginatedResponse<DailyReadingRecord>>("/meterDailyReadings", {
      params: { zoneId, _sort: "-readingDate", _page: 1, _per_page: 1 },
    }),
  ]);

  const minDate = earliestRes.data.data[0]?.readingDate ?? "";
  const maxDate = latestRes.data.data[0]?.readingDate ?? "";

  let defaultStartDate = minDate;
  const defaultEndDate = maxDate;

  if (maxDate) {
    const thirtyDaysBack = addUtcDays(maxDate, -29);
    defaultStartDate =
      minDate && thirtyDaysBack < minDate ? minDate : thirtyDaysBack;
  }

  return {
    minDate,
    maxDate,
    defaultStartDate,
    defaultEndDate,
    meters: metersRes.data,
  };
}

/**
 * Queries `meterDailyReadings` using JSON Server date-range and zone/meter filters,
 * then aggregates into consistent chart and summary-table buckets.
 */
export async function getZoneReportData(
  filters: ZoneReportFilters,
): Promise<ZoneReportData> {
  const { zoneId, startDate, endDate, meterId } = filters;

  const params: Record<string, string | number> = {
    zoneId,
    "readingDate:gte": startDate,
    "readingDate:lte": endDate,
    _sort: "readingDate",
  };

  if (meterId !== "all") {
    params.meterId = meterId;
  }

  const response = await API.get<DailyReadingRecord[]>("/meterDailyReadings", {
    params,
  });

  const rows = response.data;
  const granularity = chooseGranularity(startDate, endDate);

  interface BucketAccumulator {
    key: string;
    periodStart: string;
    periodEnd: string;
    sumKwh: number;
    validConsumptionCount: number;
    readingCount: number;
    meterIds: Set<number>;
    isPartial: boolean;
  }

  const bucketMap = new Map<string, BucketAccumulator>();
  let totalValidSum = 0;
  let totalValidCount = 0;
  let missingConsumptionCount = 0;

  for (const row of rows) {
    const bucketKey =
      granularity === "daily"
        ? row.readingDate
        : granularity === "weekly"
          ? getMondayStart(row.readingDate)
          : row.readingDate.slice(0, 7);

    let acc = bucketMap.get(bucketKey);
    if (!acc) {
      acc = {
        key: bucketKey,
        periodStart: row.readingDate,
        periodEnd: row.readingDate,
        sumKwh: 0,
        validConsumptionCount: 0,
        readingCount: 0,
        meterIds: new Set<number>(),
        isPartial: false,
      };
      bucketMap.set(bucketKey, acc);
    }

    if (row.readingDate < acc.periodStart) acc.periodStart = row.readingDate;
    if (row.readingDate > acc.periodEnd) acc.periodEnd = row.readingDate;

    acc.readingCount += 1;
    acc.meterIds.add(row.meterId);
    if (row.isPartial) acc.isPartial = true;

    if (typeof row.consumption === "number" && Number.isFinite(row.consumption)) {
      acc.sumKwh += row.consumption;
      acc.validConsumptionCount += 1;
      totalValidSum += row.consumption;
      totalValidCount += 1;
    } else {
      missingConsumptionCount += 1;
    }
  }

  const buckets: ZoneReportBucket[] = Array.from(bucketMap.values())
    .sort((a, b) => a.key.localeCompare(b.key))
    .map((acc) => {
      const totalKwh =
        acc.validConsumptionCount > 0 ? round2(acc.sumKwh) : null;
      const avgPerReadingKwh =
        acc.validConsumptionCount > 0
          ? round2(acc.sumKwh / acc.validConsumptionCount)
          : null;

      return {
        key: acc.key,
        label: formatBucketLabel(acc.key, granularity),
        periodStart: acc.periodStart,
        periodEnd: acc.periodEnd,
        totalKwh,
        avgPerReadingKwh,
        readingCount: acc.readingCount,
        meterCount: acc.meterIds.size,
        isPartial: acc.isPartial,
      };
    });

  return {
    granularity,
    buckets,
    totalConsumptionKwh: totalValidCount > 0 ? round2(totalValidSum) : null,
    totalReadings: rows.length,
    missingConsumptionCount,
  };
}
