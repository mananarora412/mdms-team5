import {
  CartesianGrid,
  Line,
  LineChart,
  ResponsiveContainer,
  Tooltip,
  XAxis,
  YAxis,
} from "recharts";
import { ChartTooltipCard, EmptyState } from "../../../shared/components";
import { formatReportPeriodRange } from "../services/zoneReportsService";
import type { ReportGranularity, ZoneReportBucket } from "../types/reports";

export interface ZoneUsageTrendChartProps {
  data: ZoneReportBucket[];
  granularity: ReportGranularity;
}

interface CustomTooltipProps {
  active?: boolean;
  payload?: Array<{
    payload?: ZoneReportBucket;
  }>;
}

function ReportChartTooltip({
  active,
  payload,
}: CustomTooltipProps) {
  if (!active || !payload || payload.length === 0) {
    return null;
  }

  const bucket = payload[0]?.payload;
  if (!bucket) {
    return null;
  }

  const periodTitle = formatReportPeriodRange(bucket);
  const title = periodTitle;

  return (
    <ChartTooltipCard
      title={title}
      rows={[
        {
          label: "Total consumption",
          value: `${bucket.totalKwh.toLocaleString(undefined, {
            minimumFractionDigits: 2,
            maximumFractionDigits: 2,
          })} kWh`,
          color: "var(--chart-1)",
        },
        {
          label: "Previous period",
          value: `${bucket.previousKwh.toLocaleString(undefined, {
            minimumFractionDigits: 2,
            maximumFractionDigits: 2,
          })} kWh`,
          color: "var(--chart-2)",
        },
      ]}
    />
  );
}

export function ZoneUsageTrendChart({
  data,
  granularity,
}: ZoneUsageTrendChartProps) {
  if (data.length === 0) {
    return (
      <EmptyState
        title="No consumption readings in range"
        description="No daily meter readings were found for the selected date range and meter filter."
        className="py-10"
      />
    );
  }

  return (
    <div className="space-y-3">
      <div
        className="h-[300px] w-full"
        role="img"
        aria-label="Zone energy usage trend line chart in kWh"
      >
        <ResponsiveContainer width="100%" height="100%">
          <LineChart
            data={data}
            margin={{ top: 12, right: 12, bottom: 4, left: 4 }}
          >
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
              minTickGap={24}
              tick={{
                fill: "var(--muted-foreground)",
                fontSize: 11,
              }}
            />

            <YAxis
              axisLine={false}
              tickLine={false}
              tickMargin={8}
              width={72}
              tickFormatter={(value: number) => `${value}`}
              unit=" kWh"
              tick={{
                fill: "var(--muted-foreground)",
                fontSize: 11,
              }}
            />

            <Tooltip
              content={<ReportChartTooltip />}
              cursor={{
                stroke: "var(--border-strong)",
                strokeDasharray: "3 3",
              }}
            />

            <Line
              type="monotone"
              dataKey="totalKwh"
              stroke="var(--chart-1)"
              strokeWidth={2}
              connectNulls={false}
              dot={
                data.length <= 15
                  ? { r: 3, fill: "var(--chart-1)", strokeWidth: 0 }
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
            <Line
              type="monotone"
              dataKey="previousKwh"
              stroke="var(--chart-2)"
              strokeWidth={1.5}
              strokeDasharray="5 4"
              connectNulls={false}
              dot={false}
              isAnimationActive={false}
            />
          </LineChart>
        </ResponsiveContainer>
      </div>

      <div className="flex flex-wrap items-center gap-5 text-xs text-muted-foreground">
        <span className="inline-flex items-center gap-2">
          <span
            className="h-0.5 w-4 rounded-full"
            style={{ background: "var(--chart-1)" }}
          />
          Energy consumption ({granularity})
        </span>
        <span className="inline-flex items-center gap-2">
          <span className="h-0.5 w-4 rounded-full border-t border-dashed border-chart-2" />
          Previous period
        </span>
      </div>
    </div>
  );
}
