import type { ReactNode } from "react";

import { cn } from "@/lib/utils";

type ChartPanelProps = {
  title: string;
  description?: ReactNode;
  actions?: ReactNode;
  children: ReactNode;
  footer?: ReactNode;
  className?: string | undefined;
  bodyClassName?: string | undefined;
};

export function ChartPanel({
  title,
  description,
  actions,
  children,
  footer,
  className,
  bodyClassName,
}: ChartPanelProps) {
  return (
    <section className={cn("panel flex flex-col animate-rise", className)}>
      <header className="flex flex-wrap items-start justify-between gap-3 px-5 pt-4">
        <div className="min-w-0">
          <h2 className="text-[14px] font-semibold tracking-[-0.01em] text-foreground">{title}</h2>
          {description && (
            <p className="mt-0.5 text-[12.5px] text-muted-foreground">{description}</p>
          )}
        </div>
        {actions && <div className="flex items-center gap-2">{actions}</div>}
      </header>
      <div className={cn("flex-1 px-5 pb-5 pt-4", bodyClassName)}>{children}</div>
      {footer && <footer className="border-t border-border px-5 py-3">{footer}</footer>}
    </section>
  );
}

/** Shared Recharts tooltip surface. */
export function ChartTooltipCard({
  title,
  rows,
}: {
  title: string;
  rows: { label: string; value: string; color: string; dashed?: boolean }[];
}) {
  return (
    <div className="min-w-[168px] rounded-lg border border-border bg-popover px-3 py-2.5 text-popover-foreground shadow-pop">
      <div className="mb-2 text-[11px] font-medium text-muted-foreground">{title}</div>
      <div className="space-y-1.5">
        {rows.map((r) => (
          <div key={r.label} className="flex items-center justify-between gap-4 text-xs">
            <span className="flex items-center gap-2 text-muted-foreground">
              <span
                className={cn("h-0.5 w-3 rounded-full", r.dashed && "opacity-70")}
                style={{ background: r.color }}
              />
              {r.label}
            </span>
            <span className="num font-medium text-foreground">{r.value}</span>
          </div>
        ))}
      </div>
    </div>
  );
}
