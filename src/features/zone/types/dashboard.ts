export type ZoneDashboardRange = "Week" | "Month";

export interface ZoneConsumptionPoint {
  bucketIndex: number;
  label: string;
  periodStart: string;
  periodEnd: string;
  currentKwh: number;
  previousKwh: number;
  isPartial: boolean;
}

export interface ZoneDashboardMetrics {
  activeMeters: number;
  totalMeters: number;
  deactivatedMeters: number;
  pendingAlerts: number;
  openAlerts: number;
  acknowledgedAlerts: number;
  currentAvgPerMeterKwh: number;
  currentTotalKwh: number;
  currentPeriodLabel: string;
  comparisonPeriodLabel: string | null;
  usageDeltaPercent: number | null;
  isCurrentMonthPartial: boolean;
}

export interface ZoneDashboardData {
  metrics: ZoneDashboardMetrics;
  weeklySeries: ZoneConsumptionPoint[];
  monthlySeries: ZoneConsumptionPoint[];
  weeklyRangeLabel: string | null;
  monthlyRangeLabel: string | null;
  latestDate: string | null;
}
