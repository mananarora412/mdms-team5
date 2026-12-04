import { apiClient } from "../../../services/http";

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

export async function getEnterpriseDashboardData(): Promise<EnterpriseDashboardDto> {
  const { data } = await apiClient.get<EnterpriseDashboardDto>("/api/dashboards/enterprise");
  return data;
}
