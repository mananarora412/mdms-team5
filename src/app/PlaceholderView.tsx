import { Link } from "react-router-dom";
import { PageHeader } from "../shared/components/PageHeader";
import { Button } from "../shared/components/ui/button";
import { ROUTES } from "./routePaths";

export interface PlaceholderViewProps {
  title: string;
  subtitle?: string;
  rolePrefix?: string;
}

export function PlaceholderView({
  title,
  subtitle = "This screen is scheduled for implementation in Phase 1.",
}: PlaceholderViewProps) {
  return (
    <div className="space-y-6">
      <PageHeader
        eyebrow="Phase 1 Foundation"
        title={title}
        subtitle={subtitle}
      />
      <div className="rounded-xl border border-dashed border-border bg-card/60 p-8 text-center sm:p-12">
        <h3 className="text-base font-semibold text-foreground">Under Development</h3>
        <p className="mt-1.5 text-xs text-muted-foreground max-w-md mx-auto">
          The layout, route binding, navigation highlighting, and shared shell have been verified.
          The dedicated functional screen content will be connected next.
        </p>
      </div>
    </div>
  );
}

export function LoginPlaceholderView() {
  return (
    <div className="flex min-h-[85vh] flex-col items-center justify-center px-4 py-12">
      <div className="w-full max-w-md rounded-2xl border border-border bg-card p-6 shadow-card sm:p-8">
        <div className="text-center">
          <span className="eyebrow">MDMS Authentication</span>
          <h1 className="mt-2 text-2xl font-bold tracking-tight text-foreground">Welcome to MDMS</h1>
          <p className="mt-2 text-xs text-muted-foreground">
            Sign in is screen-only for Phase 1. Use the temporary role switcher below to jump straight to any portal.
          </p>
        </div>

        <div className="mt-6 border-t border-border pt-6">
          <span className="block text-center text-xs font-medium text-foreground">
            Select Role (Phase 1 Switcher)
          </span>
          <div className="mt-3 grid gap-2.5">
            <Button asChild variant="outline" className="w-full justify-between">
              <Link to={ROUTES.USER.DASHBOARD}>
                <span>End-user Portal</span>
                <span className="text-xs text-muted-foreground">→</span>
              </Link>
            </Button>
            <Button asChild variant="outline" className="w-full justify-between">
              <Link to={ROUTES.ZONE.DASHBOARD}>
                <span>Zone Admin Portal</span>
                <span className="text-xs text-muted-foreground">→</span>
              </Link>
            </Button>
            <Button asChild variant="outline" className="w-full justify-between">
              <Link to={ROUTES.ENTERPRISE.DASHBOARD}>
                <span>Enterprise Portal</span>
                <span className="text-xs text-muted-foreground">→</span>
              </Link>
            </Button>
          </div>
        </div>

        <div className="mt-6 flex items-center justify-between border-t border-border pt-4 text-xs">
          <Link
            to={ROUTES.FORGOT_PASSWORD}
            className="text-primary hover:underline transition-soft"
          >
            Forgot Password?
          </Link>
          <Link
            to="/reset-password/sample-token"
            className="text-muted-foreground hover:underline transition-soft"
          >
            Reset Password Flow
          </Link>
        </div>
      </div>
    </div>
  );
}
