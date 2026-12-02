import { cn } from "@/lib/utils";

/** GridOS mark: a meter grid with one energised cell. */
export function GridOSMark({ className }: { className?: string }) {
  return (
    <svg viewBox="0 0 28 28" className={cn("size-7", className)} aria-hidden>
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
