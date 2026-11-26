import { cn } from "@/lib/utils";

/** Tiny trend line. Values are scaled to the box. */
export function Sparkline({
  values,
  width = 96,
  height = 32,
  className,
}: {
  values: number[];
  width?: number;
  height?: number;
  className?: string;
}) {
  if (values.length < 2) return null;
  const min = Math.min(...values);
  const max = Math.max(...values);
  const span = max - min || 1;
  const step = width / (values.length - 1);
  const pts = values.map((v, i) => [i * step, height - 3 - ((v - min) / span) * (height - 6)]);
  const line = pts.map(([x, y], i) => `${i ? "L" : "M"}${x!.toFixed(1)},${y!.toFixed(1)}`).join(" ");
  const last = pts[pts.length - 1]!;
  return (
    <svg width={width} height={height} viewBox={`0 0 ${width} ${height}`} className={cn("overflow-visible", className)} aria-hidden>
      <path d={`${line} L${width},${height} L0,${height} Z`} fill="var(--chart-2)" opacity={0.1} />
      <path d={line} fill="none" stroke="var(--chart-2)" strokeWidth={1.5} strokeLinecap="round" strokeLinejoin="round" />
      <circle cx={last[0]} cy={last[1]} r={2.5} fill="var(--card)" stroke="var(--chart-2)" strokeWidth={1.5} />
    </svg>
  );
}

/** Small column chart; the final column is emphasised. */
export function MiniBars({
  values,
  labels,
  height = 32,
  emphasis = "var(--destructive)",
}: {
  values: number[];
  labels?: string[];
  height?: number;
  emphasis?: string;
}) {
  const max = Math.max(...values, 1);
  return (
    <div className="flex items-end gap-[3px]" style={{ height }} aria-hidden>
      {values.map((v, i) => {
        const last = i === values.length - 1;
        return (
          <div
            key={i}
            title={labels?.[i] ? `${labels[i]}: ${v}` : String(v)}
            className="w-[7px] rounded-[2px] transition-soft"
            style={{
              height: `${Math.max(12, (v / max) * 100)}%`,
              background: last ? emphasis : "var(--chart-5)",
            }}
          />
        );
      })}
    </div>
  );
}

/** Horizontal proportional bar with segments. */
export function SegmentBar({
  segments,
  className,
}: {
  segments: { value: number; color: string; label: string }[];
  className?: string;
}) {
  const total = segments.reduce((s, x) => s + x.value, 0) || 1;
  return (
    <div className={cn("flex h-1.5 w-full gap-[2px] overflow-hidden rounded-full", className)}>
      {segments.map((s) => (
        <div
          key={s.label}
          title={s.label}
          className="h-full first:rounded-l-full last:rounded-r-full"
          style={{ width: `${(s.value / total) * 100}%`, background: s.color, minWidth: 3 }}
        />
      ))}
    </div>
  );
}

/** Four-step signal strength indicator. */
export function SignalBars({ level }: { level: 0 | 1 | 2 | 3 | 4 }) {
  const color =
    level === 0 ? "var(--subtle-foreground)" : level === 1 ? "var(--warning)" : "var(--foreground)";
  return (
    <div className="flex h-3 items-end gap-[2px]" aria-label={`Signal ${level} of 4`}>
      {[1, 2, 3, 4].map((b) => (
        <span
          key={b}
          className="w-[3px] rounded-[1px]"
          style={{
            height: `${b * 25}%`,
            background: b <= level ? color : "var(--border-strong)",
          }}
        />
      ))}
    </div>
  );
}
