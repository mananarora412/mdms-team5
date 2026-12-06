import type { ZoneMeter } from "./zone";

export type ReportGranularity = "daily";
export type ReportExportFormat = "csv" | "pdf";

export interface MeterLifecycleStatusCount {
  status: string;
  count: number;
  percentage: number;
}

export interface MeterLifecycleAnalytics {
  year: number;
  zoneId: number | null;
  totalMeters: number;
  activeMeters: number;
  deactivatedMeters: number;
  pendingMeters: number;
  hasData: boolean;
  availableYears: number[];
  breakdown: MeterLifecycleStatusCount[];
  semanticsNote: string;
}

export interface ZoneReportBounds {
  minDate: string;
  maxDate: string;
  defaultStartDate: string;
  defaultEndDate: string;
  meters: ZoneMeter[];
}

export interface ZoneReportFilters {
  zoneId: number;
  startDate: string;
  endDate: string;
  meterId: number | "all";
  page: number;
  pageSize: number;
  search: string;
  sortColumn: string | null;
  sortDirection: "asc" | "desc" | null;
}

export interface ZoneReportBucket {
  key: string;
  label: string;
  periodStart: string;
  periodEnd: string;
  totalKwh: number;
  previousKwh: number;
  hasData: boolean;
}

export interface ZoneReportMeterSummary {
  meterId: number;
  meterNumber: string;
  ownerUserId: number;
  ownerName: string;
  status: string;
  tariffCategory: string | null;
  totalConsumptionKwh: number;
  averageDailyKwh: number;
  readingCount: number;
  lastReadingAt: string | null;
  lastReadingValue: number | null;
}

export interface ZoneReportData {
  zoneId: number;
  zoneName: string;
  from: string;
  to: string;
  unit: string;
  totalConsumptionKwh: number;
  averageDailyConsumptionKwh: number;
  meterCount: number;
  activeMeterCount: number;
  readingCount: number;
  hasData: boolean;
  buckets: ZoneReportBucket[];
  meterSummaries: ZoneReportMeterSummary[];
  page: number;
  pageSize: number;
  totalCount: number;
  totalPages: number;
}
