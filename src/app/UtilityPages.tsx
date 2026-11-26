import { AlertCircle, ArrowLeft, Home, Wrench } from "lucide-react";
import { Link } from "react-router-dom";
import { Button } from "../shared/components/ui/button";

export function NotFoundPage() {
  return (
    <div className="flex min-h-[75vh] flex-col items-center justify-center px-4 py-16 text-center animate-rise">
      <div className="mb-4 flex size-14 items-center justify-center rounded-2xl border border-border bg-card text-muted-foreground shadow-card">
        <span className="num text-xl font-bold">404</span>
      </div>
      <h1 className="text-2xl font-bold tracking-tight text-foreground">Page Not Found</h1>
      <p className="mt-2 max-w-sm text-xs text-muted-foreground">
        The requested URL was not found on this server. Check the address or return to the login screen.
      </p>
      <div className="mt-6">
        <Button size="sm" asChild className="gap-2">
          <Link to="/login">
            <Home className="size-3.5" />
            Back to Home
          </Link>
        </Button>
      </div>
    </div>
  );
}

export function MaintenancePage() {
  return (
    <div className="flex min-h-[75vh] flex-col items-center justify-center px-4 py-16 text-center animate-rise">
      <div className="mb-4 flex size-14 items-center justify-center rounded-2xl border border-warning/30 bg-warning/10 text-warning shadow-card">
        <Wrench className="size-7" />
      </div>
      <span className="eyebrow text-warning">System Notice</span>
      <h1 className="mt-1 text-2xl font-bold tracking-tight text-foreground">Under Scheduled Maintenance</h1>
      <p className="mt-2 max-w-md text-xs text-muted-foreground leading-relaxed">
        The Meter Data Management System is currently undergoing routine maintenance.
        Service will resume shortly. We apologize for any inconvenience.
      </p>
      <div className="mt-6 flex gap-3">
        <Button size="sm" variant="outline" asChild className="gap-2">
          <Link to="/login">
            <ArrowLeft className="size-3.5" />
            Go to Login
          </Link>
        </Button>
      </div>
    </div>
  );
}

export function AccessDeniedPage() {
  return (
    <div className="flex min-h-[75vh] flex-col items-center justify-center px-4 py-16 text-center animate-rise">
      <div className="mb-4 flex size-14 items-center justify-center rounded-2xl border border-destructive/20 bg-destructive/10 text-destructive shadow-card">
        <AlertCircle className="size-7" />
      </div>
      <span className="eyebrow text-destructive">403 Forbidden</span>
      <h1 className="mt-1 text-2xl font-bold tracking-tight text-foreground">Access Denied</h1>
      <p className="mt-2 max-w-md text-xs text-muted-foreground leading-relaxed">
        You do not have permission to view this resource. Contact your zone administrator
        or enterprise coordinator if you require access.
      </p>
      <div className="mt-6">
        <Button size="sm" asChild className="gap-2">
          <Link to="/login">
            <Home className="size-3.5" />
            Return to Safety
          </Link>
        </Button>
      </div>
    </div>
  );
}
