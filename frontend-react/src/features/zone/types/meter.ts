import type { CsvRowError, ZoneMeter, ZoneUser } from "./zone";

export type MeterStatusFilter = "all" | "Active" | "Deactivated";

export type MeterSortColumn =
  | "meterNumber"
  | "ownerName"
  | "status"
  | "lastReading";

export type SortDirection = "asc" | "desc";

export interface ZoneMeterQuery {
  zoneId: number;
  search?: string;
  status?: MeterStatusFilter;
  sortColumn?: MeterSortColumn | null;
  sortDirection?: SortDirection | null;
  page: number;
  pageSize: number;
}

export interface ZoneMeterRow extends ZoneMeter {
  ownerName: string;
}

export interface ZoneMeterPageResult {
  rows: ZoneMeterRow[];
  totalRecords: number;
  totalZoneMeters: number;
}

export interface ZoneConsumerOption {
  userId: number;
  fullName: string;
  email: string;
  status: string;
}

export function toZoneConsumerOption(user: ZoneUser): ZoneConsumerOption {
  return {
    userId: user.userId,
    fullName: user.fullName,
    email: user.email,
    status: user.status,
  };
}

export interface CreateZoneMeterPayload {
  meterNumber: string;
  ownerUserId: number;
  zoneId: number;
  address?: string;
  installedDate?: string;
  tariffCategory?: string;
  status: "Active" | "Deactivated";
  lastReading?: number;
  latitude?: number | null;
  longitude?: number | null;
}

export interface UpdateZoneMeterPayload {
  meterNumber: string;
  ownerUserId: number;
  zoneId: number;
  address?: string;
  installedDate?: string;
  tariffCategory?: string;
  lastReading?: number;
  latitude?: number | null;
  longitude?: number | null;
}

export interface MeterImportRowInput {
  rowNumber: number;
  meterNumber: string;
  ownerEmail: string;
  address?: string | null;
  installedDate?: string | null;
  tariffCategory?: string | null;
  status: string;
  lastReading?: number | null;
}

export interface MeterImportPreviewRow {
  rowNumber: number;
  meterNumber: string;
  ownerEmail: string;
  ownerUserId: number | null;
  address: string | null;
  installedDate: string | null;
  tariffCategory: string | null;
  status: string;
  lastReading: number | null;
  isValid: boolean;
  errors: string[];
}

export interface MeterImportPreviewResponse {
  totalRows: number;
  validCount: number;
  errorCount: number;
  canConfirm: boolean;
  zoneId: number;
  rows: MeterImportPreviewRow[];
  errors: CsvRowError[];
}

export interface ConfirmMeterImportResponse {
  importedCount: number;
  meters: ZoneMeter[];
}

export interface BulkMeterOutcome {
  meterId: number;
  meterNumber: string | null;
  outcome: "Deactivated" | "Skipped" | "Forbidden" | "NotFound" | "Rejected" | string;
  errorCode: string | null;
  message: string | null;
}

export interface BulkMeterDeactivationResponse {
  requestedCount: number;
  succeededCount: number;
  skippedCount: number;
  failedCount: number;
  outcomes: BulkMeterOutcome[];
}
