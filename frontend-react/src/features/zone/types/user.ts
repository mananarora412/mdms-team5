import type { CsvRowError, ZoneUser } from "./zone";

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

export interface CustomerImportRowInput {
  rowNumber: number;
  fullName: string;
  email: string;
  phone?: string | null;
}

export interface CustomerImportPreviewRow {
  rowNumber: number;
  fullName: string;
  email: string;
  phone: string | null;
  isValid: boolean;
  errors: string[];
}

export interface CustomerImportPreviewResponse {
  totalRows: number;
  validCount: number;
  errorCount: number;
  canConfirm: boolean;
  zoneId: number;
  rows: CustomerImportPreviewRow[];
  errors: CsvRowError[];
}

export interface ImportedCustomerOutcome {
  rowNumber: number;
  user: ZoneCustomerMutationResult["user"];
  emailDeliveryStatus: string;
  emailDeliveryMessage: string | null;
}

export interface ConfirmCustomerImportResponse {
  importedCount: number;
  customers: ImportedCustomerOutcome[];
  emailFailureCount: number;
}
