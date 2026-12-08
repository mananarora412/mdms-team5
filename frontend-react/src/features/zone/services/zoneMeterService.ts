import { apiClient } from "../../../services/http";
import type { PagedResult } from "../../../shared/types/api";
import {
  downloadAuthenticatedCsv,
  triggerCsvBrowserDownload,
} from "../utils/csvDownload";
import type {
  BulkMeterDeactivationResponse,
  ConfirmMeterImportResponse,
  CreateZoneMeterPayload,
  MeterImportPreviewResponse,
  MeterImportRowInput,
  MeterSortColumn,
  MeterStatusFilter,
  SortDirection,
  UpdateZoneMeterPayload,
  ZoneConsumerOption,
  ZoneMeterPageResult,
  ZoneMeterQuery,
  ZoneMeterRow,
} from "../types/meter";
import type { ZoneMeter } from "../types/zone";

interface MeterDto {
  meterId: number;
  meterNumber: string;
  ownerUserId: number;
  zoneId: number;
  address: string | null;
  status: string;
  installedDate: string | null;
  tariffCategory: string | null;
  lastReading: number | null;
  latitude: number | null;
  longitude: number | null;
}

function toZoneMeter(meter: MeterDto): ZoneMeter {
  return {
    meterId: meter.meterId,
    meterNumber: meter.meterNumber,
    ownerUserId: meter.ownerUserId,
    zoneId: meter.zoneId,
    address: meter.address ?? "",
    status: meter.status,
    installedDate: meter.installedDate ?? "",
    tariffCategory: meter.tariffCategory ?? "",
    lastReading: meter.lastReading ?? 0,
    latitude: meter.latitude ?? null,
    longitude: meter.longitude ?? null,
  };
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
  latitude: number | null;
  longitude: number | null;
}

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

function toZoneMeterRow(meter: MeterListItemDto): ZoneMeterRow {
  return {
    meterId: meter.meterId,
    meterNumber: meter.meterNumber,
    ownerUserId: meter.ownerUserId,
    ownerName: meter.ownerName,
    zoneId: meter.zoneId,
    address: meter.address ?? "",
    status: meter.status,
    installedDate: meter.installedDate ?? "",
    tariffCategory: meter.tariffCategory ?? "",
    lastReading: meter.lastReading ?? 0,
    latitude: meter.latitude ?? null,
    longitude: meter.longitude ?? null,
  };
}

/** Loads the assigned-zone customer directory for the meter owner selector. */
export async function getZoneConsumers(zoneId: number): Promise<ZoneConsumerOption[]> {
  const response = await apiClient.get<PagedResult<UserListItemDto>>("/api/users/paged", {
    params: {
      zoneId,
      role: "Consumer",
      page: 1,
      pageSize: 100,
      sortBy: "fullName",
      sortDir: "asc",
    },
  });

  return response.data.items.map((user) => ({
    userId: user.userId,
    fullName: user.fullName,
    email: user.email,
    status: user.status,
  }));
}

/** Fetches a server-filtered and paginated meter list for the requested zone. */
export async function getZoneMetersPage(
  query: ZoneMeterQuery,
): Promise<ZoneMeterPageResult> {
  const {
    zoneId,
    search = "",
    status = "all",
    sortColumn,
    sortDirection,
    page,
    pageSize,
  } = query;

  const params: Record<string, string | number> = { zoneId, page, pageSize };
  if (search.trim()) params.search = search.trim();
  if (status !== "all") params.status = status;
  if (sortColumn && sortDirection) {
    params.sortBy = sortColumn;
    params.sortDir = sortDirection;
  }

  const totalParams = { zoneId, page: 1, pageSize: 1 };
  const [pageResponse, totalResponse] = await Promise.all([
    apiClient.get<PagedResult<MeterListItemDto>>("/api/meters/paged", { params }),
    apiClient.get<PagedResult<MeterListItemDto>>("/api/meters/paged", {
      params: totalParams,
    }),
  ]);

  return {
    rows: pageResponse.data.items.map(toZoneMeterRow),
    totalRecords: pageResponse.data.totalCount,
    totalZoneMeters: totalResponse.data.totalCount,
  };
}

/** Registers a new smart meter within the Zone Admin's assigned zone. */
export async function createZoneMeter(
  payload: CreateZoneMeterPayload,
): Promise<ZoneMeter> {
  const response = await apiClient.post<MeterDto>("/api/meters", {
    meterNumber: payload.meterNumber.trim(),
    ownerUserId: payload.ownerUserId,
    zoneId: payload.zoneId,
    address: payload.address?.trim() || null,
    installedDate: payload.installedDate || null,
    tariffCategory: payload.tariffCategory || null,
    status: payload.status,
    lastReading: payload.lastReading ?? null,
    latitude: payload.latitude ?? null,
    longitude: payload.longitude ?? null,
  });
  return toZoneMeter(response.data);
}

/** Updates an existing smart meter within the Zone Admin's assigned zone. */
export async function updateZoneMeter(
  meterId: number,
  payload: UpdateZoneMeterPayload,
): Promise<ZoneMeter> {
  const response = await apiClient.put<MeterDto>(`/api/meters/${meterId}`, {
    meterNumber: payload.meterNumber.trim(),
    ownerUserId: payload.ownerUserId,
    zoneId: payload.zoneId,
    address: payload.address?.trim() || null,
    installedDate: payload.installedDate || null,
    tariffCategory: payload.tariffCategory || null,
    lastReading: payload.lastReading ?? null,
    latitude: payload.latitude ?? null,
    longitude: payload.longitude ?? null,
  });
  return toZoneMeter(response.data);
}

/** Activates or deactivates a meter in the current zone. */
export async function updateZoneMeterStatus(
  meterId: number,
  status: "Active" | "Deactivated",
  reason?: string,
): Promise<ZoneMeter> {
  const response = await apiClient.patch<MeterDto>(
    `/api/meters/${meterId}/status`,
    {
      status,
      reason: reason?.trim() || null,
    },
  );
  return toZoneMeter(response.data);
}

/** Downloads all meters matching active filters/search/sort in the Zone Admin's zone. */
export async function exportZoneMetersCsv(query: {
  zoneId: number;
  search?: string;
  status?: MeterStatusFilter;
  sortColumn?: MeterSortColumn | null;
  sortDirection?: SortDirection | null;
}): Promise<string> {
  const params: Record<string, string | number> = { zoneId: query.zoneId };
  if (query.search?.trim()) params.search = query.search.trim();
  if (query.status && query.status !== "all") params.status = query.status;
  if (query.sortColumn && query.sortDirection) {
    params.sortBy = query.sortColumn;
    params.sortDir = query.sortDirection;
  }

  const file = await downloadAuthenticatedCsv(
    "/api/meters/export",
    "meters-export.csv",
    params,
    "Could not export zone meters CSV.",
  );
  triggerCsvBrowserDownload(file);
  return file.fileName;
}

/** Downloads the meter CSV import template using an authenticated request. */
export async function downloadMeterImportTemplate(): Promise<void> {
  const file = await downloadAuthenticatedCsv(
    "/api/imports/meters/template",
    "meter-import-template.csv",
    undefined,
    "Could not download the meter CSV template.",
  );
  triggerCsvBrowserDownload(file);
}

/** Uploads a meter CSV for server-side validation and preview without writing records. */
export async function previewMeterImportCsv(
  file: File,
): Promise<MeterImportPreviewResponse> {
  const formData = new FormData();
  formData.append("file", file);
  const response = await apiClient.post<MeterImportPreviewResponse>(
    "/api/imports/meters/preview",
    formData,
    {
      headers: { "Content-Type": "multipart/form-data" },
    },
  );
  return response.data;
}

/** Commits validated meter import rows atomically inside the Zone Admin's assigned zone. */
export async function confirmMeterImport(
  rows: MeterImportRowInput[],
): Promise<ConfirmMeterImportResponse> {
  const response = await apiClient.post<ConfirmMeterImportResponse>(
    "/api/imports/meters/confirm",
    { rows },
  );
  return response.data;
}

/** Bulk-deactivates explicitly selected meters in the Zone Admin's assigned zone. */
export async function bulkDeactivateZoneMeters(
  meterIds: number[],
  reason?: string,
): Promise<BulkMeterDeactivationResponse> {
  const response = await apiClient.post<BulkMeterDeactivationResponse>(
    "/api/meters/bulk-deactivate",
    {
      meterIds,
      reason: reason?.trim() || null,
    },
  );
  return response.data;
}
