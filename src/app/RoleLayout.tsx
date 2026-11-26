import { Suspense } from "react";
import { Outlet, useLocation, useNavigate } from "react-router-dom";
import { AppLayout } from "../shared/layout/AppLayout";
import { ROLE_META, type UserRole } from "../shared/layout/navConfig";
import { Loader } from "../shared/components/Loader";

export interface RoleLayoutProps {
  role: UserRole;
}

export function RoleLayout({ role }: RoleLayoutProps) {
  const location = useLocation();
  const navigate = useNavigate();

  const handleNavigate = (path: string) => {
    navigate(path);
  };

  const handleLogout = () => {
    navigate("/login");
  };

  return (
    <AppLayout
      role={role}
      currentPath={location.pathname}
      onNavigate={handleNavigate}
      onLogout={handleLogout}
      user={ROLE_META[role].defaultProfile}
    >
      <Suspense
        fallback={
          <div className="flex min-h-[40vh] items-center justify-center">
            <Loader size="lg" label="Loading page..." />
          </div>
        }
      >
        <Outlet />
      </Suspense>
    </AppLayout>
  );
}
