import type { ZoneMeter, ZoneUser } from "./zone";

export type MeterUsageRange = "Day" | "Week" | "Month" | "Year";

export interface MeterConsumptionPoint {
  bucketIndex: number;
  label: string;
  periodStart: string;
  periodEnd: string;
  currentKwh: number;
  previousKwh: number;
  isPartial: boolean;
}

export interface MeterConsumptionSeries {
  points: MeterConsumptionPoint[];
  from: string | null;
  to: string | null;
  previousFrom: string | null;
  previousTo: string | null;
  unit: string;
  granularity: string;
}

export interface MeterDetailsMetadata {
  meter: ZoneMeter;
  owner: ZoneUser | null;
}

export type ReadingsGranularity = "hourly" | "daily" | "none";

export interface MeterRecentReadingRow {
  id: string;
  timestamp: string;
  readingValue: number | null;
  consumption: number | null;
  notes: string;
  isPartial: boolean;
}

export interface MeterRecentReadingsPage {
  granularity: ReadingsGranularity;
  rows: MeterRecentReadingRow[];
  totalRecords: number;
}

export class MeterAccessError extends Error {
  code: "INVALID_ID" | "NOT_FOUND" | "OUT_OF_ZONE";

  constructor(
    code: "INVALID_ID" | "NOT_FOUND" | "OUT_OF_ZONE",
    message: string,
  ) {
    super(message);
    this.name = "MeterAccessError";
    this.code = code;
  }
}
