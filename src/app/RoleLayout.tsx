import { Suspense, useEffect } from "react";
import { Outlet, useLocation, useNavigate } from "react-router-dom";
import { AppLayout } from "../shared/layout/AppLayout";
import { ROLE_META, type UserRole } from "../shared/layout/navConfig";
import { Loader } from "../shared/components/Loader";

const ACTIVE_ROLE_STORAGE_KEY = "mdms-active-role";

function isUserRole(value: string | null): value is UserRole {
  return value === "end-user" || value === "zone-admin" || value === "enterprise";
}

export function getActiveRole(): UserRole {
  if (typeof window === "undefined") return "end-user";
  try {
    const stored = window.sessionStorage.getItem(ACTIVE_ROLE_STORAGE_KEY);
    if (isUserRole(stored)) {
      return stored;
    }
  } catch {
    // Ignore storage errors in restricted environments.
  }
  return "end-user";
}

export interface RoleLayoutProps {
  role?: UserRole;
}

export function RoleLayout({ role }: RoleLayoutProps) {
  const location = useLocation();
  const navigate = useNavigate();
  const resolvedRole: UserRole = role ?? getActiveRole();

  useEffect(() => {
    if (!role) return;
    try {
      window.sessionStorage.setItem(ACTIVE_ROLE_STORAGE_KEY, role);
    } catch {
      // Ignore storage errors in restricted environments.
    }
  }, [role]);

  const handleNavigate = (path: string) => {
    navigate(path);
  };

  const handleLogout = () => {
    navigate("/login");
  };

  return (
    <AppLayout
      role={resolvedRole}
      currentPath={location.pathname}
      onNavigate={handleNavigate}
      onLogout={handleLogout}
      user={ROLE_META[resolvedRole].defaultProfile}
    >
      <Suspense
        fallback={
          <div className="flex min-h-[40vh] items-center justify-center">
            <Loader size="lg" label="Loading page..." />
          </div>
        }
      >
        <Outlet context={{ role: resolvedRole }} />
      </Suspense>
    </AppLayout>
  );
}
