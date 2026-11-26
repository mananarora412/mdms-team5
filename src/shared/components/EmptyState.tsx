import type { LucideIcon } from "lucide-react";
import { Inbox } from "lucide-react";
import type { ReactNode } from "react";

import { cn } from "../utils/cn";

export interface EmptyStateProps {
  title: ReactNode;
  description?: ReactNode;
  icon?: LucideIcon | ReactNode;
  action?: ReactNode;
  className?: string;
}

export function EmptyState({
  title,
  description,
  icon: Icon = Inbox,
  action,
  className,
}: EmptyStateProps) {
  const isLucideIcon = typeof Icon === "function";

  return (
    <div
      className={cn(
        "flex flex-col items-center justify-center p-8 text-center animate-rise",
        className,
      )}
    >
      <div className="mb-3.5 flex size-12 items-center justify-center rounded-xl border border-border bg-surface text-muted-foreground shadow-sm">
        {isLucideIcon ? (
          <Icon className="size-6 text-muted-foreground" strokeWidth={1.5} />
        ) : (
          (Icon as ReactNode)
        )}
      </div>
      <h3 className="text-sm font-semibold text-foreground">{title}</h3>
      {description && (
        <p className="mt-1 max-w-sm text-xs text-muted-foreground leading-relaxed">
          {description}
        </p>
      )}
      {action && <div className="mt-4">{action}</div>}
    </div>
  );
}
