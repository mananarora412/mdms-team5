import { AlertTriangle, LogOut, RefreshCw } from "lucide-react";
import { useTranslation } from "react-i18next";
import { Navigate, Outlet, useLocation } from "react-router-dom";
import { ROUTES } from "../../../app/routePaths";
import { Loader } from "../../../shared/components/Loader";
import { Button } from "../../../shared/components/ui/button";
import { BrandMark } from "../../../shared/layout/BrandMark";
import type { MdmsRole } from "../../../shared/types/api";
import { useAuth } from "../context/useAuth";
import { getRoleHomePath, isSafeInternalPath } from "../services/authService";

function SessionLoadingScreen() {
  const { t } = useTranslation();
  return (
    <div className="flex min-h-screen flex-col items-center justify-center gap-3 bg-background px-4">
      <Loader size="lg" label={t("auth.verifyingSession")} />
    </div>
  );
}

function SessionVerificationErrorScreen({
  message,
  onRetry,
  onSignOut,
}: {
  message: string;
  onRetry: () => void;
  onSignOut: () => void;
}) {
  const { t } = useTranslation();
  return (
    <div className="flex min-h-screen flex-col items-center justify-center bg-background px-4 py-12">
      <div className="w-full max-w-[420px] space-y-5 text-center">
        <div className="flex items-center justify-center gap-2">
          <BrandMark className="size-7" />
          <span className="text-lg font-semibold tracking-[-0.025em] text-foreground">MDMS</span>
        </div>
        <div className="panel space-y-4 p-6">
          <div className="mx-auto flex size-11 items-center justify-center rounded-xl border border-warning/30 bg-warning-soft text-warning">
            <AlertTriangle className="size-5" />
          </div>
          <div className="space-y-1.5">
            <h1 className="text-lg font-semibold text-foreground">{t("auth.unableToVerifySession")}</h1>
            <p className="text-[13px] text-muted-foreground">{message}</p>
          </div>
          <div className="flex flex-wrap items-center justify-center gap-2.5 pt-1">
            <Button size="sm" onClick={onRetry} className="gap-1.5">
              <RefreshCw className="size-3.5" />
              {t("common.retry")}
            </Button>
            <Button variant="outline" size="sm" onClick={onSignOut} className="gap-1.5">
              <LogOut className="size-3.5" />
              {t("auth.signOut")}
            </Button>
          </div>
        </div>
      </div>
    </div>
  );
}

export interface RequireAuthProps {
  allowedRoles?: readonly MdmsRole[];
}

export function RequireAuth({ allowedRoles }: RequireAuthProps) {
  const location = useLocation();
  const { user, isAuthenticated, isInitializing, sessionError, refreshSession, logout } = useAuth();

  if (isInitializing) {
    return <SessionLoadingScreen />;
  }

  if (sessionError && !isAuthenticated) {
    return (
      <SessionVerificationErrorScreen
        message={sessionError}
        onRetry={() => {
          void refreshSession();
        }}
        onSignOut={() => {
          void logout();
        }}
      />
    );
  }

  if (!isAuthenticated || !user) {
    const candidatePath = `${location.pathname}${location.search}${location.hash}`;
    const from = isSafeInternalPath(candidatePath) ? candidatePath : undefined;
    return <Navigate to={ROUTES.LOGIN} replace state={from ? { from } : undefined} />;
  }

  if (allowedRoles && !allowedRoles.includes(user.role)) {
    return <Navigate to={ROUTES.ACCESS_DENIED} replace />;
  }

  return <Outlet />;
}

export function PublicOnlyRoute() {
  const location = useLocation();
  const { user, isAuthenticated, isInitializing } = useAuth();

  if (isInitializing) {
    return <SessionLoadingScreen />;
  }

  if (isAuthenticated && user) {
    const state = location.state as { from?: string } | null;
    const target = isSafeInternalPath(state?.from) ? state.from : getRoleHomePath(user.role);
    return <Navigate to={target} replace />;
  }

  return <Outlet />;
}
