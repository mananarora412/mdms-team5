import { apiClient } from "../../services/http";

export const NOTIFICATIONS_UPDATED_EVENT = "mdms:notifications-updated";

export interface HeaderNotification {
  notificationId: number;
  userId: number;
  title: string;
  message: string | null;
  type: string | null;
  isRead: boolean;
  createdAt: string | null;
}

export interface NotificationActionResult {
  notification: HeaderNotification;
  unreadCount: number;
}

export interface MarkAllNotificationsReadResult {
  markedCount: number;
  unreadCount: number;
}

export function notifyNotificationsUpdated(unreadCount?: number): void {
  window.dispatchEvent(
    new CustomEvent<{ unreadCount?: number }>(NOTIFICATIONS_UPDATED_EVENT, {
      detail: { unreadCount },
    }),
  );
}

export async function getLatestNotifications(
  limit = 10,
): Promise<HeaderNotification[]> {
  const { data } = await apiClient.get<HeaderNotification[]>(
    "/api/notifications/latest",
    { params: { limit } },
  );
  return data;
}

export async function getUnreadNotificationCount(): Promise<number> {
  const { data } = await apiClient.get<{ unreadCount: number }>(
    "/api/notifications/unread-count",
  );
  return data.unreadCount;
}

export async function markNotificationAsRead(
  notificationId: number,
): Promise<NotificationActionResult> {
  const { data } = await apiClient.patch<NotificationActionResult>(
    `/api/notifications/${notificationId}/read`,
  );
  notifyNotificationsUpdated(data.unreadCount);
  return data;
}

export async function markAllNotificationsAsRead(): Promise<MarkAllNotificationsReadResult> {
  const { data } = await apiClient.patch<MarkAllNotificationsReadResult>(
    "/api/notifications/read-all",
  );
  notifyNotificationsUpdated(data.unreadCount);
  return data;
}
