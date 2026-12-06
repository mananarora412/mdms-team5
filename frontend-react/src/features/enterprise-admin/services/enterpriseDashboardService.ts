import { apiClient } from "../../../services/http";
import type { ZoneComparisonReportDto } from "./enterpriseReportsService";

export interface EnterpriseDashboardDto {
  totalZones: number;
  activeZones: number;
  deactivatedZones: number;
  totalMeters: number;
  activeMeters: number;
  deactivatedMeters: number;
  pendingMeters: number;
  totalCriticalAlerts: number;
  openCriticalAlerts: number;
  acknowledgedCriticalAlerts: number;
  resolvedCriticalAlerts: number;
  pendingCriticalAlerts: number;
  networkAveragePerMeterKwh: number;
  hasConsumptionData: boolean;
  asOfDate: string | null;
  currentPeriodLabel: string | null;
  comparisonPeriodLabel: string | null;
  unit: string;
  currency: string;
  zoneConsumptionAverages: Array<{
    zoneId: number;
    zoneName: string;
    status: string;
    meterCount: number;
    activeMeterCount: number;
    totalConsumptionKwh: number;
    averageConsumptionPerMeterKwh: number;
    previousAverageConsumptionPerMeterKwh: number | null;
    changePercent: number | null;
    hasData: boolean;
  }>;
  recentCriticalAlerts: Array<{
    alertId: number;
    zoneId: number;
    zoneName: string;
    meterId: number | null;
    meterNumber: string | null;
    title: string;
    description: string | null;
    severity: string;
    status: string;
    createdAt: string | null;
  }>;
}

export interface EnterpriseMapZoneDto {
  zoneId: number;
  zoneName: string;
  location: string | null;
  status: string;
  latitude: number | null;
  longitude: number | null;
  userCount: number;
  customerCount: number;
  meterCount: number;
  activeMeterCount: number;
  currentMonthConsumptionKwh: number;
  criticalAlertCount: number;
  hasConsumptionData: boolean;
}

export interface EnterpriseMapSummaryDto {
  asOfDate: string | null;
  currentPeriodLabel: string | null;
  unit: string;
  zones: EnterpriseMapZoneDto[];
}

export type EnterpriseDashboardPageDto = EnterpriseDashboardDto & {
  zoneComparison: ZoneComparisonReportDto;
  zoneMap: EnterpriseMapSummaryDto | null;
  zoneMapError: string | null;
};

export async function getEnterpriseDashboardData(timeRange: string): Promise<EnterpriseDashboardPageDto> {
  const [dashboard, zoneComparison, zoneMap] = await Promise.all([
    apiClient.get<EnterpriseDashboardDto>("/api/dashboards/enterprise"),
    apiClient.get<ZoneComparisonReportDto>("/api/reports/zone-comparison", { params: { timeRange } }),
    apiClient.get<EnterpriseMapSummaryDto>("/api/dashboards/enterprise/map")
      .then((response) => ({ data: response.data, error: null }))
      .catch(() => ({ data: null, error: "The zone map summary could not be loaded. Retry by refreshing the dashboard." })),
  ]);
  return { ...dashboard.data, zoneComparison: zoneComparison.data, zoneMap: zoneMap.data, zoneMapError: zoneMap.error };
}

export interface EnterpriseHeatmapColumnDto {
  key: string;
  label: string;
  fullLabel: string;
  isFuture: boolean;
}

export type HeatmapCellState = "data" | "zero" | "missing" | "future";

export interface EnterpriseHeatmapCellDto {
  columnKey: string;
  consumptionKwh: number | null;
  state: HeatmapCellState;
}

export interface EnterpriseHeatmapRowDto {
  zoneId: number;
  zoneName: string;
  status: string;
  totalConsumptionKwh: number;
  cells: EnterpriseHeatmapCellDto[];
}

export interface EnterpriseHeatmapDto {
  period: "Month" | "Year";
  year: number;
  month: number | null;
  periodLabel: string;
  asOfDate: string;
  unit: string;
  minConsumptionKwh: number;
  maxConsumptionKwh: number;
  hasData: boolean;
  columns: EnterpriseHeatmapColumnDto[];
  rows: EnterpriseHeatmapRowDto[];
}

export async function getEnterpriseConsumptionHeatmap(
  period: "Month" | "Year",
): Promise<EnterpriseHeatmapDto> {
  const { data } = await apiClient.get<EnterpriseHeatmapDto>(
    "/api/analytics/enterprise/heatmap",
    { params: { period } },
  );
  return data;
}
