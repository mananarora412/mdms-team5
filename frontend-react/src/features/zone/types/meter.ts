import type { ZoneMeter, ZoneUser } from "./zone";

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
}

export interface UpdateZoneMeterPayload {
  meterNumber: string;
  ownerUserId: number;
  zoneId: number;
  address?: string;
  installedDate?: string;
  tariffCategory?: string;
  lastReading?: number;
}
