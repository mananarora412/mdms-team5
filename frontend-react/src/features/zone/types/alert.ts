import type { ZoneAlert } from "./zone";

export type AlertSeverityFilter = "all" | "Critical" | "High" | "Medium" | "Low";

export type AlertStatusFilter = "all" | "Open" | "Acknowledged" | "Resolved";

export type AlertSortColumn =
  | "alertId"
  | "title"
  | "meterNumber"
  | "severity"
  | "status"
  | "createdAt";

export type AlertSortDirection = "asc" | "desc";

export interface ZoneAlertsQuery {
  zoneId: number;
  severity?: AlertSeverityFilter;
  status?: AlertStatusFilter;
  sortColumn?: AlertSortColumn | null;
  sortDirection?: AlertSortDirection | null;
  page: number;
  pageSize: number;
}

export interface ZoneAlertsPageResult {
  rows: ZoneAlert[];
  totalRecords: number;
  totalZoneAlerts: number;
}
