import { Link, useRouterState } from "@tanstack/react-router";
import {
  Bell,
  BarChart3,
  ChevronsUpDown,
  CreditCard,
  FileText,
  Gauge,
  LayoutGrid,
  LifeBuoy,
  Map,
  Menu,
  ScrollText,
  Search,
  Settings,
  ShieldAlert,
  Users,
  Zap,
  type LucideIcon,
} from "lucide-react";
import { useState, type ReactNode } from "react";
import { toast } from "sonner";

import {
  DropdownMenu,
  DropdownMenuContent,
  DropdownMenuItem,
  DropdownMenuLabel,
  DropdownMenuSeparator,
  DropdownMenuTrigger,
} from "@/components/ui/dropdown-menu";
import { Sheet, SheetContent, SheetTitle } from "@/components/ui/sheet";
import { cn } from "@/lib/utils";

import { GridOSMark } from "./Logo";
import { ThemeToggle } from "./ThemeToggle";

export type Role = "enterprise" | "consumer";

type NavItem = {
  label: string;
  icon: LucideIcon;
  to?: "/" | "/meters" | "/customer";
  badge?: string;
};

const enterpriseNav: { section: string; items: NavItem[] }[] = [
  {
    section: "Operations",
    items: [
      { label: "Dashboard", icon: LayoutGrid, to: "/" },
      { label: "Zone Management", icon: Map },
      { label: "Meter Management", icon: Gauge, to: "/meters" },
    ],
  },
  {
    section: "Administration",
    items: [
      { label: "User & Role Management", icon: Users },
      { label: "Reports & Analytics", icon: BarChart3 },
      { label: "Alerts", icon: ShieldAlert, badge: "23" },
      { label: "Audit Logs", icon: ScrollText },
      { label: "Settings", icon: Settings },
    ],
  },
];

const consumerNav: { section: string; items: NavItem[] }[] = [
  {
    section: "My account",
    items: [
      { label: "Dashboard", icon: LayoutGrid, to: "/customer" },
      { label: "Bills", icon: FileText },
      { label: "Meter Data", icon: Gauge },
      { label: "Payments", icon: CreditCard },
      { label: "Notifications", icon: Bell, badge: "2" },
    ],
  },
  {
    section: "Help",
    items: [
      { label: "Support", icon: LifeBuoy },
      { label: "Settings", icon: Settings },
    ],
  },
];

const people: Record<Role, { name: string; title: string; initials: string }> = {
  enterprise: { name: "Rohan Kamath", title: "Grid Operations Lead", initials: "RK" },
  consumer: { name: "Ananya Shetty", title: "Consumer · UDP-4471-0932", initials: "AS" },
};

function outOfScope(label: string) {
  toast(`${label}`, { description: "This screen isn't part of the design prototype." });
}

function SidebarContent({ role, onNavigate }: { role: Role; onNavigate?: () => void }) {
  const pathname = useRouterState({ select: (s) => s.location.pathname });
  const nav = role === "enterprise" ? enterpriseNav : consumerNav;

  return (
    <div className="flex h-full flex-col">
      <div className="flex h-14 items-center gap-2.5 px-4">
        <GridOSMark />
        <div className="leading-tight">
          <div className="text-[14.5px] font-semibold tracking-[-0.02em] text-sidebar-accent-foreground">
            GridOS
          </div>
          <div className="text-[11px] text-sidebar-muted">
            {role === "enterprise" ? "MDMS · Enterprise" : "Customer Portal"}
          </div>
        </div>
      </div>

      <div className="px-3 pb-2 pt-1">
        <button
          type="button"
          onClick={() => outOfScope("Switch utility")}
          className="flex w-full cursor-pointer items-center gap-2.5 rounded-lg border border-sidebar-border bg-sidebar-accent/50 px-2.5 py-2 text-left transition-soft hover:bg-sidebar-accent"
        >
          <span className="grid size-6 place-items-center rounded-md bg-primary-soft text-primary">
            <Zap className="size-3.5" strokeWidth={2} />
          </span>
          <span className="min-w-0 flex-1">
            <span className="block truncate text-[12.5px] font-medium text-sidebar-accent-foreground">
              Karavali Power Co.
            </span>
            <span className="block truncate text-[11px] text-sidebar-muted">
              Dakshina Kannada Circle
            </span>
          </span>
          <ChevronsUpDown className="size-3.5 text-sidebar-muted" />
        </button>
      </div>

      <nav className="flex-1 space-y-5 overflow-y-auto px-3 py-3">
        {nav.map((group) => (
          <div key={group.section}>
            <div className="px-2.5 pb-1.5 text-[10.5px] font-medium uppercase tracking-[0.08em] text-sidebar-muted">
              {group.section}
            </div>
            <ul className="space-y-0.5">
              {group.items.map((item) => {
                const active = item.to !== undefined && pathname === item.to;
                const inner = (
                  <>
                    <span
                      aria-hidden
                      className={cn(
                        "absolute left-0 top-1/2 h-4 w-[2px] -translate-y-1/2 rounded-full bg-sidebar-primary transition-soft",
                        active ? "opacity-100" : "opacity-0",
                      )}
                    />
                    <item.icon
                      className={cn(
                        "size-[15px] shrink-0 transition-soft",
                        active ? "text-sidebar-primary" : "text-sidebar-muted group-hover:text-sidebar-foreground",
                      )}
                      strokeWidth={1.8}
                    />
                    <span className="flex-1 truncate">{item.label}</span>
                    {item.badge && (
                      <span
                        className={cn(
                          "num rounded-full px-1.5 py-px text-[10.5px] font-medium",
                          active
                            ? "bg-sidebar-primary text-sidebar-primary-foreground"
                            : "bg-destructive-soft text-destructive",
                        )}
                      >
                        {item.badge}
                      </span>
                    )}
                  </>
                );
                const cls = cn(
                  "group relative flex h-8 w-full cursor-pointer items-center gap-2.5 rounded-lg px-2.5 text-left text-[13px] font-medium transition-soft",
                  active
                    ? "bg-sidebar-accent text-sidebar-accent-foreground"
                    : "text-sidebar-foreground/85 hover:bg-sidebar-accent/60 hover:text-sidebar-accent-foreground",
                );
                return (
                  <li key={item.label}>
                    {item.to ? (
                      <Link to={item.to} className={cls} onClick={onNavigate}>
                        {inner}
                      </Link>
                    ) : (
                      <button type="button" className={cls} onClick={() => outOfScope(item.label)}>
                        {inner}
                      </button>
                    )}
                  </li>
                );
              })}
            </ul>
          </div>
        ))}
      </nav>

      <div className="p-3">
        <div className="rounded-lg border border-sidebar-border bg-sidebar-accent/40 p-3">
          <div className="flex items-center gap-2 text-[12px] font-medium text-sidebar-accent-foreground">
            <span className="relative flex size-2">
              <span className="absolute inset-0 animate-pulse-dot rounded-full bg-success" />
            </span>
            {role === "enterprise" ? "Head-end systems nominal" : "Meter connected"}
          </div>
          <div className="num mt-1 text-[11px] text-sidebar-muted">
            {role === "enterprise" ? "HES sync 2 min ago · 99.1% reads" : "Last sync 15:32 IST"}
          </div>
        </div>
      </div>
    </div>
  );
}

function RoleSwitch({ role }: { role: Role }) {
  const opts: { role: Role; label: string; to: "/" | "/customer" }[] = [
    { role: "enterprise", label: "Enterprise", to: "/" },
    { role: "consumer", label: "Consumer", to: "/customer" },
  ];
  return (
    <div
      className="hidden items-center gap-0.5 rounded-full border border-border bg-muted p-0.5 sm:inline-flex"
      aria-label="Demo role"
    >
      {opts.map((o) => {
        const active = o.role === role;
        return (
          <Link
            key={o.role}
            to={o.to}
            aria-current={active ? "page" : undefined}
            className={cn(
              "flex h-7 items-center rounded-full px-3 text-xs font-medium transition-soft",
              active
                ? "bg-card text-foreground shadow-card ring-1 ring-border"
                : "text-muted-foreground hover:text-foreground",
            )}
          >
            {o.label}
          </Link>
        );
      })}
    </div>
  );
}

const notifications: Record<Role, { title: string; meta: string; tone: string }[]> = {
  enterprise: [
    { title: "Transformer overload at DT-MNG-114", meta: "Mangalore · 12 min ago", tone: "bg-destructive" },
    { title: "Tamper event on GX-SUR-08841", meta: "Surathkal · 26 min ago", tone: "bg-destructive" },
    { title: "Monthly billing determinants ready", meta: "All zones · 1 h ago", tone: "bg-success" },
  ],
  consumer: [
    { title: "November bill estimate is ₹2,486", meta: "Billing · today", tone: "bg-primary" },
    { title: "Planned outage, 24 Nov 10:00–13:00", meta: "Manipal S/D-2 · yesterday", tone: "bg-warning" },
  ],
};

function Header({ role, onMenu }: { role: Role; onMenu: () => void }) {
  const person = people[role];
  return (
    <header className="sticky top-0 z-20 flex h-14 items-center gap-3 border-b border-border bg-background/90 px-4 backdrop-blur-sm sm:px-6">
      <button
        type="button"
        onClick={onMenu}
        aria-label="Open navigation"
        className="grid size-8 cursor-pointer place-items-center rounded-full text-muted-foreground transition-soft hover:bg-surface-hover hover:text-foreground lg:hidden"
      >
        <Menu className="size-4" />
      </button>
      <Link to={role === "enterprise" ? "/" : "/customer"} className="flex items-center gap-2 lg:hidden" aria-label="GridOS home">
        <GridOSMark className="size-6" />
        <span className="hidden text-[14px] font-semibold tracking-[-0.02em] text-foreground min-[420px]:inline">GridOS</span>
      </Link>

      <label className="group relative hidden h-8 w-full max-w-[340px] items-center md:flex">
        <Search className="pointer-events-none absolute left-3 size-3.5 text-subtle-foreground" />
        <input
          type="search"
          placeholder={role === "enterprise" ? "Search meters, consumers, feeders…" : "Search bills, readings…"}
          className="h-full w-full rounded-full border border-border bg-card pl-8 pr-12 text-[13px] text-foreground shadow-card outline-none transition-soft placeholder:text-subtle-foreground hover:border-border-strong focus:border-primary/50 focus:ring-2 focus:ring-ring"
        />
        <kbd className="num pointer-events-none absolute right-2 rounded-md border border-border bg-muted px-1.5 py-0.5 font-sans text-[10.5px] text-muted-foreground">
          ⌘K
        </kbd>
      </label>

      <div className="ml-auto flex items-center gap-2">
        <RoleSwitch role={role} />
        <ThemeToggle />

        <DropdownMenu>
          <DropdownMenuTrigger
            aria-label="Notifications"
            className="relative grid size-8 cursor-pointer place-items-center rounded-full border border-border bg-card text-muted-foreground shadow-card outline-none transition-soft hover:border-border-strong hover:text-foreground focus-visible:ring-2 focus-visible:ring-ring"
          >
            <Bell className="size-4" strokeWidth={1.8} />
            <span className="absolute right-[7px] top-[7px] size-1.5 rounded-full bg-primary ring-2 ring-card" />
          </DropdownMenuTrigger>
          <DropdownMenuContent align="end" className="w-80 rounded-xl border-border bg-popover p-1.5 shadow-pop">
            <DropdownMenuLabel className="flex items-center justify-between px-2 py-1.5 text-xs font-semibold">
              Notifications
              <span className="num text-[11px] font-normal text-muted-foreground">
                {notifications[role].length} new
              </span>
            </DropdownMenuLabel>
            <DropdownMenuSeparator className="bg-border" />
            {notifications[role].map((n) => (
              <DropdownMenuItem key={n.title} className="cursor-pointer items-start gap-2.5 rounded-lg px-2 py-2 focus:bg-surface-hover">
                <span className={cn("mt-1.5 size-1.5 shrink-0 rounded-full", n.tone)} />
                <span className="min-w-0">
                  <span className="block text-[12.5px] font-medium text-foreground">{n.title}</span>
                  <span className="block text-[11.5px] text-muted-foreground">{n.meta}</span>
                </span>
              </DropdownMenuItem>
            ))}
          </DropdownMenuContent>
        </DropdownMenu>

        <DropdownMenu>
          <DropdownMenuTrigger className="flex cursor-pointer items-center gap-2.5 rounded-full py-0.5 pl-0.5 pr-0.5 outline-none transition-soft hover:bg-surface-hover focus-visible:ring-2 focus-visible:ring-ring md:pr-2.5">
            <span className="grid size-7 place-items-center rounded-full bg-secondary text-[11px] font-semibold text-secondary-foreground ring-1 ring-border">
              {person.initials}
            </span>
            <span className="hidden text-left leading-tight md:block">
              <span className="block text-[12.5px] font-medium text-foreground">{person.name}</span>
              <span className="block text-[11px] text-muted-foreground">{person.title}</span>
            </span>
          </DropdownMenuTrigger>
          <DropdownMenuContent align="end" className="w-56 rounded-xl border-border bg-popover p-1.5 shadow-pop">
            <DropdownMenuLabel className="px-2 text-xs font-normal text-muted-foreground">
              Signed in as {person.name}
            </DropdownMenuLabel>
            <DropdownMenuSeparator className="bg-border" />
            <DropdownMenuItem asChild className="cursor-pointer rounded-lg text-[13px] focus:bg-surface-hover sm:hidden">
              <Link to={role === "enterprise" ? "/customer" : "/"}>
                Switch to {role === "enterprise" ? "Consumer" : "Enterprise"} view
              </Link>
            </DropdownMenuItem>
            <DropdownMenuItem onClick={() => outOfScope("Profile")} className="cursor-pointer rounded-lg text-[13px] focus:bg-surface-hover">
              Profile
            </DropdownMenuItem>
            <DropdownMenuItem onClick={() => outOfScope("Preferences")} className="cursor-pointer rounded-lg text-[13px] focus:bg-surface-hover">
              Preferences
            </DropdownMenuItem>
            <DropdownMenuSeparator className="bg-border" />
            <DropdownMenuItem onClick={() => outOfScope("Sign out")} className="cursor-pointer rounded-lg text-[13px] focus:bg-surface-hover">
              Sign out
            </DropdownMenuItem>
          </DropdownMenuContent>
        </DropdownMenu>
      </div>
    </header>
  );
}

export function AppShell({ role, children }: { role: Role; children: ReactNode }) {
  const [open, setOpen] = useState(false);
  return (
    <div className="min-h-screen bg-background">
      <aside className="fixed inset-y-0 left-0 z-30 hidden w-[248px] border-r border-sidebar-border bg-sidebar lg:block">
        <SidebarContent role={role} />
      </aside>

      <Sheet open={open} onOpenChange={setOpen}>
        <SheetContent side="left" className="w-[264px] border-sidebar-border bg-sidebar p-0">
          <SheetTitle className="sr-only">Navigation</SheetTitle>
          <SidebarContent role={role} onNavigate={() => setOpen(false)} />
        </SheetContent>
      </Sheet>

      <div className="lg:pl-[248px]">
        <Header role={role} onMenu={() => setOpen(true)} />
        <main className="mx-auto w-full max-w-[1440px] px-4 pb-12 pt-6 sm:px-6 lg:px-8 lg:pt-7">
          {children}
        </main>
      </div>
    </div>
  );
}

/** Consistent page heading used on every screen. */
export function PageHeader({
  eyebrow,
  title,
  description,
  actions,
}: {
  eyebrow?: ReactNode;
  title: ReactNode;
  description?: ReactNode;
  actions?: ReactNode;
}) {
  return (
    <div className="mb-6 flex flex-wrap items-end justify-between gap-4 animate-rise">
      <div className="min-w-0">
        {eyebrow && <div className="eyebrow mb-2">{eyebrow}</div>}
        <h1 className="text-[26px] font-semibold leading-tight tracking-[-0.035em] text-foreground sm:text-[28px]">
          {title}
        </h1>
        {description && (
          <p className="mt-1.5 max-w-2xl text-[13.5px] text-muted-foreground">{description}</p>
        )}
      </div>
      {actions && <div className="flex flex-wrap items-center gap-2">{actions}</div>}
    </div>
  );
}
