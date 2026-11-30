import { AlertTriangle, Home, RefreshCw } from "lucide-react";
import { isRouteErrorResponse, Link, useRouteError } from "react-router-dom";
import { Button } from "../shared/components/ui/button";
import { ROUTES } from "./routePaths";
import { AccessDeniedPage, NotFoundPage, UtilityPageShell } from "./UtilityPages";

export function RouteErrorElement() {
  const error = useRouteError();

  if (isRouteErrorResponse(error)) {
    if (error.status === 404) {
      return <NotFoundPage />;
    }
    if (error.status === 403) {
      return <AccessDeniedPage />;
    }
  }

  return (
    <UtilityPageShell
      icon={<AlertTriangle className="size-6" />}
      iconTone="destructive"
      eyebrow="Error 500"
      eyebrowClassName="text-destructive"
      title="Something went wrong"
      description="An unexpected error occurred while loading this page. Please try reloading or return to login."
      actions={
        <>
          <Button
            variant="outline"
            size="sm"
            onClick={() => window.location.reload()}
            className="gap-1.5"
          >
            <RefreshCw className="size-3.5" />
            Reload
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
