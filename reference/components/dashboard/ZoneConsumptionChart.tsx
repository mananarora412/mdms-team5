import { useState } from "react";
import {
  Bar,
  BarChart,
  CartesianGrid,
  Cell,
  LabelList,
  ReferenceLine,
  ResponsiveContainer,
  Tooltip,
  XAxis,
  YAxis,
  type TooltipProps,
} from "recharts";

import { ChartPanel, ChartTooltipCard } from "@/components/gridos/ChartPanel";
import { SegmentedControl } from "@/components/gridos/SegmentedControl";
import {
  fmt,
  networkAverage,
  zoneConsumption,
  zones,
  type ZonePeriod,
} from "@/lib/mock-data";
import { cn } from "@/lib/utils";

const periods = ["30D", "90D", "12M"] as const;
const periodLabel: Record<ZonePeriod, string> = {
  "30D": "Last 30 days vs prior 30",
  "90D": "Last quarter vs prior quarter",
  "12M": "Last 12 months vs prior 12",
};

function ZoneTooltip({ active, payload, label }: TooltipProps<number, string>) {
  if (!active || !payload?.length) return null;
  const cur = payload.find((p) => p.dataKey === "current")?.value ?? 0;
  const prev = payload.find((p) => p.dataKey === "previous")?.value ?? 0;
  const change = prev ? ((cur - prev) / prev) * 100 : 0;
  return (
    <ChartTooltipCard
      title={String(label)}
      rows={[
        { label: "This period", value: `${cur} kWh`, color: "var(--chart-2)" },
        { label: "Previous", value: `${prev} kWh`, color: "var(--chart-5)" },
        { label: "Change", value: fmt.pct(change), color: "transparent" },
      ]}
    />
  );
}

export function ZoneConsumptionChart({ className }: { className?: string }) {
  const [period, setPeriod] = useState<ZonePeriod>("30D");
  const [active, setActive] = useState<number | null>(null);
  const data = zoneConsumption[period];
  const avg = networkAverage(period);

  return (
    <ChartPanel
      className={className}
      title="Average consumption by zone"
      description={`kWh per meter per month · ${periodLabel[period]}`}
      actions={<SegmentedControl label="Comparison period" options={periods} value={period} onChange={setPeriod} />}
    >
      <div className="flex flex-col gap-6 xl:flex-row">
        <div className="min-w-0 flex-1">
          <div className="mb-3 flex items-center gap-4 text-[11.5px] text-muted-foreground">
            <span className="flex items-center gap-1.5">
              <span className="size-2 rounded-[3px] bg-chart-2" /> This period
            </span>
            <span className="flex items-center gap-1.5">
              <span className="size-2 rounded-[3px] bg-chart-5" /> Previous
            </span>
            <span className="flex items-center gap-1.5">
              <span className="h-0 w-3 border-t border-dashed border-primary" /> Network avg{" "}
              <span className="num font-medium text-foreground">{avg} kWh</span>
            </span>
          </div>
          <div className="h-[264px]">
            <ResponsiveContainer width="100%" height="100%">
              <BarChart
                data={data}
                barGap={4}
                barCategoryGap="30%"
                margin={{ top: 22, right: 4, left: -12, bottom: 0 }}
                onMouseMove={(s) =>
                  setActive(typeof s?.activeTooltipIndex === "number" ? s.activeTooltipIndex : null)
                }
                onMouseLeave={() => setActive(null)}
              >
                <CartesianGrid vertical={false} stroke="var(--chart-grid)" />
                <XAxis
                  dataKey="zone"
                  tickLine={false}
                  axisLine={false}
                  dy={8}
                  tick={{ fill: "var(--muted-foreground)", fontSize: 12, fontWeight: 500 }}
                />
                <YAxis
                  tickLine={false}
                  axisLine={false}
                  width={44}
                  domain={[0, 350]}
                  ticks={[0, 100, 200, 300]}
                  tick={{ fill: "var(--subtle-foreground)", fontSize: 11 }}
                />
                <Tooltip
                  cursor={{ fill: "var(--surface-hover)", opacity: 0.6 }}
                  content={<ZoneTooltip />}
                />
                <ReferenceLine
                  y={avg}
                  stroke="var(--primary)"
                  strokeDasharray="4 4"
                  strokeWidth={1}
                />
                <Bar dataKey="previous" radius={[4, 4, 1, 1]} maxBarSize={30} animationDuration={500}>
                  {data.map((d, i) => (
                    <Cell
                      key={d.zone}
                      fill="var(--chart-5)"
                      fillOpacity={active === null || active === i ? 1 : 0.5}
                    />
                  ))}
                </Bar>
                <Bar dataKey="current" radius={[4, 4, 1, 1]} maxBarSize={30} animationDuration={500}>
                  {data.map((d, i) => (
                    <Cell
                      key={d.zone}
                      fill="var(--chart-2)"
                      fillOpacity={active === null || active === i ? 1 : 0.4}
                    />
                  ))}
                  <LabelList
                    dataKey="current"
                    position="top"
                    offset={8}
                    style={{ fill: "var(--foreground)", fontSize: 11.5, fontWeight: 600 }}
                  />
                </Bar>
              </BarChart>
            </ResponsiveContainer>
          </div>
        </div>

        <ul className="grid grid-cols-2 gap-x-6 gap-y-1 xl:w-[220px] xl:grid-cols-1 xl:border-l xl:border-border xl:pl-6">
          {data.map((d, i) => {
            const z = zones.find((x) => x.name === d.zone);
            const change = ((d.current - d.previous) / d.previous) * 100;
            const vsAvg = d.current - avg;
            return (
              <li
                key={d.zone}
                onMouseEnter={() => setActive(i)}
                onMouseLeave={() => setActive(null)}
                className={cn(
                  "-mx-2 rounded-lg px-2 py-2 transition-soft",
                  active === i && "bg-surface-hover",
                )}
              >
                <div className="flex items-baseline justify-between gap-2">
                  <span className="text-[13px] font-medium text-foreground">{d.zone}</span>
                  <span className="num text-[13px] font-semibold text-foreground">
                    {d.current}
                    <span className="ml-0.5 text-[11px] font-normal text-subtle-foreground">kWh</span>
                  </span>
                </div>
                <div className="num mt-0.5 flex items-center justify-between gap-2 text-[11.5px] text-muted-foreground">
                  <span>{fmt.int(z?.meters ?? 0)} meters</span>
                  <span className={cn(vsAvg >= 0 ? "text-foreground/80" : "text-muted-foreground")}>
                    {fmt.pct(change)}
                  </span>
                </div>
              </li>
            );
          })}
        </ul>
      </div>
    </ChartPanel>
  );
}
