import { cva, type VariantProps } from "class-variance-authority";
import type { ReactNode } from "react";
import { useTranslation } from "react-i18next";

import { cn } from "../utils/cn";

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

export type MDMSStatus =
  | "Active"
  | "active"
  | "Deactivated"
  | "deactivated"
  | "Pending"
  | "pending"
  | "Paid"
  | "paid"
  | "Overdue"
  | "overdue"
  | "Critical"
  | "critical"
  | "High"
  | "high"
  | "Medium"
  | "medium"
  | "Low"
  | "low"
  | "Warning"
  | "warning"
  | "Online"
  | "online"
  | "Offline"
  | "offline"
  | "Succeeded"
  | "Created"
  | "PendingVerification"
  | "CapturedUnapplied"
  | "Failed"
  | "Cancelled"
  | "Expired";

const statusToneMap: Record<string, { tone: BadgeTone; pulse?: boolean }> = {
  active: { tone: "success" },
  online: { tone: "success" },
  paid: { tone: "success" },
  pending: { tone: "warning" },
  warning: { tone: "warning" },
  high: { tone: "warning" },
  medium: { tone: "info" },
  low: { tone: "neutral" },
  overdue: { tone: "danger" },
  critical: { tone: "danger", pulse: true },
  tamper: { tone: "danger", pulse: true },
  deactivated: { tone: "neutral" },
  offline: { tone: "neutral" },
  maintenance: { tone: "warning" },
  succeeded: { tone: "success" },
  created: { tone: "info" },
  pendingverification: { tone: "warning" },
  capturedunapplied: { tone: "warning", pulse: true },
  failed: { tone: "danger" },
  cancelled: { tone: "neutral" },
  expired: { tone: "neutral" },
};

export interface StatusBadgeProps extends VariantProps<typeof badgeVariants> {
  status?: MDMSStatus | string;
  children?: ReactNode;
  dot?: boolean;
  pulse?: boolean;
  className?: string;
}

export function StatusBadge({
  status,
  tone,
  size,
  dot = true,
  pulse,
  children,
  className,
}: StatusBadgeProps) {
  const { t } = useTranslation();
  const normalizedStatus = status?.toLowerCase();
  const mapped = normalizedStatus ? statusToneMap[normalizedStatus] : undefined;
  const resolvedTone = tone ?? mapped?.tone ?? "neutral";
  const resolvedPulse = pulse ?? mapped?.pulse ?? false;
  const content =
    children ??
    (normalizedStatus
      ? t(`status.${normalizedStatus}`, { defaultValue: status ?? "" })
      : status);

  return (
    <span className={cn(badgeVariants({ tone: resolvedTone, size }), className)}>
      {dot && (
        <span
          aria-hidden="true"
          className={cn("size-1.5 rounded-full bg-current", resolvedPulse && "animate-pulse-dot")}
        />
      )}
      {content}
    </span>
  );
}

export { badgeVariants };
