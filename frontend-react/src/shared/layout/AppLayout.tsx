import { useState, type ReactNode } from "react";

import { Sheet, SheetContent, SheetTitle } from "../components/ui/sheet";
import type { HeaderNotification } from "../services/notificationsService";
import { Header } from "./Header";
import { ROLE_META, type RoleProfile, type UserRole } from "./navConfig";
import { Sidebar } from "./Sidebar";

export interface AppLayoutProps {
  role: UserRole;
  currentPath?: string;
  unreadNotificationCount?: number;
  notifications?: HeaderNotification[];
  notificationsLoading?: boolean;
  notificationsError?: string | null;
  onMarkNotificationRead?: (notificationId: number) => void | Promise<void>;
  onMarkAllNotificationsRead?: () => void | Promise<void>;
  onRefreshNotifications?: () => void;
  onNavigate?: (path: string) => void;
  onLogout?: () => void;
  user?: RoleProfile;
  children: ReactNode;
}

export function AppLayout({
  role,
  currentPath,
  unreadNotificationCount,
  notifications,
  notificationsLoading,
  notificationsError,
  onMarkNotificationRead,
  onMarkAllNotificationsRead,
  onRefreshNotifications,
  onNavigate,
  onLogout,
  user,
  children,
}: AppLayoutProps) {
  const [mobileOpen, setMobileOpen] = useState(false);
  const resolvedPath = currentPath ?? ROLE_META[role].homePath;

  return (
    <div className="min-h-screen bg-background text-foreground">
      <aside className="fixed inset-y-0 left-0 z-30 hidden w-[248px] border-r border-sidebar-border bg-sidebar lg:block print:hidden">
        <Sidebar role={role} currentPath={resolvedPath} unreadNotificationCount={unreadNotificationCount} onNavigate={onNavigate} />
      </aside>

      <Sheet open={mobileOpen} onOpenChange={setMobileOpen}>
        <SheetContent side="left" className="w-[264px] border-sidebar-border bg-sidebar p-0">
          <SheetTitle className="sr-only">Navigation</SheetTitle>
          <Sidebar
            role={role}
            currentPath={resolvedPath}
            unreadNotificationCount={unreadNotificationCount}
            onNavigate={onNavigate}
            onItemSelect={() => setMobileOpen(false)}
          />
        </SheetContent>
      </Sheet>

      <div className="lg:pl-[248px] print:pl-0">
        <Header
          role={role}
          user={user}
          unreadNotificationCount={unreadNotificationCount}
          notifications={notifications}
          notificationsLoading={notificationsLoading}
          notificationsError={notificationsError}
          onMarkNotificationRead={onMarkNotificationRead}
          onMarkAllNotificationsRead={onMarkAllNotificationsRead}
          onRefreshNotifications={onRefreshNotifications}
          onMenuOpen={() => setMobileOpen(true)}
          onNavigate={onNavigate}
          onLogout={onLogout}
        />
        <main className="mx-auto w-full max-w-[1440px] px-4 pb-12 pt-6 sm:px-6 lg:px-8 lg:pt-7 print:max-w-none print:px-0 print:py-0">
          {children}
        </main>
      </div>
    </div>
  );
}
