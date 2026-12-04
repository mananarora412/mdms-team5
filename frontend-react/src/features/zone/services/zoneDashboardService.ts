import { apiClient } from "../../../services/http";
import type {
  ZoneConsumptionPoint,
  ZoneDashboardData,
} from "../types/dashboard";

interface ZoneDashboardDto {
  zoneId: number;
  zoneName: string;
  location: string | null;
  status: string;
  totalMeters: number;
  activeMeters: number;
  deactivatedMeters: number;
  pendingMeters: number;
  pendingAlerts: number;
  openAlerts: number;
  acknowledgedAlerts: number;
  resolvedAlerts: number;
  criticalPendingAlerts: number;
  currentTotalKwh: number;
  currentAvgPerMeterKwh: number;
  previousAvgPerMeterKwh: number | null;
  usageDeltaPercent: number | null;
  hasConsumptionData: boolean;
  isCurrentMonthPartial: boolean;
  latestReadingAt: string | null;
  latestReadingDate: string | null;
  currentPeriodLabel: string | null;
  comparisonPeriodLabel: string | null;
  unit: string;
  currency: string;
  weeklyConsumptionSeries: Array<{
    label: string;
    date: string;
    currentKwh: number;
    previousKwh: number;
    hasData: boolean;
  }>;
  monthlyConsumptionSeries: Array<{
    label: string;
    date: string;
    currentKwh: number;
    previousKwh: number;
    hasData: boolean;
  }>;
}

function mapSeries(
  points: ZoneDashboardDto["weeklyConsumptionSeries"],
): ZoneConsumptionPoint[] {
  return points.map((point, index) => ({
    bucketIndex: index + 1,
    label: point.label,
    periodStart: point.date,
    periodEnd: point.date,
    currentKwh: point.currentKwh,
    previousKwh: point.previousKwh,
    isPartial: false,
  }));
}

/** Loads pre-aggregated, zone-scoped dashboard data from the .NET API. */
export async function getZoneDashboardData(
  zoneId: number,
): Promise<ZoneDashboardData> {
  const { data } = await apiClient.get<ZoneDashboardDto>("/api/dashboards/zone", {
    params: { zoneId },
  });

  const weeklySeries = mapSeries(data.weeklyConsumptionSeries);
  const monthlySeries = mapSeries(data.monthlyConsumptionSeries);

  return {
    metrics: {
      activeMeters: data.activeMeters,
      totalMeters: data.totalMeters,
      deactivatedMeters: data.deactivatedMeters,
      pendingAlerts: data.pendingAlerts,
      openAlerts: data.openAlerts,
      acknowledgedAlerts: data.acknowledgedAlerts,
      currentAvgPerMeterKwh: data.currentAvgPerMeterKwh,
      currentTotalKwh: data.currentTotalKwh,
      currentPeriodLabel: data.hasConsumptionData
        ? data.currentPeriodLabel ?? "Unavailable"
        : "Unavailable",
      comparisonPeriodLabel: data.comparisonPeriodLabel,
      usageDeltaPercent: data.usageDeltaPercent,
      isCurrentMonthPartial: data.isCurrentMonthPartial,
    },
    weeklySeries,
    monthlySeries,
    weeklyRangeLabel: weeklySeries.length > 0
      ? `${weeklySeries[0].label} – ${weeklySeries[weeklySeries.length - 1].label}`
      : null,
    monthlyRangeLabel: monthlySeries.length > 0
      ? `${monthlySeries[0].label} – ${monthlySeries[monthlySeries.length - 1].label}`
      : null,
    latestDate: data.latestReadingDate,
  };
}
