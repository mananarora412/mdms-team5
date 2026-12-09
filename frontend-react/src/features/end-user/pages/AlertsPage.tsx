import { useCallback, useEffect, useState } from "react";
import { useTranslation } from "react-i18next";
import { Link, useSearchParams } from "react-router-dom";
import {
  AlertCircle,
  Bell,
  Check,
  CheckCheck,
  CheckCircle2,
  CreditCard,
  Gauge,
  SlidersHorizontal,
  Wrench,
  Zap,
} from "lucide-react";
import { toast } from "sonner";
import {
  Button,
  EmptyState,
  PageHeader,
  SegmentedControl,
  Skeleton,
} from "../../../shared/components";
import { PaginationBar } from "../../../shared/components/ui/pagination";
import { RealtimeEventTypes, useRealtimeInvalidation } from "../../../shared/realtime";
import { NOTIFICATIONS_UPDATED_EVENT } from "../../../shared/services/notificationsService";
import { isApiError } from "../../../shared/types/api";
import {
  getNotificationDeliveriesPaged,
  getNotificationsPaged,
  getUnreadNotificationCount,
  markAllNotificationsAsRead,
  markNotificationAsRead,
} from "../services/endUserService";
import type {
  Notification,
  NotificationDelivery,
  NotificationFilter,
} from "../types/endUser";
import { formatDate } from "../utils";

const PAGE_SIZE = 10;
const FILTERS: readonly NotificationFilter[] = ["All", "Unread"];

export default function AlertsPage() {
  const { t } = useTranslation();
  const [searchParams, setSearchParams] = useSearchParams();
  const rawFilter = searchParams.get("filter");
  const filter: NotificationFilter = rawFilter === "Unread" ? "Unread" : "All";
  const rawPage = Number(searchParams.get("page") ?? "1");
  const page = Number.isInteger(rawPage) && rawPage > 0 ? rawPage : 1;

  const [items, setItems] = useState<Notification[]>([]);
  const [deliveriesByNotification, setDeliveriesByNotification] = useState<
    Record<number, NotificationDelivery[]>
  >({});
  const [totalCount, setTotalCount] = useState(0);
  const [totalPages, setTotalPages] = useState(1);
  const [unreadCount, setUnreadCount] = useState(0);
  const [errorMessage, setErrorMessage] = useState<string | null>(null);
  const [markingId, setMarkingId] = useState<number | null>(null);
  const [markingAll, setMarkingAll] = useState(false);

  const queryKey = `${filter}:${page}`;
  const [loadedKey, setLoadedKey] = useState<string | null>(null);
  const loading = loadedKey !== queryKey;

  const updateParams = useCallback(
    (nextFilter: NotificationFilter, nextPage: number) => {
      const next = new URLSearchParams();
      if (nextFilter === "Unread") next.set("filter", "Unread");
      if (nextPage > 1) next.set("page", String(nextPage));
      setSearchParams(next, { replace: true });
    },
    [setSearchParams],
  );

  const groupDeliveries = (deliveries: NotificationDelivery[]) => {
    const grouped: Record<number, NotificationDelivery[]> = {};
    for (const delivery of deliveries) {
      if (!delivery.notificationId) continue;
      if (!grouped[delivery.notificationId]) {
        grouped[delivery.notificationId] = [];
      }
      grouped[delivery.notificationId].push(delivery);
    }
    return grouped;
  };

  const loadNotifications = useCallback(() => {
    let cancelled = false;

    Promise.all([
      getNotificationsPaged({ filter, page, pageSize: PAGE_SIZE }),
      getUnreadNotificationCount(),
      getNotificationDeliveriesPaged({ page: 1, pageSize: 50 }).catch(() => ({ items: [] })),
    ])
      .then(([paged, unread, deliveries]) => {
        if (cancelled) return;
        setErrorMessage(null);
        setItems(paged.items);
        setDeliveriesByNotification(groupDeliveries(deliveries.items));
        setTotalCount(paged.totalCount);
        setTotalPages(Math.max(1, paged.totalPages));
        setUnreadCount(unread);
        setLoadedKey(queryKey);
      })
      .catch((error: unknown) => {
        if (cancelled) return;
        const msg = isApiError(error) ? error.message : t("endUser.alerts.loadError");
        setItems([]);
        setDeliveriesByNotification({});
        setTotalCount(0);
        setErrorMessage(msg);
        setLoadedKey(queryKey);
      });

    return () => {
      cancelled = true;
    };
  }, [filter, page, queryKey, t]);

  const refreshNotificationsSilently = useCallback(async () => {
    const [paged, unread, deliveries] = await Promise.all([
      getNotificationsPaged({ filter, page, pageSize: PAGE_SIZE }),
      getUnreadNotificationCount(),
      getNotificationDeliveriesPaged({ page: 1, pageSize: 50 }).catch(() => ({ items: [] })),
    ]);
    setErrorMessage(null);
    setItems(paged.items);
    setDeliveriesByNotification(groupDeliveries(deliveries.items));
    setTotalCount(paged.totalCount);
    setTotalPages(Math.max(1, paged.totalPages));
    setUnreadCount(unread);
  }, [filter, page]);

  useEffect(() => {
    const cleanup = loadNotifications();
    return cleanup;
  }, [loadNotifications]);

  useEffect(() => {
    const handleSync = () => {
      void refreshNotificationsSilently().catch(() => {
        // Keep current visible list on transient refresh errors.
      });
    };
    window.addEventListener(NOTIFICATIONS_UPDATED_EVENT, handleSync);
    return () => {
      window.removeEventListener(NOTIFICATIONS_UPDATED_EVENT, handleSync);
    };
  }, [refreshNotificationsSilently]);

  useRealtimeInvalidation({
    eventTypes: [
      RealtimeEventTypes.NotificationCreated,
      RealtimeEventTypes.NotificationUpdated,
      RealtimeEventTypes.AlertCreated,
      RealtimeEventTypes.AlertLifecycleChanged,
    ],
    onInvalidate: refreshNotificationsSilently,
    debounceMs: 400,
    pollIntervalMs: 10_000,
  });

  const handleMarkRead = async (notificationId: number) => {
    if (markingId !== null || markingAll) return;
    setMarkingId(notificationId);
    try {
      const response = await markNotificationAsRead(notificationId);
      setUnreadCount(response.unreadCount);
      if (filter === "Unread") {
        setItems((prev) => prev.filter((n) => n.notificationId !== notificationId));
        setTotalCount((prev) => Math.max(0, prev - 1));
      } else {
        setItems((prev) =>
          prev.map((n) =>
            n.notificationId === notificationId ? { ...n, isRead: true } : n,
          ),
        );
      }
    } catch (error: unknown) {
      toast.error(
        isApiError(error) ? error.message : t("endUser.alerts.markReadError"),
      );
    } finally {
      setMarkingId(null);
    }
  };

  const handleMarkAllRead = async () => {
    if (markingAll || unreadCount === 0) return;
    setMarkingAll(true);
    try {
      const response = await markAllNotificationsAsRead();
      setUnreadCount(response.unreadCount);
      if (filter === "Unread") {
        setItems([]);
        setTotalCount(0);
        setTotalPages(1);
        if (page > 1) updateParams("Unread", 1);
      } else {
        setItems((prev) => prev.map((n) => ({ ...n, isRead: true })));
      }
      toast.success(
        response.markedCount > 0
          ? t("endUser.alerts.markedCount", { count: response.markedCount })
          : t("endUser.alerts.allAlreadyRead"),
      );
    } catch (error: unknown) {
      toast.error(
        isApiError(error) ? error.message : t("endUser.alerts.markAllReadError"),
      );
    } finally {
      setMarkingAll(false);
    }
  };

  const iconFor = (type: string | null) => {
    const normalized = (type ?? "").toLowerCase();
    if (normalized.includes("bill")) return CreditCard;
    if (normalized.includes("payment")) return CheckCircle2;
    if (normalized.includes("maintenance")) return Wrench;
    if (normalized.includes("consumption")) return Zap;
    return Gauge;
  };

  const formatChannelLabel = (channel: string) => {
    switch (channel.toLowerCase()) {
      case "email":
        return t("endUser.alerts.channelEmail");
      case "sms":
        return t("endUser.alerts.channelSms");
      default:
        return t("endUser.alerts.channelInApp");
    }
  };

  const formatDeliveryBadge = (status: string): { label: string; className: string } => {
    switch (status) {
      case "ConfirmedDelivered":
        return {
          label: t("endUser.alerts.deliveryConfirmed"),
          className: "border-success/30 bg-success-soft text-success",
        };
      case "ProviderAccepted":
        return {
          label: t("endUser.alerts.deliveryAccepted"),
          className: "border-primary/30 bg-primary-soft text-primary",
        };
      case "Simulated":
        return {
          label: t("endUser.alerts.deliverySimulated"),
          className: "border-border bg-surface text-muted-foreground",
        };
      case "SuppressedByPreference":
        return {
          label: t("endUser.alerts.deliverySuppressed"),
          className: "border-border bg-surface text-muted-foreground",
        };
      case "RetryableFailed":
      case "TerminalFailed":
        return {
          label: t("endUser.alerts.deliveryFailed"),
          className: "border-destructive/30 bg-destructive-soft text-destructive",
        };
      default:
        return {
          label: t("endUser.alerts.deliveryPending"),
          className: "border-border bg-surface text-muted-foreground",
        };
    }
  };

  return (
    <div className="space-y-6">
      <PageHeader
        eyebrow={t("endUser.bills.eyebrow")}
        title={t("endUser.alerts.title")}
        subtitle={t("endUser.alerts.subtitle")}
        actions={
          <div className="flex flex-wrap items-center gap-2.5">
            <Button asChild variant="outline" size="sm">
              <Link to="/profile?tab=notifications">
                <SlidersHorizontal className="size-3.5" />
                {t("endUser.alerts.preferencesLink")}
              </Link>
            </Button>
            {unreadCount > 0 && (
              <Button
                type="button"
                variant="outline"
                size="sm"
                onClick={handleMarkAllRead}
                disabled={markingAll || markingId !== null}
              >
                <CheckCheck className="size-3.5" />
                {markingAll ? t("header.marking") : t("endUser.alerts.markAllReadCount", { count: unreadCount })}
              </Button>
            )}
            <SegmentedControl
              options={FILTERS}
              value={filter}
              onChange={(nextFilter) => updateParams(nextFilter, 1)}
              label={t("endUser.alerts.filterAria")}
            />
          </div>
        }
      />

      {loading ? (
        <div className="panel space-y-3 p-5" aria-label={t("header.loadingNotifications")}>
          {[0, 1, 2].map((key) => (
            <Skeleton key={key} className="h-16 w-full rounded-lg" />
          ))}
        </div>
      ) : errorMessage ? (
        <div className="panel">
          <EmptyState
            icon={AlertCircle}
            title={t("endUser.alerts.loadError")}
            description={errorMessage}
            action={
              <Button type="button" variant="outline" size="sm" onClick={loadNotifications}>
                {t("common.retry")}
              </Button>
            }
          />
        </div>
      ) : items.length === 0 ? (
        <div className="panel">
          <EmptyState
            icon={Bell}
            title={filter === "Unread" ? t("endUser.alerts.caughtUpTitle") : t("endUser.alerts.noNotificationsTitle")}
            description={
              filter === "Unread"
                ? t("endUser.alerts.caughtUpDesc")
                : t("endUser.alerts.noNotificationsDesc")
            }
            action={
              filter === "Unread" ? (
                <Button
                  type="button"
                  variant="outline"
                  size="sm"
                  onClick={() => updateParams("All", 1)}
                >
                  {t("header.viewAllNotifications")}
                </Button>
              ) : undefined
            }
          />
        </div>
      ) : (
        <div className="space-y-4">
          <div className="panel divide-y divide-border" role="list">
            {items.map((item) => {
              const Icon = iconFor(item.type);
              const isMarking = markingId === item.notificationId;
              const deliveries = (deliveriesByNotification[item.notificationId] ?? []).filter(
                (d) => d.channel !== "InApp",
              );
              return (
                <article
                  key={item.notificationId}
                  role="listitem"
                  className={`flex items-start gap-3 p-4 sm:gap-4 sm:px-5 ${
                    item.isRead ? "" : "bg-primary-soft/40"
                  }`}
                >
                  <span
                    className={`mt-0.5 grid size-9 shrink-0 place-items-center rounded-lg ${
                      item.isRead
                        ? "bg-surface text-muted-foreground"
                        : "bg-primary-soft text-primary"
                    }`}
                  >
                    <Icon className="size-4" />
                  </span>
                  <div className="min-w-0 flex-1">
                    <div className="flex flex-wrap items-center gap-2">
                      <h2 className="text-sm font-medium text-foreground">{item.title}</h2>
                      {!item.isRead && (
                        <span className="rounded-full bg-primary px-2 py-0.5 text-[10px] font-medium text-primary-foreground">
                          {t("endUser.alerts.newBadge")}
                        </span>
                      )}
                      {deliveries.map((delivery) => {
                        const badge = formatDeliveryBadge(delivery.status);
                        return (
                          <span
                            key={delivery.deliveryId}
                            title={delivery.errorMessage ?? undefined}
                            className={`inline-flex items-center rounded-full border px-2 py-0.5 text-[10px] font-medium ${badge.className}`}
                          >
                            {formatChannelLabel(delivery.channel)}: {badge.label}
                          </span>
                        );
                      })}
                    </div>
                    <p className="mt-1 text-sm leading-relaxed text-muted-foreground">
                      {item.message || t("endUser.alerts.noAdditionalDetails")}
                    </p>
                    {item.createdAt && (
                      <time
                        className="mt-2 block text-xs text-subtle-foreground"
                        dateTime={item.createdAt}
                      >
                        {formatDate(item.createdAt, {
                          day: "2-digit",
                          month: "short",
                          year: "numeric",
                          hour: "2-digit",
                          minute: "2-digit",
                        })}
                      </time>
                    )}
                  </div>
                  {!item.isRead && (
                    <div className="flex shrink-0 items-center gap-2">
                      <Button
                        type="button"
                        variant="ghost"
                        size="sm"
                        onClick={() => handleMarkRead(item.notificationId)}
                        disabled={isMarking || markingAll}
                      >
                        <Check className="size-3.5" />
                        {isMarking ? t("common.saving") : t("header.markRead")}
                      </Button>
                      <span
                        className="size-2 shrink-0 rounded-full bg-primary"
                        aria-label={t("common.unread")}
                      />
                    </div>
                  )}
                </article>
              );
            })}
          </div>

          <PaginationBar
            currentPage={page}
            totalPages={totalPages}
            totalRecords={totalCount}
            pageSize={PAGE_SIZE}
            onPageChange={(nextPage) => updateParams(filter, nextPage)}
          />
        </div>
      )}
    </div>
  );
}
