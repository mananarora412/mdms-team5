import { useTranslation } from "react-i18next";

import { cn } from "../utils/cn";

export interface SegmentedControlProps<T extends string> {
  options: readonly T[];
  value: T;
  onChange: (value: T) => void;
  label?: string;
  size?: "sm" | "md";
  className?: string;
}

export function SegmentedControl<T extends string>({
  options,
  value,
  onChange,
  label = "Options",
  size = "sm",
  className,
}: SegmentedControlProps<T>) {
  const { t } = useTranslation();
  return (
    <div
      role="tablist"
      aria-label={label}
      className={cn(
        "inline-flex items-center gap-0.5 rounded-full border border-border bg-muted p-0.5",
        className,
      )}
    >
      {options.map((option) => {
        const active = option === value;
        return (
          <button
            key={option}
            type="button"
            role="tab"
            aria-selected={active}
            onClick={() => onChange(option)}
            className={cn(
              "num cursor-pointer rounded-full font-medium transition-soft focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-ring",
              size === "sm" ? "h-6 px-2.5 text-[11.5px]" : "h-7 px-3.5 text-xs",
              active
                ? "bg-card text-foreground shadow-card ring-1 ring-border"
                : "text-muted-foreground hover:text-foreground",
            )}
          >
            {t(`common.${option.toLowerCase()}`, { defaultValue: option })}
          </button>
        );
      })}
    </div>
  );
}

export type TimeRange = "Day" | "Week" | "Month" | "Year";

export const DEFAULT_TIME_RANGES: readonly TimeRange[] = ["Day", "Week", "Month", "Year"] as const;

export interface TimeRangeToggleProps<T extends string = TimeRange> {
  options?: readonly T[];
  value: T;
  onChange: (value: T) => void;
  size?: "sm" | "md";
  className?: string;
  label?: string;
}

export function TimeRangeToggle<T extends string = TimeRange>({
  options = DEFAULT_TIME_RANGES as unknown as readonly T[],
  value,
  onChange,
  size = "sm",
  className,
  label = "Select time range",
}: TimeRangeToggleProps<T>) {
  return (
    <SegmentedControl
      options={options}
      value={value}
      onChange={onChange}
      label={label}
      size={size}
      className={className}
    />
  );
}
