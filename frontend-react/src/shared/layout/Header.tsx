import { Bell, Check, ChevronDown, Globe, LogOut, Menu, UserCog } from "lucide-react";
import { useState } from "react";

import {
  DropdownMenu,
  DropdownMenuContent,
  DropdownMenuItem,
  DropdownMenuLabel,
  DropdownMenuSeparator,
  DropdownMenuTrigger,
} from "../components/ui/dropdown-menu";
import { ThemeToggle } from "../theme/ThemeToggle";
import { cn } from "../utils/cn";
import { BrandMark } from "./BrandMark";
import {
  LANGUAGE_OPTIONS,
  ROLE_META,
  STATIC_NOTIFICATIONS,
  type LanguageCode,
  type RoleProfile,
  type UserRole,
} from "./navConfig";

export interface HeaderProps {
  role: UserRole;
  user?: RoleProfile;
  unreadNotificationCount?: number;
  onMenuOpen: () => void;
  onNavigate?: (path: string) => void;
  onLogout?: () => void;
}

export function Header({ role, user, unreadNotificationCount, onMenuOpen, onNavigate, onLogout }: HeaderProps) {
  const [language, setLanguage] = useState<LanguageCode>("EN");
  const meta = ROLE_META[role];
  const person = user ?? meta.defaultProfile;
  const roleNotifications = STATIC_NOTIFICATIONS[role];
  const unreadCount = unreadNotificationCount ?? roleNotifications.length;

  return (
    <header className="sticky top-0 z-20 flex h-14 items-center gap-3 border-b border-border bg-background/90 px-4 backdrop-blur-sm sm:px-6 print:hidden">
      <button
        type="button"
        onClick={onMenuOpen}
        aria-label="Open navigation"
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
        aria-label="MDMS home"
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
            aria-label="Select language"
            className="inline-flex h-8 cursor-pointer items-center gap-1.5 rounded-full border border-border bg-card px-2.5 text-[12px] font-medium text-muted-foreground shadow-card outline-none transition-soft hover:border-border-strong hover:text-foreground focus-visible:ring-2 focus-visible:ring-ring"
          >
            <Globe className="size-3.5" strokeWidth={1.8} />
            <span>{language}</span>
            <ChevronDown className="size-3 opacity-70" strokeWidth={1.8} />
          </DropdownMenuTrigger>
          <DropdownMenuContent
            align="end"
            className="w-40 rounded-xl border-border bg-popover p-1.5 shadow-pop"
          >
            <DropdownMenuLabel className="px-2 py-1 text-[11px] font-medium text-muted-foreground">
              Language
            </DropdownMenuLabel>
            <DropdownMenuSeparator className="bg-border" />
            {LANGUAGE_OPTIONS.map((option) => (
              <DropdownMenuItem
                key={option.code}
                onSelect={() => setLanguage(option.code)}
                className="flex cursor-pointer items-center justify-between rounded-lg px-2 py-1.5 text-[13px] focus:bg-surface-hover"
              >
                <span>{option.label}</span>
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
            aria-label={`Notifications (${unreadCount} unread)`}
            className="relative grid size-8 cursor-pointer place-items-center rounded-full border border-border bg-card text-muted-foreground shadow-card outline-none transition-soft hover:border-border-strong hover:text-foreground focus-visible:ring-2 focus-visible:ring-ring"
          >
            <Bell className="size-4" strokeWidth={1.8} />
            <span
              aria-hidden="true"
              className="num absolute -right-1 -top-1 grid h-4 min-w-4 place-items-center rounded-full bg-primary px-1 text-[10px] font-semibold leading-none text-primary-foreground ring-2 ring-background"
            >
              {unreadCount}
            </span>
          </DropdownMenuTrigger>
          <DropdownMenuContent
            align="end"
            className="w-80 rounded-xl border-border bg-popover p-1.5 shadow-pop"
          >
            <DropdownMenuLabel className="flex items-center justify-between px-2 py-1.5 text-xs font-semibold">
              Notifications
              <span className="num text-[11px] font-normal text-muted-foreground">
                {unreadCount} unread
              </span>
            </DropdownMenuLabel>
            <DropdownMenuSeparator className="bg-border" />
            {roleNotifications.map((item) => (
              <DropdownMenuItem
                key={item.title}
                className="cursor-pointer items-start gap-2.5 rounded-lg px-2 py-2 focus:bg-surface-hover"
              >
                <span className={cn("mt-1.5 size-1.5 shrink-0 rounded-full", item.tone)} />
                <span className="min-w-0">
                  <span className="block text-[12.5px] font-medium text-foreground">
                    {item.title}
                  </span>
                  <span className="block text-[11.5px] text-muted-foreground">{item.meta}</span>
                </span>
              </DropdownMenuItem>
            ))}
          </DropdownMenuContent>
        </DropdownMenu>

        <DropdownMenu>
          <DropdownMenuTrigger
            aria-label="User menu"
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
              Signed in as {person.name}
            </DropdownMenuLabel>
            <DropdownMenuSeparator className="bg-border" />
            <DropdownMenuItem
              onSelect={() => onNavigate?.("/profile")}
              className="cursor-pointer gap-2 rounded-lg text-[13px] focus:bg-surface-hover"
            >
              <UserCog className="size-3.5 text-muted-foreground" strokeWidth={1.8} />
              Profile and Settings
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
              Logout
            </DropdownMenuItem>
          </DropdownMenuContent>
        </DropdownMenu>
      </div>
    </header>
  );
}
