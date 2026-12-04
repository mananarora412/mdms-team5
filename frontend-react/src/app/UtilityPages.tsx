import type { ReactNode } from "react";
import { AlertCircle, ArrowLeft, Home, RefreshCw, ShieldAlert, Wrench } from "lucide-react";
import { Link, useNavigate } from "react-router-dom";
import { Button } from "../shared/components/ui/button";
import { BrandMark } from "../shared/layout/BrandMark";
import { ThemeToggle } from "../shared/theme";
import { cn } from "../shared/utils/cn";
import { ROUTES } from "./routePaths";
import { useAuth } from "../features/auth/context/useAuth";
import { getRoleHomePath } from "../features/auth/services/authService";

export interface UtilityPageShellProps {
  icon: ReactNode;
  iconTone?: "neutral" | "warning" | "destructive";
  eyebrow: string;
  eyebrowClassName?: string;
  title: string;
  description: string;
  actions?: ReactNode;
}

const ICON_TONE_CLASSES: Record<NonNullable<UtilityPageShellProps["iconTone"]>, string> = {
  neutral: "border-border bg-muted/60 text-muted-foreground",
  warning: "border-warning/30 bg-warning-soft text-warning",
  destructive: "border-destructive/25 bg-destructive-soft text-destructive",
};

export function UtilityPageShell({
  icon,
  iconTone = "neutral",
  eyebrow,
  eyebrowClassName,
  title,
  description,
  actions,
}: UtilityPageShellProps) {
  return (
    <div className="relative flex min-h-screen flex-col items-center justify-center bg-background px-4 py-12 sm:px-6">
      <div className="fixed right-4 top-4 z-10 sm:right-6 sm:top-6">
        <ThemeToggle />
      </div>

      <main className="w-full max-w-[440px] space-y-6 animate-rise">
        <div className="flex items-center justify-center gap-2.5">
          <BrandMark className="size-7" />
          <span className="text-lg font-semibold tracking-[-0.025em] text-foreground">MDMS</span>
        </div>

        <section className="rounded-2xl border border-border bg-card p-6 text-center shadow-card sm:p-8">
          <div
            className={cn(
              "mx-auto mb-5 flex size-13 items-center justify-center rounded-2xl border",
              ICON_TONE_CLASSES[iconTone],
            )}
          >
            {icon}
          </div>

          <span className={cn("eyebrow block", eyebrowClassName)}>{eyebrow}</span>
          <h1 className="mt-2 text-2xl font-semibold tracking-[-0.03em] text-foreground">{title}</h1>
          <p className="mx-auto mt-2 max-w-sm text-[13.5px] leading-relaxed text-muted-foreground">
            {description}
          </p>

          {actions ? (
            <div className="mt-6 flex flex-wrap items-center justify-center gap-2.5">{actions}</div>
          ) : null}
        </section>
      </main>
    </div>
  );
}

export function NotFoundPage() {
  const navigate = useNavigate();
  const { user } = useAuth();
  const homePath = user ? getRoleHomePath(user.role) : ROUTES.LOGIN;
  const homeLabel = user ? "Go to Dashboard" : "Back to Login";

  return (
    <UtilityPageShell
      icon={<AlertCircle className="size-6" />}
      eyebrow="Error 404"
      title="Page not found"
      description="The page you are looking for doesn't exist or may have been moved."
      actions={
        <>
          <Button variant="outline" size="sm" onClick={() => navigate(-1)} className="gap-1.5">
            <ArrowLeft className="size-3.5" />
            Go Back
          </Button>
          <Button size="sm" asChild className="gap-1.5">
            <Link to={homePath}>
              <Home className="size-3.5" />
              {homeLabel}
            </Link>
          </Button>
        </>
      }
    />
  );
}

export function MaintenancePage() {
  return (
    <UtilityPageShell
      icon={<Wrench className="size-6" />}
      iconTone="warning"
      eyebrow="System Notice"
      eyebrowClassName="text-warning"
      title="Scheduled maintenance"
      description="MDMS is currently undergoing routine maintenance and will be back online shortly. Thank you for your patience."
      actions={
        <>
          <Button
            variant="outline"
            size="sm"
            onClick={() => window.location.reload()}
            className="gap-1.5"
          >
            <RefreshCw className="size-3.5" />
            Refresh
          </Button>
          <Button size="sm" asChild className="gap-1.5">
            <Link to={ROUTES.LOGIN}>
              <Home className="size-3.5" />
              Back to Login
            </Link>
          </Button>
        </>
      }
    />
  );
}

export function AccessDeniedPage() {
  const navigate = useNavigate();
  const { user } = useAuth();
  const homePath = user ? getRoleHomePath(user.role) : ROUTES.LOGIN;
  const homeLabel = user ? "Go to Dashboard" : "Back to Login";

  return (
    <UtilityPageShell
      icon={<ShieldAlert className="size-6" />}
      iconTone="destructive"
      eyebrow="Error 403"
      eyebrowClassName="text-destructive"
      title="Access denied"
      description="You do not have permission to view this page. Contact your administrator if you need access."
      actions={
        <>
          <Button variant="outline" size="sm" onClick={() => navigate(-1)} className="gap-1.5">
            <ArrowLeft className="size-3.5" />
            Go Back
          </Button>
          <Button size="sm" asChild className="gap-1.5">
            <Link to={homePath}>
              <Home className="size-3.5" />
              {homeLabel}
            </Link>
          </Button>
        </>
      }
    />
  );
}
