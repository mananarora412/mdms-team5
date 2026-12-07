import { Bell, Check, CheckCheck, ChevronDown, Globe, LogOut, Menu, RefreshCw, UserCog } from "lucide-react";
import { useState } from "react";
import { useTranslation } from "react-i18next";

import { getStoredAccessToken } from "../../features/auth/services/authStorage";
import { updateMyPreferences } from "../../features/auth/services/preferencesService";
import { formatLocalizedDateTime } from "../i18n/format";
import { normalizeLanguageCode, setClientLanguage, SUPPORTED_LANGUAGES } from "../i18n/i18n";

import {
  DropdownMenu,
  DropdownMenuContent,
  DropdownMenuItem,
  DropdownMenuLabel,
  DropdownMenuSeparator,
  DropdownMenuTrigger,
} from "../components/ui/dropdown-menu";
import type { HeaderNotification } from "../services/notificationsService";
import { ThemeToggle } from "../theme/ThemeToggle";
import { cn } from "../utils/cn";
import { BrandMark } from "./BrandMark";
import {
  ROLE_META,
  type LanguageCode,
  type RoleProfile,
  type UserRole,
} from "./navConfig";

export interface HeaderProps {
  role: UserRole;
  user?: RoleProfile;
  unreadNotificationCount?: number;
  notifications?: HeaderNotification[];
  notificationsLoading?: boolean;
  notificationsError?: string | null;
  onMarkNotificationRead?: (notificationId: number) => void | Promise<void>;
  onMarkAllNotificationsRead?: () => void | Promise<void>;
  onRefreshNotifications?: () => void;
  onMenuOpen: () => void;
  onNavigate?: (path: string) => void;
  onLogout?: () => void;
}

function formatNotificationTime(iso: string | null, language: string): string {
  if (!iso) return "";
  return formatLocalizedDateTime(
    iso,
    {
      month: "short",
      day: "numeric",
      hour: "numeric",
      minute: "2-digit",
    },
    language,
  );
}

function getNotificationToneClass(type: string | null, isRead: boolean): string {
  if (isRead) return "bg-muted-foreground/40";
  const normalized = type?.toLowerCase() ?? "";
  if (normalized.includes("critical") || normalized.includes("alert") || normalized.includes("danger")) {
    return "bg-destructive";
  }
  if (normalized.includes("warn") || normalized.includes("inactive")) {
    return "bg-warning";
  }
  if (normalized.includes("success") || normalized.includes("paid") || normalized.includes("resolved")) {
    return "bg-success";
  }
  return "bg-primary";
}

function getRoleAlertsPath(role: UserRole): string {
  if (role === "end-user") return "/user/alerts";
  if (role === "zone-admin") return "/zone/alerts";
  return "/enterprise/alerts";
}

export function Header({
  role,
  user,
  unreadNotificationCount,
  notifications = [],
  notificationsLoading = false,
  notificationsError = null,
  onMarkNotificationRead,
  onMarkAllNotificationsRead,
  onRefreshNotifications,
  onMenuOpen,
  onNavigate,
  onLogout,
}: HeaderProps) {
  const { t, i18n } = useTranslation();
  const language: LanguageCode = normalizeLanguageCode(i18n.language);
  const [pendingId, setPendingId] = useState<number | null>(null);
  const [markingAll, setMarkingAll] = useState(false);

  const handleLanguageChange = (code: LanguageCode) => {
    setClientLanguage(code);
    if (getStoredAccessToken()) {
      void updateMyPreferences({ preferredLanguage: code }).catch(() => {
        // Non-blocking: UI updates immediately.
      });
    }
  };
  const meta = ROLE_META[role];
  const person = user ?? meta.defaultProfile;
  const unreadCount =
    unreadNotificationCount ?? notifications.filter((n) => !n.isRead).length;
  const alertsPath = getRoleAlertsPath(role);

  return (
    <header className="sticky top-0 z-20 flex h-14 items-center gap-3 border-b border-border bg-background/90 px-4 backdrop-blur-sm sm:px-6 print:hidden">
      <button
        type="button"
        onClick={onMenuOpen}
        aria-label={t("header.openNavigation")}
        className="grid size-8 cursor-pointer place-items-center rounded-full text-muted-foreground transition-soft hover:bg-surface-hover hover:text-foreground focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-ring lg:hidden"
      >
        <Menu className="size-4" />
      </button>

      <a
        href={meta.homePath}
        onClick={(event) => {
          if (onNavigate) {
            event.preventDefault();
            onNavigate(meta.homePath);
          }
        }}
        aria-label={t("header.homeAria")}
        className="flex items-center gap-2 rounded-lg focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-ring lg:hidden"
      >
        <BrandMark className="size-6" />
        <span className="text-[14px] font-semibold tracking-[-0.02em] text-foreground">
          MDMS
        </span>
      </a>

      <div className="ml-auto flex items-center gap-2">
        <DropdownMenu>
          <DropdownMenuTrigger
            aria-label={t("header.selectLanguage")}
            className="inline-flex h-8 cursor-pointer items-center gap-1.5 rounded-full border border-border bg-card px-2.5 text-[12px] font-medium text-muted-foreground shadow-card outline-none transition-soft hover:border-border-strong hover:text-foreground focus-visible:ring-2 focus-visible:ring-ring"
          >
            <Globe className="size-3.5" strokeWidth={1.8} />
            <span>{language}</span>
            <ChevronDown className="size-3 opacity-70" strokeWidth={1.8} />
          </DropdownMenuTrigger>
          <DropdownMenuContent
            align="end"
            className="w-44 rounded-xl border-border bg-popover p-1.5 shadow-pop"
          >
            <DropdownMenuLabel className="px-2 py-1 text-[11px] font-medium text-muted-foreground">
              {t("header.language")}
            </DropdownMenuLabel>
            <DropdownMenuSeparator className="bg-border" />
            {SUPPORTED_LANGUAGES.map((option) => (
              <DropdownMenuItem
                key={option.code}
                onSelect={() => handleLanguageChange(option.code)}
                className="flex cursor-pointer items-center justify-between rounded-lg px-2 py-1.5 text-[13px] focus:bg-surface-hover"
              >
                <span>{t(`header.languages.${option.code}`, { defaultValue: option.nativeLabel })}</span>
                {language === option.code && (
                  <Check className="size-3.5 text-primary" strokeWidth={2} />
                )}
              </DropdownMenuItem>
            ))}
          </DropdownMenuContent>
        </DropdownMenu>

        <ThemeToggle />

        <DropdownMenu>
          <DropdownMenuTrigger
            aria-label={t("header.notificationsAria", { count: unreadCount })}
            className="relative grid size-8 cursor-pointer place-items-center rounded-full border border-border bg-card text-muted-foreground shadow-card outline-none transition-soft hover:border-border-strong hover:text-foreground focus-visible:ring-2 focus-visible:ring-ring"
          >
            <Bell className="size-4" strokeWidth={1.8} />
            {unreadCount > 0 && (
              <span
                aria-hidden="true"
                className="num absolute -right-1 -top-1 grid h-4 min-w-4 place-items-center rounded-full bg-primary px-1 text-[10px] font-semibold leading-none text-primary-foreground ring-2 ring-background"
              >
                {unreadCount}
              </span>
            )}
          </DropdownMenuTrigger>
          <DropdownMenuContent
            align="end"
            className="w-80 rounded-xl border-border bg-popover p-1.5 shadow-pop"
          >
            <DropdownMenuLabel className="flex items-center justify-between gap-2 px-2 py-1.5 text-xs font-semibold">
              <span>{t("header.notifications")}</span>
              <span className="flex items-center gap-2">
                <span className="num text-[11px] font-normal text-muted-foreground">
                  {t("header.unreadCount", { count: unreadCount })}
                </span>
                {unreadCount > 0 && onMarkAllNotificationsRead && (
                  <button
                    type="button"
                    disabled={markingAll}
                    onClick={(event) => {
                      event.preventDefault();
                      event.stopPropagation();
                      setMarkingAll(true);
                      Promise.resolve(onMarkAllNotificationsRead()).finally(() =>
                        setMarkingAll(false),
                      );
                    }}
                    className="inline-flex items-center gap-1 rounded-md px-1.5 py-0.5 text-[11px] font-medium text-primary hover:bg-surface-hover disabled:opacity-50"
                  >
                    <CheckCheck className="size-3" />
                    {markingAll ? t("header.marking") : t("header.markAllRead")}
                  </button>
                )}
              </span>
            </DropdownMenuLabel>
            <DropdownMenuSeparator className="bg-border" />
            {notificationsLoading && notifications.length === 0 ? (
              <div className="px-3 py-4 text-center text-xs text-muted-foreground">
                {t("header.loadingNotifications")}
              </div>
            ) : notificationsError && notifications.length === 0 ? (
              <div className="flex items-center justify-between gap-2 px-2.5 py-2.5 text-xs text-destructive">
                <span className="truncate">{notificationsError}</span>
                {onRefreshNotifications && (
                  <button
                    type="button"
                    onClick={onRefreshNotifications}
                    className="inline-flex shrink-0 items-center gap-1 rounded px-1.5 py-0.5 font-medium text-foreground hover:bg-surface-hover"
                  >
                    <RefreshCw className="size-3" />
                    {t("common.retry")}
                  </button>
                )}
              </div>
            ) : notifications.length === 0 ? (
              <div className="px-3 py-4 text-center text-xs text-muted-foreground">
                {t("header.noNotifications")}
              </div>
            ) : (
              <div className="max-h-80 overflow-y-auto">
                {notifications.map((item) => {
                  const metaParts = [
                    item.type,
                    formatNotificationTime(item.createdAt, i18n.language),
                  ].filter(Boolean);
                  const isPending = pendingId === item.notificationId;
                  return (
                    <DropdownMenuItem
                      key={item.notificationId}
                      onSelect={(event) => {
                        if (!item.isRead && onMarkNotificationRead) {
                          event.preventDefault();
                          setPendingId(item.notificationId);
                          Promise.resolve(
                            onMarkNotificationRead(item.notificationId),
                          ).finally(() => setPendingId(null));
                        } else {
                          onNavigate?.(alertsPath);
                        }
                      }}
                      className={cn(
                        "cursor-pointer items-start gap-2.5 rounded-lg px-2 py-2 focus:bg-surface-hover",
                        item.isRead && "opacity-75",
                      )}
                    >
                      <span
                        className={cn(
                          "mt-1.5 size-1.5 shrink-0 rounded-full",
                          getNotificationToneClass(item.type, item.isRead),
                        )}
                      />
                      <span className="min-w-0 flex-1">
                        <span className="flex items-start justify-between gap-2">
                          <span className="text-[12.5px] font-medium text-foreground">
                            {item.title}
                          </span>
                          {!item.isRead && (
                            <span className="shrink-0 text-[10px] font-medium text-primary">
                              {isPending ? "..." : t("header.markRead")}
                            </span>
                          )}
                        </span>
                        {item.message && (
                          <span className="line-clamp-2 block text-[11.5px] text-muted-foreground">
                            {item.message}
                          </span>
                        )}
                        {metaParts.length > 0 && (
                          <span className="mt-0.5 block text-[11px] text-muted-foreground/80">
                            {metaParts.join(" · ")}
                          </span>
                        )}
                      </span>
                    </DropdownMenuItem>
                  );
                })}
              </div>
            )}
            <DropdownMenuSeparator className="bg-border" />
            <DropdownMenuItem
              onSelect={() => onNavigate?.(alertsPath)}
              className="cursor-pointer justify-center rounded-lg py-1.5 text-xs font-medium text-primary focus:bg-surface-hover"
            >
              {role === "end-user" ? t("header.viewAllNotifications") : t("header.viewOperationalAlerts")}
            </DropdownMenuItem>
          </DropdownMenuContent>
        </DropdownMenu>

        <DropdownMenu>
          <DropdownMenuTrigger
            aria-label={t("header.userMenu")}
            className="flex cursor-pointer items-center gap-2.5 rounded-full py-0.5 pl-0.5 pr-0.5 outline-none transition-soft hover:bg-surface-hover focus-visible:ring-2 focus-visible:ring-ring md:pr-2.5"
          >
            <span className="grid size-7 place-items-center rounded-full bg-secondary text-[11px] font-semibold text-secondary-foreground ring-1 ring-border">
              {person.initials}
            </span>
            <span className="hidden text-left leading-tight md:block">
              <span className="block text-[12.5px] font-medium text-foreground">
                {person.name}
              </span>
              <span className="block text-[11px] text-muted-foreground">{person.title}</span>
            </span>
          </DropdownMenuTrigger>
          <DropdownMenuContent
            align="end"
            className="w-56 rounded-xl border-border bg-popover p-1.5 shadow-pop"
          >
            <DropdownMenuLabel className="px-2 text-xs font-normal text-muted-foreground">
              {t("header.signedInAs", { name: person.name })}
            </DropdownMenuLabel>
            <DropdownMenuSeparator className="bg-border" />
            <DropdownMenuItem
              onSelect={() => onNavigate?.("/profile")}
              className="cursor-pointer gap-2 rounded-lg text-[13px] focus:bg-surface-hover"
            >
              <UserCog className="size-3.5 text-muted-foreground" strokeWidth={1.8} />
              {t("header.profileAndSettings")}
            </DropdownMenuItem>
            <DropdownMenuSeparator className="bg-border" />
            <DropdownMenuItem
              onSelect={() => {
                if (onLogout) {
                  onLogout();
                } else {
                  onNavigate?.("/login");
                }
              }}
              className="cursor-pointer gap-2 rounded-lg text-[13px] focus:bg-surface-hover"
            >
              <LogOut className="size-3.5 text-muted-foreground" strokeWidth={1.8} />
              {t("header.logout")}
            </DropdownMenuItem>
          </DropdownMenuContent>
        </DropdownMenu>
      </div>
    </header>
  );
}
