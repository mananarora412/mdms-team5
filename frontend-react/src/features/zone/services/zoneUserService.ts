import { apiClient } from "../../../services/http";
import type { PagedResult } from "../../../shared/types/api";
import {
  downloadAuthenticatedCsv,
  triggerCsvBrowserDownload,
} from "../utils/csvDownload";
import type {
  ConfirmCustomerImportResponse,
  CreateZoneCustomerPayload,
  CustomerImportPreviewResponse,
  CustomerImportRowInput,
  UpdateZoneCustomerPayload,
  ZoneCustomerMutationResult,
  ZoneCustomerRow,
  ZoneUserQuery,
  ZoneUsersPageResult,
} from "../types/user";
import type { ZoneMeter } from "../types/zone";

interface UserListItemDto {
  userId: number;
  fullName: string;
  email: string;
  phone: string | null;
  role: string;
  status: string;
  zoneId: number | null;
  zoneName: string | null;
  meterCount: number;
  createdAt: string | null;
}

interface MeterListItemDto {
  meterId: number;
  meterNumber: string;
  ownerUserId: number;
  ownerName: string;
  zoneId: number;
  zoneName: string;
  address: string | null;
  status: string;
  installedDate: string | null;
  tariffCategory: string | null;
  lastReading: number | null;
}

function toCustomerRow(user: UserListItemDto): ZoneCustomerRow {
  return {
    userId: user.userId,
    zoneId: user.zoneId,
    fullName: user.fullName,
    email: user.email,
    phone: user.phone ?? "",
    role: "Consumer",
    status: user.status,
    createdAt: user.createdAt ?? "",
    meterCount: user.meterCount,
  };
}

/** Fetches the assigned-zone customers with API-side search, sorting and paging. */
export async function getZoneUsersPage(
  query: ZoneUserQuery,
): Promise<ZoneUsersPageResult> {
  const {
    zoneId,
    search = "",
    sortColumn,
    sortDirection,
    page,
    pageSize,
  } = query;

  const params: Record<string, string | number> = {
    zoneId,
    role: "Consumer",
    page,
    pageSize,
  };
  if (search.trim()) params.search = search.trim();
  if (sortColumn && sortDirection) {
    params.sortBy = sortColumn;
    params.sortDir = sortDirection;
  }

  const totalParams = { zoneId, role: "Consumer", page: 1, pageSize: 1 };
  const [pageResponse, totalResponse] = await Promise.all([
    apiClient.get<PagedResult<UserListItemDto>>("/api/users/paged", { params }),
    apiClient.get<PagedResult<UserListItemDto>>("/api/users/paged", {
      params: totalParams,
    }),
  ]);

  return {
    rows: pageResponse.data.items.map(toCustomerRow),
    totalRecords: pageResponse.data.totalCount,
    totalZoneConsumers: totalResponse.data.totalCount,
  };
}

/** Fetches the customer's meters within the current zone for the details modal. */
export async function getZoneCustomerMeters(
  zoneId: number,
  ownerUserId: number,
): Promise<ZoneMeter[]> {
  const response = await apiClient.get<PagedResult<MeterListItemDto>>("/api/meters/paged", {
    params: {
      zoneId,
      userId: ownerUserId,
      page: 1,
      pageSize: 100,
      sortBy: "meterNumber",
      sortDir: "asc",
    },
  });

  return response.data.items.map((meter) => ({
    meterId: meter.meterId,
    meterNumber: meter.meterNumber,
    ownerUserId: meter.ownerUserId,
    zoneId: meter.zoneId,
    address: meter.address ?? "",
    status: meter.status,
    installedDate: meter.installedDate ?? "",
    tariffCategory: meter.tariffCategory ?? "",
    lastReading: meter.lastReading ?? 0,
  }));
}

/** Provisions a customer account within the Zone Admin's assigned zone. */
export async function createZoneCustomer(
  payload: CreateZoneCustomerPayload,
): Promise<ZoneCustomerMutationResult> {
  const response = await apiClient.post<ZoneCustomerMutationResult>("/api/users", {
    fullName: payload.fullName.trim(),
    email: payload.email.trim(),
    phone: payload.phone?.trim() || null,
    role: "Consumer",
    zoneId: payload.zoneId,
    clientApp: "react",
  });
  return response.data;
}

/** Updates editable profile details for an existing customer in the current zone. */
export async function updateZoneCustomer(
  userId: number,
  payload: UpdateZoneCustomerPayload,
): Promise<ZoneCustomerMutationResult> {
  const response = await apiClient.put<ZoneCustomerMutationResult>(
    `/api/users/${userId}`,
    {
      fullName: payload.fullName.trim(),
      phone: payload.phone?.trim() || null,
      role: "Consumer",
      zoneId: payload.zoneId ?? null,
    },
  );
  return response.data;
}

/** Activates or deactivates a customer account in the current zone. */
export async function updateZoneCustomerStatus(
  userId: number,
  status: "Active" | "Deactivated",
  reason?: string,
): Promise<ZoneCustomerMutationResult> {
  const response = await apiClient.patch<ZoneCustomerMutationResult>(
    `/api/users/${userId}/status`,
    {
      status,
      reason: reason?.trim() || null,
    },
  );
  return response.data;
}

/** Re-issues a single-use account setup link for a pending customer account. */
export async function resendZoneCustomerSetup(
  userId: number,
): Promise<ZoneCustomerMutationResult> {
  const response = await apiClient.post<ZoneCustomerMutationResult>(
    `/api/users/${userId}/resend-setup`,
    { clientApp: "react" },
  );
  return response.data;
}

/** Downloads the customer CSV import template using an authenticated request. */
export async function downloadCustomerImportTemplate(): Promise<void> {
  const file = await downloadAuthenticatedCsv(
    "/api/imports/customers/template",
    "customer-import-template.csv",
    undefined,
    "Could not download the customer CSV template.",
  );
  triggerCsvBrowserDownload(file);
}

/** Uploads a customer CSV for server-side validation and preview without writing records. */
export async function previewCustomerImportCsv(
  file: File,
): Promise<CustomerImportPreviewResponse> {
  const formData = new FormData();
  formData.append("file", file);
  const response = await apiClient.post<CustomerImportPreviewResponse>(
    "/api/imports/customers/preview",
    formData,
    {
      headers: { "Content-Type": "multipart/form-data" },
    },
  );
  return response.data;
}

/** Commits validated customer import rows atomically inside the Zone Admin's assigned zone. */
export async function confirmCustomerImport(
  rows: CustomerImportRowInput[],
): Promise<ConfirmCustomerImportResponse> {
  const response = await apiClient.post<ConfirmCustomerImportResponse>(
    "/api/imports/customers/confirm",
    {
      rows,
      clientApp: "react",
    },
  );
  return response.data;
}
