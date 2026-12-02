import type { ZoneMeter } from "./zone";

export type ReportGranularity = "daily" | "weekly" | "monthly";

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
}

export interface ZoneReportBucket {
  key: string;
  label: string;
  periodStart: string;
  periodEnd: string;
  totalKwh: number | null;
  avgPerReadingKwh: number | null;
  readingCount: number;
  meterCount: number;
  isPartial: boolean;
}

export interface ZoneReportData {
  granularity: ReportGranularity;
  buckets: ZoneReportBucket[];
  totalConsumptionKwh: number | null;
  totalReadings: number;
  missingConsumptionCount: number;
}
