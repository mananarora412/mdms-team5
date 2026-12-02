import { cva, type VariantProps } from "class-variance-authority";
import type { ReactNode } from "react";

import { cn } from "@/lib/utils";
import type { MeterStatus, Severity } from "@/lib/mock-data";

const badgeVariants = cva(
  "inline-flex shrink-0 items-center gap-1.5 whitespace-nowrap rounded-full font-medium leading-none ring-1 ring-inset transition-soft",
  {
    variants: {
      tone: {
        success: "bg-success-soft text-success ring-success/20",
        warning: "bg-warning-soft text-warning ring-warning/25",
        danger: "bg-destructive-soft text-destructive ring-destructive/20",
        info: "bg-info-soft text-info ring-info/20",
        neutral: "bg-neutral-soft text-muted-foreground ring-border",
        primary: "bg-primary-soft text-primary ring-primary/20",
      },
      size: {
        sm: "h-5 px-2 text-[11px]",
        md: "h-6 px-2.5 text-xs",
      },
    },
    defaultVariants: { tone: "neutral", size: "sm" },
  },
);

export type BadgeTone = NonNullable<VariantProps<typeof badgeVariants>["tone"]>;

type StatusBadgeProps = VariantProps<typeof badgeVariants> & {
  children: ReactNode;
  dot?: boolean;
  pulse?: boolean;
  className?: string;
};

export function StatusBadge({ tone, size, dot = true, pulse, children, className }: StatusBadgeProps) {
  return (
    <span className={cn(badgeVariants({ tone, size }), className)}>
      {dot && (
        <span
          aria-hidden
          className={cn("size-1.5 rounded-full bg-current", pulse && "animate-pulse-dot")}
        />
      )}
      {children}
    </span>
  );
}

const severityTone: Record<Severity, BadgeTone> = {
  critical: "danger",
  high: "warning",
  medium: "info",
  low: "neutral",
};

export function SeverityBadge({ severity }: { severity: Severity }) {
  return (
    <StatusBadge tone={severityTone[severity]} pulse={severity === "critical"}>
      <span className="capitalize">{severity}</span>
    </StatusBadge>
  );
}

const meterTone: Record<MeterStatus, BadgeTone> = {
  online: "success",
  offline: "neutral",
  tamper: "danger",
  maintenance: "warning",
};

export function MeterStatusBadge({ status }: { status: MeterStatus }) {
  return (
    <StatusBadge tone={meterTone[status]}>
      <span className="capitalize">{status}</span>
    </StatusBadge>
  );
}
