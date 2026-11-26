import { AlertTriangle, Home, RefreshCw } from "lucide-react";
import { isRouteErrorResponse, useRouteError, Link } from "react-router-dom";
import { Button } from "../shared/components/ui/button";

export function RouteErrorElement() {
  const error = useRouteError();

  let title = "500 — Application Error";
  let message = "An unexpected error occurred while rendering this page.";

  if (isRouteErrorResponse(error)) {
    if (error.status === 404) {
      title = "404 — Page Not Found";
      message = "The page you are looking for does not exist or has been moved.";
    } else {
      title = `${error.status} — ${error.statusText || "Application Error"}`;
      message = typeof error.data === "string" ? error.data : error.statusText || message;
    }
  } else if (error instanceof Error) {
    message = error.message;
  }

  return (
    <div className="flex min-h-[80vh] flex-col items-center justify-center px-4 py-16 text-center animate-rise">
      <div className="mb-4 flex size-14 items-center justify-center rounded-2xl border border-destructive/20 bg-destructive/10 text-destructive shadow-sm">
        <AlertTriangle className="size-7" />
      </div>
      <h1 className="text-xl font-bold tracking-tight text-foreground sm:text-2xl">{title}</h1>
      <p className="mt-2 max-w-md text-sm text-muted-foreground">{message}</p>
      <div className="mt-6 flex flex-wrap items-center justify-center gap-3">
        <Button
          variant="outline"
          size="sm"
          onClick={() => window.location.reload()}
          className="gap-2"
        >
          <RefreshCw className="size-3.5" />
          Reload
        </Button>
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
