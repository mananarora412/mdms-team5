import { apiClient } from "../../../services/http";
import type { PagedResult } from "../../../shared/types/api";
import type {
  MeterLifecycleAnalytics,
  ReportExportFormat,
  ZoneReportBounds,
  ZoneReportBucket,
  ZoneReportData,
  ZoneReportFilters,
  ZoneReportMeterSummary,
} from "../types/reports";
import type { ZoneMeter } from "../types/zone";
import {
  downloadAuthenticatedFile,
  triggerBrowserDownload,
} from "../utils/csvDownload";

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

interface ChartPointDto {
  label: string;
  periodStart: string;
  periodEnd: string;
  currentKwh: number;
  previousKwh: number;
  hasData: boolean;
}

interface ZoneUsageReportRowDto {
  meterId: number;
  meterNumber: string;
  ownerUserId: number;
  ownerName: string;
  status: string;
  tariffCategory: string | null;
  totalConsumptionKwh: number;
  averageDailyKwh: number;
  readingCount: number;
  lastReadingAt: string | null;
  lastReadingValue: number | null;
}

interface ZoneUsageReportDto {
  zoneId: number;
  zoneName: string;
  from: string;
  to: string;
  meterId: number | null;
  userId: number | null;
  unit: string;
  totalConsumptionKwh: number;
  averageDailyConsumptionKwh: number;
  meterCount: number;
  activeMeterCount: number;
  readingCount: number;
  hasData: boolean;
  trendSeries: ChartPointDto[];
  meterSummaries: PagedResult<ZoneUsageReportRowDto>;
}

const DATE_FORMATTER = new Intl.DateTimeFormat("en-US", {
  month: "short",
  day: "numeric",
  year: "numeric",
  timeZone: "UTC",
});

function toZoneMeter(meter: MeterListItemDto): ZoneMeter {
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
  };
}

function toReportData(dto: ZoneUsageReportDto): ZoneReportData {
  const buckets: ZoneReportBucket[] = dto.trendSeries.map((point) => ({
    key: point.periodStart,
    label: point.label,
    periodStart: point.periodStart,
    periodEnd: point.periodEnd,
    totalKwh: point.currentKwh,
    previousKwh: point.previousKwh,
    hasData: point.hasData,
  }));

  const meterSummaries: ZoneReportMeterSummary[] =
    dto.meterSummaries.items.map((row) => ({ ...row }));

  return {
    zoneId: dto.zoneId,
    zoneName: dto.zoneName,
    from: dto.from,
    to: dto.to,
    unit: dto.unit,
    totalConsumptionKwh: dto.totalConsumptionKwh,
    averageDailyConsumptionKwh: dto.averageDailyConsumptionKwh,
    meterCount: dto.meterCount,
    activeMeterCount: dto.activeMeterCount,
    readingCount: dto.readingCount,
    hasData: dto.hasData,
    buckets,
    meterSummaries,
    page: dto.meterSummaries.page,
    pageSize: dto.meterSummaries.pageSize,
    totalCount: dto.meterSummaries.totalCount,
    totalPages: dto.meterSummaries.totalPages,
  };
}

/** Loads the API's default report window and the server-filtered meter selector. */
export async function getZoneReportBounds(zoneId: number): Promise<ZoneReportBounds> {
  const [reportResponse, metersResponse] = await Promise.all([
    apiClient.get<ZoneUsageReportDto>("/api/reports/zone-usage", {
      params: { zoneId, page: 1, pageSize: 1 },
    }),
    apiClient.get<PagedResult<MeterListItemDto>>("/api/meters/paged", {
      params: {
        zoneId,
        page: 1,
        pageSize: 100,
        sortBy: "meterNumber",
        sortDir: "asc",
      },
    }),
  ]);

  return {
    minDate: "",
    maxDate: "",
    defaultStartDate: reportResponse.data.from,
    defaultEndDate: reportResponse.data.to,
    meters: metersResponse.data.items.map(toZoneMeter),
  };
}

/** Fetches server-aggregated trend data and server-paged meter summaries. */
export async function getZoneReportData(
  filters: ZoneReportFilters,
): Promise<ZoneReportData> {
  const params: Record<string, string | number> = {
    zoneId: filters.zoneId,
    from: filters.startDate,
    to: filters.endDate,
    page: filters.page,
    pageSize: filters.pageSize,
  };
  if (filters.meterId !== "all") params.meterId = filters.meterId;
  if (filters.search.trim()) params.search = filters.search.trim();
  if (filters.sortColumn && filters.sortDirection) {
    params.sortBy = filters.sortColumn;
    params.sortDir = filters.sortDirection;
  }

  const response = await apiClient.get<ZoneUsageReportDto>(
    "/api/reports/zone-usage",
    { params },
  );
  return toReportData(response.data);
}

export function formatReportPeriodRange(
  bucket: ZoneReportBucket,
): string {
  const date = new Date(`${bucket.periodStart}T00:00:00Z`);
  return Number.isNaN(date.getTime())
    ? bucket.periodStart
    : DATE_FORMATTER.format(date);
}

/** Loads year-scoped active/deactivated/pending meter lifecycle counts for a zone. */
export async function getZoneMeterLifecycle(
  zoneId: number,
  year?: number,
): Promise<MeterLifecycleAnalytics> {
  const params: Record<string, number> = { zoneId };
  if (typeof year === "number" && Number.isInteger(year) && year >= 2000) {
    params.year = year;
  }

  const { data } = await apiClient.get<MeterLifecycleAnalytics>(
    "/api/analytics/meter-status",
    { params },
  );
  return data;
}

/** Downloads zone consumption report CSV or PDF preserving active filters and sorting. */
export async function exportZoneUsageReport(options: {
  zoneId: number;
  startDate: string;
  endDate: string;
  meterId: number | "all";
  search?: string;
  sortColumn?: string | null;
  sortDirection?: "asc" | "desc" | null;
  format: ReportExportFormat;
}): Promise<void> {
  const params: Record<string, string | number> = {
    zoneId: options.zoneId,
    from: options.startDate,
    to: options.endDate,
    format: options.format,
  };
  if (options.meterId !== "all") params.meterId = options.meterId;
  if (options.search?.trim()) params.search = options.search.trim();
  if (options.sortColumn && options.sortDirection) {
    params.sortBy = options.sortColumn;
    params.sortDir = options.sortDirection;
  }

  const fallbackName = `zone-${options.zoneId}-usage-report.${options.format}`;
  const file = await downloadAuthenticatedFile(
    "/api/reports/zone-usage/export",
    fallbackName,
    params,
    `Could not export zone report (${options.format.toUpperCase()}).`,
    options.format === "pdf" ? "application/pdf" : "text/csv",
  );
  triggerBrowserDownload(file);
}

/** Downloads meter-specific usage report CSV or PDF preserving optional filters. */
export async function exportMeterUsageReport(options: {
  meterId: number;
  startDate?: string;
  endDate?: string;
  search?: string;
  sortColumn?: string | null;
  sortDirection?: "asc" | "desc" | null;
  format: ReportExportFormat;
}): Promise<void> {
  const params: Record<string, string | number> = {
    meterId: options.meterId,
    format: options.format,
  };
  if (options.startDate) params.from = options.startDate;
  if (options.endDate) params.to = options.endDate;
  if (options.search?.trim()) params.search = options.search.trim();
  if (options.sortColumn && options.sortDirection) {
    params.sortBy = options.sortColumn;
    params.sortDir = options.sortDirection;
  }

  const fallbackName = `meter-${options.meterId}-usage-report.${options.format}`;
  const file = await downloadAuthenticatedFile(
    "/api/reports/meter-usage/export",
    fallbackName,
    params,
    `Could not export meter report (${options.format.toUpperCase()}).`,
    options.format === "pdf" ? "application/pdf" : "text/csv",
  );
  triggerBrowserDownload(file);
}
