import { apiClient } from "../../../services/http";
import type { PagedResult } from "../../../shared/types/api";
import type { ReportExportFormat } from "../../zone/types/reports";
import { downloadAuthenticatedFile, triggerBrowserDownload } from "../../zone/utils/csvDownload";

export interface ZoneComparisonItemDto {
  zoneId: number;
  zoneName: string;
  status: string;
  meterCount: number;
  activeMeterCount: number;
  currentTotalKwh: number;
  previousTotalKwh: number;
  currentAvgPerMeterKwh: number;
  previousAvgPerMeterKwh: number | null;
  changePercent: number | null;
  hasData: boolean;
}

export interface ZoneComparisonReportDto {
  timeRange: string;
  from: string;
  to: string;
  previousFrom: string;
  previousTo: string;
  unit: string;
  totalCurrentKwh: number;
  totalPreviousKwh: number;
  networkAveragePerMeterKwh: number;
  hasData: boolean;
  zones: ZoneComparisonItemDto[];
}

interface ZoneListItemDto {
  zoneId: number;
  zoneName: string;
  location: string | null;
  status: string;
  meterCount: number;
  customerCount: number;
}

export interface EnterpriseReportZone {
  zoneId: number;
  zoneName: string;
  meterCount: number;
  customerCount: number;
}

export async function getEnterpriseReportsData(timeRange: string) {
  const [reportResponse, zonesResponse] = await Promise.all([
    apiClient.get<ZoneComparisonReportDto>("/api/reports/zone-comparison", {
      params: { timeRange },
    }),
    apiClient.get<PagedResult<ZoneListItemDto>>("/api/zones/paged", {
      params: { page: 1, pageSize: 100, sortBy: "zoneName", sortDir: "asc" },
    }),
  ]);
  const zoneCounts = new Map(reportResponse.data.zones.map((zone) => [zone.zoneId, zone.meterCount]));
  const zones: EnterpriseReportZone[] = zonesResponse.data.items.map((zone) => ({
    zoneId: zone.zoneId,
    zoneName: zone.zoneName,
    meterCount: zoneCounts.get(zone.zoneId) ?? zone.meterCount,
    customerCount: zone.customerCount,
  }));

  return { report: reportResponse.data, zones };
}

export async function exportEnterpriseZoneComparison(timeRange: string, format: ReportExportFormat, zoneId?: number) {
  const file = await downloadAuthenticatedFile(
    "/api/reports/zone-comparison/export",
    `zone-comparison-${timeRange.toLowerCase()}.${format}`,
    { timeRange, format, ...(zoneId === undefined ? {} : { zoneId }) },
    `Could not export the enterprise report as ${format.toUpperCase()}.`,
    format === "pdf" ? "application/pdf" : "text/csv",
  );
  triggerBrowserDownload(file);
}
