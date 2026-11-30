import { useEffect, useState } from "react";
import { Bell, CheckCircle2, CreditCard, Gauge, Wrench, Zap } from "lucide-react";
import { EmptyState, PageHeader, SegmentedControl, Skeleton } from "../../../shared/components";
import { toast } from "sonner";
import { getNotifications } from "../services/endUserService";
import type { Notification, NotificationFilter } from "../types/endUser";
import { formatDate } from "../utils";

const filters: readonly NotificationFilter[] = ["All", "Unread"];

export default function AlertsPage() {
  const [filter, setFilter] = useState<NotificationFilter>("All");
  const [items, setItems] = useState<Notification[]>([]);
  const [loadedFilter, setLoadedFilter] = useState<NotificationFilter | null>(null);
  const loading = loadedFilter !== filter;

  useEffect(() => {
    getNotifications(filter).then((notifications) => { setItems(notifications); setLoadedFilter(filter); }).catch(() => { setItems([]); setLoadedFilter(filter); toast.error("Could not load notifications."); });
  }, [filter]);

  const iconFor = (type: string) => {
    if (type.toLowerCase().includes("bill")) return CreditCard;
    if (type.toLowerCase().includes("payment")) return CheckCircle2;
    if (type.toLowerCase().includes("maintenance")) return Wrench;
    if (type.toLowerCase().includes("consumption")) return Zap;
    return Gauge;
  };

  return <div className="space-y-6">
    <PageHeader eyebrow="Account" title="Alerts & notifications" subtitle="Billing reminders, meter activity and service updates for your account." actions={<SegmentedControl options={filters} value={filter} onChange={setFilter} label="Notification filter" />} />
    {loading ? <div className="panel space-y-3 p-5" aria-label="Loading notifications">{[0, 1, 2].map((key) => <Skeleton key={key} className="h-16 w-full rounded-lg" />)}</div> : items.length === 0 ? <div className="panel"><EmptyState icon={Bell} title={filter === "Unread" ? "You're all caught up" : "No notifications yet"} description={filter === "Unread" ? "There are no unread notifications for your account." : "Your account notifications will appear here."} /></div> : <div className="panel divide-y divide-border">
      {items.map((item) => {
        const Icon = iconFor(item.type);
        return <article key={item.id} className={`flex gap-3 p-4 sm:gap-4 sm:px-5 ${item.isRead ? "" : "bg-primary-soft/40"}`}>
          <span className={`mt-0.5 grid size-9 shrink-0 place-items-center rounded-lg ${item.isRead ? "bg-surface text-muted-foreground" : "bg-primary-soft text-primary"}`}><Icon className="size-4" /></span>
          <div className="min-w-0 flex-1"><div className="flex flex-wrap items-center gap-2"><h2 className="text-sm font-medium text-foreground">{item.title}</h2>{!item.isRead && <span className="rounded-full bg-primary px-2 py-0.5 text-[10px] font-medium text-primary-foreground">New</span>}</div><p className="mt-1 text-sm leading-relaxed text-muted-foreground">{item.message}</p><time className="mt-2 block text-xs text-subtle-foreground" dateTime={item.createdAt}>{formatDate(item.createdAt, { day: "2-digit", month: "short", year: "numeric", hour: "2-digit", minute: "2-digit" })}</time></div>
          {!item.isRead && <span className="mt-2 size-2 shrink-0 rounded-full bg-primary" aria-label="Unread" />}
        </article>;
      })}
    </div>}
    <p className="text-xs text-muted-foreground">Notifications are displayed from the Phase 1 demo dataset. Read status is not changed in this read-only phase.</p>
  </div>;
}
