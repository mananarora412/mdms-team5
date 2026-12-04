import { Suspense } from "react";
import { Outlet, useLocation, useNavigate } from "react-router-dom";
import { useAuth } from "../features/auth/context/useAuth";
import { Loader } from "../shared/components/Loader";
import { AppLayout } from "../shared/layout/AppLayout";
import type { RoleProfile, UserRole } from "../shared/layout/navConfig";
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
