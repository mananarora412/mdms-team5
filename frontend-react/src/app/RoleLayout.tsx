import { Suspense, useCallback, useEffect, useState } from "react";
import { Outlet, useLocation, useNavigate } from "react-router-dom";
import { useAuth } from "../features/auth/context/useAuth";
import { toast } from "../shared/components";
import { Loader } from "../shared/components/Loader";
import { AppLayout } from "../shared/layout/AppLayout";
import type { RoleProfile, UserRole } from "../shared/layout/navConfig";
import {
  RealtimeEventTypes,
  useRealtimeInvalidation,
} from "../shared/realtime";
import {
  getLatestNotifications,
  getUnreadNotificationCount,
  markAllNotificationsAsRead,
  markNotificationAsRead,
  NOTIFICATIONS_UPDATED_EVENT,
  type HeaderNotification,
} from "../shared/services/notificationsService";
import type { AuthUserDto } from "../shared/types/api";
import { ROUTES } from "./routePaths";

export interface RoleLayoutProps {
  role?: UserRole;
}

function getInitials(fullName: string): string {
  const parts = fullName.trim().split(/\s+/).filter(Boolean);
  if (parts.length === 0) return "U";
  if (parts.length === 1) return parts[0].slice(0, 2).toUpperCase();
  return `${parts[0][0]}${parts[parts.length - 1][0]}`.toUpperCase();
}

function toRoleProfile(user: AuthUserDto): RoleProfile {
  let title = "Consumer";
  if (user.role === "EnterpriseAdmin") {
    title = "Enterprise Admin";
  } else if (user.role === "ZoneAdmin") {
    title = user.zoneName ? `Zone Admin · ${user.zoneName}` : "Zone Admin";
  }

  return {
    name: user.fullName,
    title,
    initials: getInitials(user.fullName),
  };
}

export function RoleLayout({ role }: RoleLayoutProps) {
  const location = useLocation();
  const navigate = useNavigate();
  const { user, role: authRole, logout } = useAuth();

  const resolvedRole: UserRole = authRole ?? role ?? "end-user";
  const profile: RoleProfile | undefined = user ? toRoleProfile(user) : undefined;

  const [unreadCount, setUnreadCount] = useState<number>(0);
  const [notifications, setNotifications] = useState<HeaderNotification[]>([]);
  const [settledNotifKey, setSettledNotifKey] = useState<string | null>(null);
  const [notificationsError, setNotificationsError] = useState<string | null>(null);
  const [refreshTick, setRefreshTick] = useState<number>(0);

  const notifKey = user ? `${user.userId}:${refreshTick}` : "guest";
  const notificationsLoading = Boolean(user) && settledNotifKey !== notifKey;

  useEffect(() => {
    if (!user) return;
    let cancelled = false;

    const fetchHeaderNotifications = () => {
      Promise.all([getUnreadNotificationCount(), getLatestNotifications(10)])
        .then(([count, latest]) => {
          if (cancelled) return;
          setUnreadCount(count);
          setNotifications(latest);
          setNotificationsError(null);
        })
        .catch((err: unknown) => {
          if (cancelled) return;
          setNotificationsError(
            err instanceof Error
              ? err.message
              : "Unable to load notifications.",
          );
        })
        .finally(() => {
          if (!cancelled) {
            setSettledNotifKey(notifKey);
          }
        });
    };

    fetchHeaderNotifications();
    window.addEventListener(NOTIFICATIONS_UPDATED_EVENT, fetchHeaderNotifications);
    return () => {
      cancelled = true;
      window.removeEventListener(NOTIFICATIONS_UPDATED_EVENT, fetchHeaderNotifications);
    };
  }, [user, notifKey]);

  const refreshNotificationsSilent = useCallback(async () => {
    if (!user) return;
    try {
      const [count, latest] = await Promise.all([
        getUnreadNotificationCount(),
        getLatestNotifications(10),
      ]);
      setUnreadCount(count);
      setNotifications(latest);
      setNotificationsError(null);
    } catch {
      // Keep existing header notifications on transient background refresh error.
    }
  }, [user]);

  useRealtimeInvalidation({
    eventTypes: [
      RealtimeEventTypes.NotificationCreated,
      RealtimeEventTypes.NotificationUpdated,
      RealtimeEventTypes.AlertCreated,
      RealtimeEventTypes.AlertLifecycleChanged,
    ],
    onInvalidate: refreshNotificationsSilent,
    enabled: Boolean(user),
    debounceMs: 300,
    pollIntervalMs: 15_000,
  });

  const handleMarkNotificationRead = useCallback(
    async (notificationId: number) => {
      try {
        const result = await markNotificationAsRead(notificationId);
        setUnreadCount(result.unreadCount);
        setNotifications((prev) =>
          prev.map((item) =>
            item.notificationId === notificationId
              ? { ...item, isRead: true }
              : item,
          ),
        );
      } catch (err: unknown) {
        toast.error(
          err instanceof Error
            ? err.message
            : "Could not mark notification as read.",
        );
      }
    },
    [setUnreadCount, setNotifications],
  );

  const handleMarkAllNotificationsRead = useCallback(async () => {
    try {
      const result = await markAllNotificationsAsRead();
      setUnreadCount(result.unreadCount);
      setNotifications((prev) => prev.map((item) => ({ ...item, isRead: true })));
    } catch (err: unknown) {
      toast.error(
        err instanceof Error
          ? err.message
          : "Could not mark all notifications as read.",
      );
    }
  }, [setUnreadCount, setNotifications]);

  const handleNavigate = (path: string) => {
    navigate(path);
  };

  const handleLogout = () => {
    void logout().finally(() => {
      navigate(ROUTES.LOGIN, { replace: true });
    });
  };

  return (
    <AppLayout
      role={resolvedRole}
      currentPath={location.pathname}
      unreadNotificationCount={user ? unreadCount : undefined}
      notifications={notifications}
      notificationsLoading={notificationsLoading}
      notificationsError={notificationsError}
      onMarkNotificationRead={handleMarkNotificationRead}
      onMarkAllNotificationsRead={handleMarkAllNotificationsRead}
      onRefreshNotifications={() => setRefreshTick((t) => t + 1)}
      onNavigate={handleNavigate}
      onLogout={handleLogout}
      user={profile}
    >
      <Suspense
        fallback={
          <div className="flex min-h-[40vh] items-center justify-center">
            <Loader size="lg" label="Loading page..." />
          </div>
        }
      >
        <Outlet context={{ role: resolvedRole, user }} />
      </Suspense>
    </AppLayout>
  );
}
