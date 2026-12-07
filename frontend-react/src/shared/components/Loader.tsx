import { Loader2 } from "lucide-react";
import type { ReactNode } from "react";
import { useTranslation } from "react-i18next";

import { cn } from "../utils/cn";

export interface LoaderProps {
  size?: "sm" | "md" | "lg";
  label?: ReactNode;
  inline?: boolean;
  center?: boolean;
  className?: string;
}

const sizeMap = {
  sm: "size-4",
  md: "size-6",
  lg: "size-8",
};

export function Loader({
  size = "md",
  label,
  inline = false,
  center = true,
  className,
}: LoaderProps) {
  const { t } = useTranslation();
  const resolvedLabel = label === undefined ? t("common.loading") : label;
  const content = (
    <div
      role="status"
      className={cn(
        "flex items-center gap-2.5 text-muted-foreground",
        inline ? "inline-flex" : "flex",
        center && !inline && "justify-center py-8",
        className,
      )}
    >
      <Loader2 className={cn("animate-spin text-primary", sizeMap[size])} aria-hidden="true" />
      {resolvedLabel && <span className="text-xs font-medium text-muted-foreground">{resolvedLabel}</span>}
      <span className="sr-only">{t("common.loading")}</span>
    </div>
  );

  return content;
}
