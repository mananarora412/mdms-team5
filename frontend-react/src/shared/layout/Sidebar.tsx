import { useTranslation } from "react-i18next";

import { cn } from "../utils/cn";
import { BrandMark } from "./BrandMark";
import { ROLE_META, ROLE_NAVIGATION, type UserRole } from "./navConfig";

export interface SidebarProps {
  role: UserRole;
  currentPath: string;
  unreadNotificationCount?: number;
  onNavigate?: (path: string) => void;
  onItemSelect?: () => void;
}

function isRouteActive(currentPath: string, targetPath: string): boolean {
  return currentPath === targetPath || currentPath.startsWith(`${targetPath}/`);
}

export function Sidebar({ role, currentPath, unreadNotificationCount, onNavigate, onItemSelect }: SidebarProps) {
  const { t } = useTranslation();
  const nav = ROLE_NAVIGATION[role];
  const meta = ROLE_META[role];

  return (
    <div className="flex h-full flex-col">
      <div className="flex h-14 shrink-0 items-center gap-2.5 border-b border-sidebar-border/60 px-4">
        <BrandMark />
        <div className="leading-tight">
          <div className="text-[14.5px] font-semibold tracking-[-0.02em] text-sidebar-accent-foreground">
            MDMS
          </div>
          <div className="text-[11px] text-sidebar-muted">
            {t(`roles.${role}.subtitle`, { defaultValue: meta.subtitle })}
          </div>
        </div>
      </div>

      <nav aria-label={t("nav.mainNavigation")} className="flex-1 space-y-5 overflow-y-auto px-3 py-4">
        {nav.map((group) => (
          <div key={group.section}>
            <div className="px-2.5 pb-1.5 text-[10.5px] font-medium uppercase tracking-[0.08em] text-sidebar-muted">
              {t(`nav.sections.${group.section}`, { defaultValue: group.section })}
            </div>
            <ul className="space-y-0.5">
              {group.items.map((item) => {
                const active = isRouteActive(currentPath, item.to);
                const Icon = item.icon;

                return (
                  <li key={item.to}>
                    <a
                      href={item.to}
                      aria-current={active ? "page" : undefined}
                      onClick={(event) => {
                        if (onNavigate) {
                          event.preventDefault();
                          onNavigate(item.to);
                        }
                        onItemSelect?.();
                      }}
                      className={cn(
                        "group relative flex h-8 w-full cursor-pointer items-center gap-2.5 rounded-lg px-2.5 text-left text-[13px] font-medium transition-soft focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-sidebar-ring",
                        active
                          ? "bg-sidebar-accent text-sidebar-accent-foreground"
                          : "text-sidebar-foreground/85 hover:bg-sidebar-accent/60 hover:text-sidebar-accent-foreground",
                      )}
                    >
                      <span
                        aria-hidden="true"
                        className={cn(
                          "absolute left-0 top-1/2 h-4 w-[2px] -translate-y-1/2 rounded-full bg-sidebar-primary transition-soft",
                          active ? "opacity-100" : "opacity-0",
                        )}
                      />
                      <Icon
                        className={cn(
                          "size-[15px] shrink-0 transition-soft",
                          active
                            ? "text-sidebar-primary"
                            : "text-sidebar-muted group-hover:text-sidebar-foreground",
                        )}
                        strokeWidth={1.8}
                      />
                      <span className="flex-1 truncate">
                        {t(`nav.items.${item.label}`, { defaultValue: item.label })}
                      </span>
                      {(() => {
                        const badgeText =
                          unreadNotificationCount !== undefined && item.to.endsWith("/alerts")
                            ? unreadNotificationCount > 0
                              ? String(unreadNotificationCount)
                              : undefined
                            : item.badge;
                        return badgeText ? (
                          <span
                            className={cn(
                              "num rounded-full px-1.5 py-px text-[10.5px] font-medium",
                              active
                                ? "bg-sidebar-primary text-sidebar-primary-foreground"
                                : "bg-destructive-soft text-destructive",
                            )}
                          >
                            {badgeText}
                          </span>
                        ) : null;
                      })()}
                    </a>
                  </li>
                );
              })}
            </ul>
          </div>
        ))}
      </nav>
    </div>
  );
}
