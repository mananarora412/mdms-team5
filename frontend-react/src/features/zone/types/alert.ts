import type { ZoneAlert } from "./zone";

export type AlertSeverityFilter = "all" | "Critical" | "Warning" | "Info";

export type AlertStatusFilter = "all" | "Open" | "Acknowledged" | "Resolved";

export type AlertRuleFilter =
  | "all"
  | "HighConsumption"
  | "LowConsumption"
  | "AbnormalFrequency"
  | "InactiveMeter"
  | "Manual";

export type AlertSortColumn =
  | "alertId"
  | "title"
  | "zoneName"
  | "severity"
  | "status"
  | "createdAt";

export type AlertSortDirection = "asc" | "desc";

export interface ZoneAlertsQuery {
  zoneId: number;
  severity?: AlertSeverityFilter;
  ruleType?: AlertRuleFilter;
  status?: AlertStatusFilter;
  from?: string;
  to?: string;
  search?: string;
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
