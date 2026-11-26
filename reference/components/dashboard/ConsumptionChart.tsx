import { useId, useState } from "react";
import {
  Area,
  CartesianGrid,
  ComposedChart,
  Line,
  ResponsiveContainer,
  Tooltip,
  XAxis,
  YAxis,
  type TooltipProps,
} from "recharts";

import { ChartPanel, ChartTooltipCard } from "@/components/gridos/ChartPanel";
import { SegmentedControl } from "@/components/gridos/SegmentedControl";
import {
  consumption,
  consumptionMeta,
  fmt,
  summarize,
  type ConsumptionPeriod,
} from "@/lib/mock-data";
import { cn } from "@/lib/utils";

const periods = ["Day", "Week", "Month", "Year"] as const;

const tickInterval: Record<ConsumptionPeriod, number> = { Day: 3, Week: 0, Month: 4, Year: 0 };

export function ConsumptionChart({ className }: { className?: string }) {
  const [period, setPeriod] = useState<ConsumptionPeriod>("Month");
  const data = consumption[period];
  const meta = consumptionMeta[period];
  const s = summarize(data);
  const gradientId = useId().replace(/:/g, "");
  const decimals = period === "Day" ? 2 : period === "Year" ? 0 : 1;

  const Tip = ({ active, payload, label }: TooltipProps<number, string>) => {
    if (!active || !payload?.length) return null;
    const cur = Number(payload.find((p) => p.dataKey === "current")?.value ?? 0);
    const prev = Number(payload.find((p) => p.dataKey === "previous")?.value ?? 0);
    return (
      <ChartTooltipCard
        title={String(label)}
        rows={[
          { label: "Usage", value: `${fmt.dec(cur, decimals)} kWh`, color: "var(--chart-1)" },
          { label: meta.compare, value: `${fmt.dec(prev, decimals)} kWh`, color: "var(--chart-4)", dashed: true },
        ]}
      />
    );
  };

  const stats = [
    { label: "Total", value: fmt.dec(s.total, period === "Year" ? 0 : 1), unit: "kWh" },
    { label: period === "Day" ? "Avg / hour" : period === "Year" ? "Avg / month" : "Avg / day", value: fmt.dec(s.average, period === "Day" ? 2 : 1), unit: "kWh" },
    { label: "Peak", value: s.peak?.label ?? "—", unit: s.peak ? `${fmt.dec(s.peak.current, decimals)} kWh` : "" },
  ];

  return (
    <ChartPanel
      className={className}
      bodyClassName="flex flex-col"
      title="Energy consumption"
      description={meta.range}
      actions={<SegmentedControl label="Chart period" size="md" options={periods} value={period} onChange={setPeriod} />}
    >
      <div className="mb-5 flex flex-wrap items-end gap-x-8 gap-y-3">
        {stats.map((st) => (
          <div key={st.label}>
            <div className="eyebrow">{st.label}</div>
            <div className="mt-1 flex items-baseline gap-1">
              <span className="num text-[20px] font-semibold tracking-[-0.02em]">{st.value}</span>
              <span className="num text-[12px] text-subtle-foreground">{st.unit}</span>
            </div>
          </div>
        ))}
        <div>
          <div className="eyebrow">vs {meta.compare.toLowerCase()}</div>
          <div
            className={cn(
              "num mt-1 text-[20px] font-semibold tracking-[-0.02em]",
              s.change > 0 ? "text-warning" : "text-success",
            )}
          >
            {fmt.pct(s.change)}
          </div>
        </div>
        <div className="ml-auto hidden items-center gap-4 text-[11.5px] text-muted-foreground md:flex">
          <span className="flex items-center gap-1.5"><span className="h-0.5 w-3 rounded-full bg-chart-1" /> Usage</span>
          <span className="flex items-center gap-1.5"><span className="w-3 border-t border-dashed border-chart-4" /> {meta.compare}</span>
        </div>
      </div>

      <div className="min-h-[300px] flex-1">
        <ResponsiveContainer width="100%" height="100%">
          <ComposedChart data={data} margin={{ top: 6, right: 6, left: -14, bottom: 0 }}>
            <defs>
              <linearGradient id={gradientId} x1="0" y1="0" x2="0" y2="1">
                <stop offset="0%" stopColor="var(--chart-1)" stopOpacity={0.16} />
                <stop offset="100%" stopColor="var(--chart-1)" stopOpacity={0} />
              </linearGradient>
            </defs>
            <CartesianGrid vertical={false} stroke="var(--chart-grid)" />
            <XAxis
              dataKey="label"
              tickLine={false}
              axisLine={false}
              interval={tickInterval[period]}
              dy={8}
              tick={{ fill: "var(--subtle-foreground)", fontSize: 11 }}
            />
            <YAxis
              tickLine={false}
              axisLine={false}
              width={44}
              tick={{ fill: "var(--subtle-foreground)", fontSize: 11 }}
              tickFormatter={(v: number) => (period === "Day" ? v.toFixed(1) : String(Math.round(v)))}
            />
            <Tooltip
              cursor={{ stroke: "var(--border-strong)", strokeWidth: 1 }}
              content={<Tip />}
            />
            <Line
              type="monotone"
              dataKey="previous"
              stroke="var(--chart-4)"
              strokeWidth={1.5}
              strokeDasharray="4 4"
              dot={false}
              activeDot={false}
              animationDuration={500}
            />
            <Area
              type="monotone"
              dataKey="current"
              stroke="var(--chart-1)"
              strokeWidth={2}
              fill={`url(#${gradientId})`}
              dot={false}
              activeDot={{ r: 4, fill: "var(--card)", stroke: "var(--chart-1)", strokeWidth: 2 }}
              animationDuration={500}
            />
          </ComposedChart>
        </ResponsiveContainer>
      </div>
    </ChartPanel>
  );
}
