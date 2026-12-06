import type { ReactNode } from "react";

import { useUiTranslator } from "../i18n/phrases";
import { cn } from "../utils/cn";

export interface PageHeaderProps {
  title: ReactNode;
  subtitle?: ReactNode;
  description?: ReactNode;
  eyebrow?: ReactNode;
  actions?: ReactNode;
  className?: string;
}

export function PageHeader({
  title,
  subtitle,
  description,
  eyebrow,
  actions,
  className,
}: PageHeaderProps) {
  const { trNode } = useUiTranslator();
  const resolvedSubtitle = subtitle ?? description;

  return (
    <div
      className={cn(
        "mb-6 flex flex-wrap items-end justify-between gap-4 animate-rise",
        className,
      )}
    >
      <div className="min-w-0">
        {eyebrow && <div className="eyebrow mb-2">{trNode(eyebrow)}</div>}
        <h1 className="text-[26px] font-semibold leading-tight tracking-[-0.035em] text-foreground sm:text-[28px]">
          {trNode(title)}
        </h1>
        {resolvedSubtitle && (
          <p className="mt-1.5 max-w-2xl text-[13.5px] text-muted-foreground">
            {trNode(resolvedSubtitle)}
          </p>
        )}
      </div>
      {actions && <div className="flex flex-wrap items-center gap-2">{actions}</div>}
    </div>
  );
}
