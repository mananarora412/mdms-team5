import type { LucideIcon } from "lucide-react";
import { ArrowDownRight, ArrowUpRight } from "lucide-react";
import type { ReactNode } from "react";

import { cn } from "@/lib/utils";

type Delta = {
  value: string;
  direction: "up" | "down";
  /** Whether this direction is good news — drives the color. */
  positive?: boolean;
  label?: string;
};

type StatCardProps = {
  label: string;
  value: ReactNode;
  unit?: string;
  icon?: LucideIcon;
  delta?: Delta;
  meta?: ReactNode;
  caption?: ReactNode;
  visual?: ReactNode;
  footer?: ReactNode;
  tone?: "default" | "alert";
  className?: string;
  style?: React.CSSProperties;
};

export function StatCard({
  label,
  value,
  unit,
  icon: Icon,
  delta,
  meta,
  caption,
  visual,
  footer,
  tone = "default",
  className,
  style,
}: StatCardProps) {
  const DeltaIcon = delta?.direction === "down" ? ArrowDownRight : ArrowUpRight;
  return (
    <div
      style={style}
      className={cn(
        "panel group relative flex flex-col overflow-hidden p-4 transition-soft hover:border-border-strong animate-rise",
        className,
      )}
    >
      <div className="flex items-center justify-between gap-3">
        <div className="flex items-center gap-2">
          {Icon && (
            <span
              className={cn(
                "grid size-6 place-items-center rounded-md border",
                tone === "alert"
                  ? "border-destructive/20 bg-destructive-soft text-destructive"
                  : "border-border bg-surface text-muted-foreground",
              )}
            >
              <Icon className="size-3.5" strokeWidth={1.75} />
            </span>
          )}
          <span className="whitespace-nowrap text-[12.5px] font-medium text-muted-foreground">{label}</span>
        </div>
        {meta}
      </div>

      <div className="mt-4 flex items-end justify-between gap-4">
        <div className="min-w-0">
          <div className="flex items-baseline gap-1.5">
            <span className="num text-[28px] font-semibold leading-none tracking-[-0.03em] text-foreground">
              {value}
            </span>
            {unit && <span className="text-[13px] font-medium text-subtle-foreground">{unit}</span>}
          </div>
          {delta && (
            <div className="mt-2.5 flex items-center gap-1.5 text-xs">
              <span
                className={cn(
                  "num inline-flex items-center gap-0.5 font-medium",
                  delta.positive === undefined
                    ? "text-muted-foreground"
                    : delta.positive
                      ? "text-success"
                      : "text-destructive",
                )}
              >
                <DeltaIcon className="size-3.5" strokeWidth={2} />
                {delta.value}
              </span>
              {delta.label && <span className="whitespace-nowrap text-subtle-foreground">{delta.label}</span>}
            </div>
          )}
          {caption && <div className="mt-2.5 text-xs text-subtle-foreground">{caption}</div>}
        </div>
        {visual && <div className="shrink-0">{visual}</div>}
      </div>

      {footer && <div className="mt-4 border-t border-border pt-3">{footer}</div>}
    </div>
  );
}
