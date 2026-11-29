import API from "../../../services/http";
import type {
  ZoneConsumptionPoint,
  ZoneDashboardData,
} from "../types/dashboard";
import type { PaginatedResponse, ZoneAlert, ZoneMeter } from "../types/zone";

interface ConsumptionSeriesRecord {
  seriesId: number;
  scope: string;
  scopeId: number;
  zoneId: number | null;
  timeRange: "Day" | "Week" | "Month" | "Year";
  bucketIndex: number;
  label: string;
  periodStart: string;
  periodEnd: string;
  currentKwh: number;
  previousKwh: number;
  isPartial: boolean;
}

interface MeterDailyReadingRecord {
  dailyReadingId: number;
  meterId: number;
  zoneId: number;
  readingDate: string;
  consumption: number;
  isPartial: boolean;
}

const MONTH_FORMATTER = new Intl.DateTimeFormat("en-US", {
  month: "short",
  year: "numeric",
  timeZone: "UTC",
});

const DAY_FORMATTER = new Intl.DateTimeFormat("en-US", {
  month: "short",
  day: "numeric",
  timeZone: "UTC",
});

function formatIsoDay(isoDate: string): string {
  const parsed = new Date(`${isoDate}T00:00:00Z`);
  if (Number.isNaN(parsed.getTime())) return isoDate;
  return DAY_FORMATTER.format(parsed);
}

function formatMonthYear(isoDate: string): string {
  const parsed = new Date(`${isoDate}T00:00:00Z`);
  if (Number.isNaN(parsed.getTime())) return isoDate;
  return MONTH_FORMATTER.format(parsed);
}

function formatSeriesRangeLabel(series: ZoneConsumptionPoint[]): string | null {
  if (series.length === 0) return null;
  const first = series[0];
  const last = series[series.length - 1];
  const lastYear = new Date(`${last.periodEnd}T00:00:00Z`).getUTCFullYear();
  return `${formatIsoDay(first.periodStart)} – ${formatIsoDay(last.periodEnd)}, ${lastYear}`;
}

function formatDaySpanLabel(startDate: string, endDate: string): string {
  const endYear = new Date(`${endDate}T00:00:00Z`).getUTCFullYear();
  return `${formatIsoDay(startDate)} – ${formatIsoDay(endDate)}, ${endYear}`;
}

function mapSeriesPoint(row: ConsumptionSeriesRecord): ZoneConsumptionPoint {
  return {
    bucketIndex: row.bucketIndex,
    label: row.label,
    periodStart: row.periodStart,
    periodEnd: row.periodEnd,
    currentKwh: row.currentKwh,
    previousKwh: row.previousKwh,
    isPartial: row.isPartial,
  };
}

/**
 * Fetches zone-scoped meters, alerts, pre-aggregated `consumptionSeries` (Week & Month),
 * and bounded `meterDailyReadings` for the current month and its equivalent prior-month
 * day span.
 */
export async function getZoneDashboardData(
  zoneId: number,
): Promise<ZoneDashboardData> {
  const [metersRes, alertsRes, weekRes, monthRes, latestDailyRes] =
    await Promise.all([
      API.get<ZoneMeter[]>("/meters", { params: { zoneId } }),
      API.get<ZoneAlert[]>("/alerts", { params: { zoneId } }),
      API.get<ConsumptionSeriesRecord[]>("/consumptionSeries", {
        params: {
          scope: "zone",
          scopeId: zoneId,
          timeRange: "Week",
          _sort: "bucketIndex",
        },
      }),
      API.get<ConsumptionSeriesRecord[]>("/consumptionSeries", {
        params: {
          scope: "zone",
          scopeId: zoneId,
          timeRange: "Month",
          _sort: "bucketIndex",
        },
      }),
      API.get<PaginatedResponse<MeterDailyReadingRecord>>(
        "/meterDailyReadings",
        {
          params: { zoneId, _sort: "-readingDate", _page: 1, _per_page: 1 },
        },
      ),
    ]);

  const meters = metersRes.data;
  const alerts = alertsRes.data;
  const weeklySeries = weekRes.data.map(mapSeriesPoint);
  const monthlySeries = monthRes.data.map(mapSeriesPoint);

  const activeMeters = meters.filter((m) => m.status === "Active").length;
  const deactivatedMeters = meters.filter((m) => m.status !== "Active").length;

  const openAlerts = alerts.filter((a) => a.status === "Open").length;
  const acknowledgedAlerts = alerts.filter(
    (a) => a.status === "Acknowledged",
  ).length;
  const pendingAlerts = openAlerts + acknowledgedAlerts;

  const latestReading = latestDailyRes.data.data[0] ?? null;
  const latestDate = latestReading?.readingDate ?? null;

  if (!latestDate || meters.length === 0) {
    return {
      metrics: {
        activeMeters,
        totalMeters: meters.length,
        deactivatedMeters,
        pendingAlerts,
        openAlerts,
        acknowledgedAlerts,
        currentAvgPerMeterKwh: 0,
        currentTotalKwh: 0,
        currentPeriodLabel: "Unavailable",
        comparisonPeriodLabel: null,
        usageDeltaPercent: null,
        isCurrentMonthPartial: false,
      },
      weeklySeries,
      monthlySeries,
      weeklyRangeLabel: formatSeriesRangeLabel(weeklySeries),
      monthlyRangeLabel: formatSeriesRangeLabel(monthlySeries),
      latestDate,
    };
  }

  // Dynamically derive the current month start and equivalent prior-month window
  const latestParsed = new Date(`${latestDate}T00:00:00Z`);
  const year = latestParsed.getUTCFullYear();
  const monthIdx = latestParsed.getUTCMonth();
  const latestDayOfMonth = latestParsed.getUTCDate();
  const daysInCurrentMonth = new Date(
    Date.UTC(year, monthIdx + 1, 0),
  ).getUTCDate();
  const isCurrentMonthPartial =
    latestDayOfMonth < daysInCurrentMonth || Boolean(latestReading?.isPartial);

  const currentMonthStart = new Date(Date.UTC(year, monthIdx, 1))
    .toISOString()
    .slice(0, 10);

  const prevMonthStartObj = new Date(Date.UTC(year, monthIdx - 1, 1));
  const prevMonthStart = prevMonthStartObj.toISOString().slice(0, 10);
  const daysInPrevMonth = new Date(
    Date.UTC(
      prevMonthStartObj.getUTCFullYear(),
      prevMonthStartObj.getUTCMonth() + 1,
      0,
    ),
  ).getUTCDate();
  const equivalentPrevDay = Math.min(latestDayOfMonth, daysInPrevMonth);
  const prevMonthEquivalentEnd = new Date(
    Date.UTC(
      prevMonthStartObj.getUTCFullYear(),
      prevMonthStartObj.getUTCMonth(),
      equivalentPrevDay,
    ),
  )
    .toISOString()
    .slice(0, 10);

  // Fetch zone-scoped daily meter readings for [prevMonthStart .. latestDate]
  const dailyReadingsRes = await API.get<MeterDailyReadingRecord[]>(
    "/meterDailyReadings",
    {
      params: {
        zoneId,
        "readingDate:gte": prevMonthStart,
        "readingDate:lte": latestDate,
      },
    },
  );

  let currentTotalKwh = 0;
  let prevEquivalentTotalKwh = 0;

  for (const row of dailyReadingsRes.data) {
    if (row.readingDate >= currentMonthStart && row.readingDate <= latestDate) {
      currentTotalKwh += row.consumption;
    } else if (
      row.readingDate >= prevMonthStart &&
      row.readingDate <= prevMonthEquivalentEnd
    ) {
      prevEquivalentTotalKwh += row.consumption;
    }
  }

  currentTotalKwh = Number(currentTotalKwh.toFixed(2));
  prevEquivalentTotalKwh = Number(prevEquivalentTotalKwh.toFixed(2));

  const meterCount = meters.length;
  const currentAvgPerMeterKwh = Number((currentTotalKwh / meterCount).toFixed(2));
  const prevAvgPerMeterKwh = Number(
    (prevEquivalentTotalKwh / meterCount).toFixed(2),
  );

  const usageDeltaPercent =
    prevAvgPerMeterKwh > 0
      ? Number(
          (
            ((currentAvgPerMeterKwh - prevAvgPerMeterKwh) /
              prevAvgPerMeterKwh) *
            100
          ).toFixed(1),
        )
      : null;

  const currentPeriodLabel = isCurrentMonthPartial
    ? formatDaySpanLabel(currentMonthStart, latestDate)
    : formatMonthYear(currentMonthStart);

  const comparisonPeriodLabel =
    prevEquivalentTotalKwh > 0
      ? isCurrentMonthPartial
        ? formatDaySpanLabel(prevMonthStart, prevMonthEquivalentEnd)
        : formatMonthYear(prevMonthStart)
      : null;

  return {
    metrics: {
      activeMeters,
      totalMeters: meterCount,
      deactivatedMeters,
      pendingAlerts,
      openAlerts,
      acknowledgedAlerts,
      currentAvgPerMeterKwh,
      currentTotalKwh,
      currentPeriodLabel,
      comparisonPeriodLabel,
      usageDeltaPercent,
      isCurrentMonthPartial,
    },
    weeklySeries,
    monthlySeries,
    weeklyRangeLabel: formatSeriesRangeLabel(weeklySeries),
    monthlyRangeLabel: formatSeriesRangeLabel(monthlySeries),
    latestDate,
  };
}
