import type { ZoneUser } from "./zone";

export type ZoneUserSortColumn =
  | "userId"
  | "fullName"
  | "email"
  | "meterCount"
  | "status";

export type UserSortDirection = "asc" | "desc";

export interface ZoneUserQuery {
  zoneId: number;
  search?: string;
  sortColumn?: ZoneUserSortColumn | null;
  sortDirection?: UserSortDirection | null;
  page: number;
  pageSize: number;
}

export interface ZoneCustomerRow extends ZoneUser {
  meterCount: number;
}

export interface ZoneUsersPageResult {
  rows: ZoneCustomerRow[];
  totalRecords: number;
  totalZoneConsumers: number;
}
