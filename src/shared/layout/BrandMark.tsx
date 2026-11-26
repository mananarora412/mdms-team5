import { cn } from "../utils/cn";

/** MDMS mark: a four-cell meter grid with one energised copper cell. */
export function BrandMark({ className }: { className?: string }) {
  return (
    <svg viewBox="0 0 28 28" className={cn("size-7 shrink-0", className)} aria-hidden="true">
      <rect x="0.5" y="0.5" width="27" height="27" rx="7.5" fill="var(--foreground)" />
      <g fill="var(--background)">
        <rect x="7" y="7" width="6" height="6" rx="1.6" opacity="0.92" />
        <rect x="15" y="15" width="6" height="6" rx="1.6" opacity="0.92" />
        <rect x="7" y="15" width="6" height="6" rx="1.6" opacity="0.38" />
      </g>
      <rect x="15" y="7" width="6" height="6" rx="1.6" fill="var(--primary)" />
    </svg>
  );
}
