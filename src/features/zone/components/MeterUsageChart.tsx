import { useId } from "react";
import {
  Area,
  AreaChart,
  CartesianGrid,
  ResponsiveContainer,
  Tooltip,
  XAxis,
  YAxis,
} from "recharts";
import { ChartTooltipCard, EmptyState } from "../../../shared/components";
import type { MeterConsumptionPoint } from "../types/meterDetails";

export interface MeterUsageChartProps {
  data: MeterConsumptionPoint[];
}

interface CustomTooltipProps {
  active?: boolean;
  payload?: Array<{
    dataKey?: string;
    value?: number;
    payload?: MeterConsumptionPoint;
  }>;
}

function MeterChartTooltip({ active, payload }: CustomTooltipProps) {
  if (!active || !payload || payload.length === 0) {
    return null;
  }

  const point = payload[0]?.payload;
  if (!point) {
    return null;
  }

  const title = point.isPartial ? `${point.label} (Partial)` : point.label;

  return (
    <ChartTooltipCard
      title={title}
      rows={[
        {
          label: "Current",
          value: `${point.currentKwh.toFixed(2)} kWh`,
          color: "var(--chart-1)",
        },
        {
          label: "Previous",
          value: `${point.previousKwh.toFixed(2)} kWh`,
          color: "var(--chart-4)",
          dashed: true,
        },
      ]}
    />
  );
}

export function MeterUsageChart({ data }: MeterUsageChartProps) {
  const gradientId = useId();

  if (data.length === 0) {
    return (
      <EmptyState
        title="No consumption data available"
        description="No meter-level consumption series records were found for the selected time range."
        className="py-10"
      />
    );
  }

  return (
    <div className="space-y-3">
      <div
        className="h-[300px] w-full"
        role="img"
        aria-label="Meter energy consumption chart comparing current and previous periods in kWh"
      >
        <ResponsiveContainer width="100%" height="100%">
          <AreaChart
            data={data}
            margin={{ top: 12, right: 12, bottom: 4, left: 4 }}
          >
            <defs>
              <linearGradient id={gradientId} x1="0" y1="0" x2="0" y2="1">
                <stop offset="0%" stopColor="var(--chart-1)" stopOpacity={0.22} />
                <stop offset="100%" stopColor="var(--chart-1)" stopOpacity={0} />
              </linearGradient>
            </defs>

            <CartesianGrid
              vertical={false}
              stroke="var(--chart-grid)"
              strokeDasharray="3 3"
            />

            <XAxis
              dataKey="label"
              axisLine={false}
              tickLine={false}
              tickMargin={8}
              minTickGap={20}
              tick={{
                fill: "var(--muted-foreground)",
                fontSize: 11,
              }}
            />

            <YAxis
              axisLine={false}
              tickLine={false}
              tickMargin={8}
              width={66}
              tickFormatter={(value: number) => `${value}`}
              unit=" kWh"
              tick={{
                fill: "var(--muted-foreground)",
                fontSize: 11,
              }}
            />

            <Tooltip
              content={<MeterChartTooltip />}
              cursor={{
                stroke: "var(--border-strong)",
                strokeDasharray: "3 3",
              }}
            />

            <Area
              type="monotone"
              dataKey="previousKwh"
              stroke="var(--chart-4)"
              strokeWidth={1.5}
              strokeDasharray="4 4"
              fill="none"
              dot={false}
              activeDot={{
                r: 3.5,
                fill: "var(--card)",
                stroke: "var(--chart-4)",
                strokeWidth: 1.5,
              }}
              isAnimationActive={false}
            />

            <Area
              type="monotone"
              dataKey="currentKwh"
              stroke="var(--chart-1)"
              strokeWidth={2}
              fill={`url(#${gradientId})`}
              dot={
                data.length === 1
                  ? { r: 4, fill: "var(--chart-1)", strokeWidth: 0 }
                  : false
              }
              activeDot={{
                r: 4,
                fill: "var(--card)",
                stroke: "var(--chart-1)",
                strokeWidth: 2,
              }}
              isAnimationActive={false}
            />
          </AreaChart>
        </ResponsiveContainer>
      </div>

      <div className="flex flex-wrap items-center gap-5 text-xs text-muted-foreground">
        <span className="inline-flex items-center gap-2">
          <span
            className="h-0.5 w-4 rounded-full"
            style={{ background: "var(--chart-1)" }}
          />
          Current period
        </span>
        <span className="inline-flex items-center gap-2">
          <span
            className="h-0.5 w-4 border-t-2 border-dashed"
            style={{ borderColor: "var(--chart-4)" }}
          />
          Previous period
        </span>
      </div>
    </div>
  );
}
