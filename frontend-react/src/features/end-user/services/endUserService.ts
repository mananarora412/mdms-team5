import type { UserRole } from "../../../shared/layout/navConfig";
import { apiClient } from "../../../services/http";
import {
  ApiError,
  toPagedQueryParams,
  type AuthUserDto,
  type EntityId,
  type PagedQuery,
  type PagedResult,
  type ProblemDetails,
  type SortDirection,
  type ValidationProblemDetails,
} from "../../../shared/types/api";
import type {
  Bill,
  BillDetail,
  ConsumptionAnalytics,
  ConsumptionRange,
  Customer,
  DownloadedFile,
  EndUserDashboard,
  MarkAllNotificationsReadResponse,
  Meter,
  MeterReading,
  Notification,
  NotificationActionResponse,
  NotificationFilter,
  UnreadCountResponse,
} from "../types/endUser";

export const NOTIFICATIONS_UPDATED_EVENT = "mdms:notifications-updated";

export function notifyNotificationsUpdated(unreadCount?: number): void {
  window.dispatchEvent(
    new CustomEvent<{ unreadCount?: number }>(NOTIFICATIONS_UPDATED_EVENT, {
      detail: { unreadCount },
    }),
  );
}

/**
 * Temporary compatibility helper for ProfilePage (owned by A06) using `/api/auth/me`
 * until A06 migrates ProfilePage to dedicated profile endpoints.
 */
export async function getUserProfile(role?: UserRole): Promise<Customer> {
  void role;
  const { data } = await apiClient.get<AuthUserDto>("/api/auth/me");
  return {
    userId: data.userId,
    zoneId: data.zoneId,
    fullName: data.fullName,
    email: data.email,
    phone: "",
    role: data.role,
    status: data.status,
    emailNotifications: true,
    smsNotifications: false,
  };
}

export async function getEndUserDashboard(userId: EntityId): Promise<EndUserDashboard> {
  const { data } = await apiClient.get<EndUserDashboard>("/api/dashboards/end-user", {
    params: { userId },
  });
  return data;
}

export async function getConsumptionAnalytics(params: {
  userId: EntityId;
  timeRange: ConsumptionRange;
  meterId?: EntityId;
  from?: string;
  to?: string;
}): Promise<ConsumptionAnalytics> {
  const query = toPagedQueryParams({
    scope: "user",
    scopeId: params.userId,
    timeRange: params.timeRange,
    meterId: params.meterId,
    from: params.from,
    to: params.to,
  } as PagedQuery & Record<string, unknown>);

  const { data } = await apiClient.get<ConsumptionAnalytics>("/api/analytics/consumption", {
    params: query,
  });
  return data;
}

export async function getMeters(userId: EntityId): Promise<Meter[]> {
  const { data } = await apiClient.get<PagedResult<Meter>>("/api/meters/paged", {
    params: toPagedQueryParams({
      userId,
      page: 1,
      pageSize: 100,
      sortBy: "meterNumber",
      sortDir: "asc",
    } as PagedQuery & Record<string, unknown>),
  });
  return data.items;
}

export async function getBillsPaged(params: {
  page?: number;
  pageSize?: number;
  status?: string;
  sortBy?: string;
  sortDir?: SortDirection;
} = {}): Promise<PagedResult<Bill>> {
  const query = toPagedQueryParams({
    page: params.page ?? 1,
    pageSize: params.pageSize ?? 8,
    status: params.status && params.status !== "All" ? params.status : undefined,
    sortBy: params.sortBy ?? "billingMonth",
    sortDir: params.sortDir ?? "desc",
  } as PagedQuery & Record<string, unknown>);

  const { data } = await apiClient.get<PagedResult<Bill>>("/api/bills/paged", {
    params: query,
  });
  return data;
}

export async function getBillDetails(billId: EntityId): Promise<BillDetail> {
  const { data } = await apiClient.get<BillDetail>(`/api/bills/${billId}/details`);
  return data;
}

function parseContentDispositionFileName(headerValue: unknown, fallback: string): string {
  if (typeof headerValue !== "string" || !headerValue.trim()) {
    return fallback;
  }

  const utf8Match = /filename\*=UTF-8''([^;\r\n]+)/i.exec(headerValue);
  if (utf8Match?.[1]) {
    try {
      const decoded = decodeURIComponent(utf8Match[1].trim().replace(/^"|"$/g, ""));
      const sanitized = decoded.replace(/[\\/:*?"<>|]/g, "_").trim();
      if (sanitized) return sanitized;
    } catch {
      // Fall through to standard filename parsing
    }
  }

  const plainMatch = /filename="?([^";\r\n]+)"?/i.exec(headerValue);
  if (plainMatch?.[1]) {
    const sanitized = plainMatch[1].trim().replace(/[\\/:*?"<>|]/g, "_");
    if (sanitized) return sanitized;
  }

  return fallback;
}

async function parseBlobError(blob: Blob, status: number | null): Promise<ApiError> {
  try {
    const text = await blob.text();
    const parsed = JSON.parse(text) as ProblemDetails & ValidationProblemDetails & { message?: string };
    const message = parsed.detail || parsed.message || parsed.title || "Could not download the bill PDF.";
    return new ApiError({
      message,
      status,
      errorCode: parsed.errorCode,
      title: parsed.title,
      detail: parsed.detail,
      fieldErrors: parsed.errors ?? {},
      traceId: parsed.traceId,
    });
  } catch {
    return new ApiError({
      message: "Could not download the bill PDF.",
      status,
    });
  }
}

export async function downloadBillPdf(billId: EntityId): Promise<DownloadedFile> {
  try {
    const response = await apiClient.get<Blob>(`/api/bills/${billId}/pdf`, {
      responseType: "blob",
    });

    const contentType =
      (response.headers["content-type"] as string | undefined) ||
      response.data.type ||
      "application/pdf";

    if (contentType.includes("json") || contentType.includes("problem")) {
      throw await parseBlobError(response.data, response.status);
    }

    const fileName = parseContentDispositionFileName(
      response.headers["content-disposition"],
      `bill-${billId}.pdf`,
    );

    return {
      blob: response.data,
      fileName,
      contentType,
    };
  } catch (error) {
    if (error instanceof ApiError) {
      throw error;
    }
    throw error;
  }
}

export async function getMeterReadingsPaged(params: {
  meterId?: EntityId;
  from?: string;
  to?: string;
  page?: number;
  pageSize?: number;
  sortBy?: string;
  sortDir?: SortDirection;
} = {}): Promise<PagedResult<MeterReading>> {
  const query = toPagedQueryParams({
    meterId: params.meterId,
    from: params.from,
    to: params.to,
    page: params.page ?? 1,
    pageSize: params.pageSize ?? 10,
    sortBy: params.sortBy ?? "readingTime",
    sortDir: params.sortDir ?? "desc",
  } as PagedQuery & Record<string, unknown>);

  const { data } = await apiClient.get<PagedResult<MeterReading>>("/api/meterreadings/paged", {
    params: query,
  });
  return data;
}

export async function getNotificationsPaged(params: {
  filter?: NotificationFilter;
  page?: number;
  pageSize?: number;
} = {}): Promise<PagedResult<Notification>> {
  const query = toPagedQueryParams({
    isRead: params.filter === "Unread" ? false : undefined,
    page: params.page ?? 1,
    pageSize: params.pageSize ?? 10,
    sortBy: "createdAt",
    sortDir: "desc",
  } as PagedQuery & Record<string, unknown>);

  const { data } = await apiClient.get<PagedResult<Notification>>("/api/notifications/paged", {
    params: query,
  });
  return data;
}

export async function getUnreadNotificationCount(): Promise<number> {
  const { data } = await apiClient.get<UnreadCountResponse>("/api/notifications/unread-count");
  return data.unreadCount;
}

export async function markNotificationAsRead(notificationId: EntityId): Promise<NotificationActionResponse> {
  const { data } = await apiClient.patch<NotificationActionResponse>(`/api/notifications/${notificationId}/read`);
  notifyNotificationsUpdated(data.unreadCount);
  return data;
}

export async function markAllNotificationsAsRead(): Promise<MarkAllNotificationsReadResponse> {
  const { data } = await apiClient.patch<MarkAllNotificationsReadResponse>("/api/notifications/read-all");
  notifyNotificationsUpdated(data.unreadCount);
  return data;
}
