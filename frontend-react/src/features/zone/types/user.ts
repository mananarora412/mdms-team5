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

export type EmailDeliveryStatus = "Sent" | "SimulatedInDevelopment" | "Failed";

export interface ZoneCustomerMutationResult {
  user: {
    userId: number;
    fullName: string;
    email: string;
    phone: string | null;
    role: string;
    status: string;
    zoneId: number | null;
    createdAt: string | null;
  };
  emailDeliveryStatus: EmailDeliveryStatus | string | null;
  emailDeliveryMessage: string | null;
  affectedMeterCount: number;
}

export interface CreateZoneCustomerPayload {
  fullName: string;
  email: string;
  phone?: string;
  zoneId: number;
}

export interface UpdateZoneCustomerPayload {
  fullName: string;
  phone?: string;
  zoneId?: number;
}
