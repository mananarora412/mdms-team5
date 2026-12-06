import type { LucideIcon } from "lucide-react";
import { Inbox } from "lucide-react";
import {
  createElement,
  isValidElement,
  type ReactNode,
  type ElementType,
} from "react";

import { useUiTranslator } from "../i18n/phrases";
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
  icon = Inbox,
  action,
  className,
}: EmptyStateProps) {
  const { trNode } = useUiTranslator();
  const iconProps = {
    className: "size-6 text-muted-foreground",
    strokeWidth: 1.5,
  };

  let renderedIcon: ReactNode;

  if (isValidElement(icon)) {
    // Icon is already a React element
    renderedIcon = icon;
  } else if (
    typeof icon === "function" ||
    (typeof icon === "object" && icon !== null && "render" in icon)
  ) {
    // Icon is a component, including forwardRef components
    renderedIcon = createElement(icon as ElementType, iconProps);
  } else {
    // Fall back to the default Inbox icon
    renderedIcon = createElement(Inbox, iconProps);
  }

  return (
    <div
      className={cn(
        "flex flex-col items-center justify-center p-8 text-center animate-rise",
        className,
      )}
    >
      <div className="mb-3.5 flex size-12 items-center justify-center rounded-xl border border-border bg-surface text-muted-foreground shadow-sm">
        {renderedIcon}
      </div>

      <h3 className="text-sm font-semibold text-foreground">{trNode(title)}</h3>

      {description && (
        <p className="mt-1 max-w-sm text-xs text-muted-foreground leading-relaxed">
          {trNode(description)}
        </p>
      )}

      {action && <div className="mt-4">{action}</div>}
    </div>
  );
}
