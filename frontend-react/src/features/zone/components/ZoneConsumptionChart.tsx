import { useId } from "react";
import { useTranslation } from "react-i18next";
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
import { formatLocalizedNumber } from "../../../shared/i18n/format";
import type { ZoneConsumptionPoint } from "../types/dashboard";

export interface ZoneConsumptionChartProps {
  data: ZoneConsumptionPoint[];
  currentLabel?: string;
  previousLabel?: string;
}

interface CustomTooltipProps {
  active?: boolean;
  payload?: Array<{
    dataKey?: string;
    value?: number;
    payload?: ZoneConsumptionPoint;
  }>;
}

function ZoneChartTooltip({
  active,
  payload,
  currentLabel,
  previousLabel,
}: CustomTooltipProps & { currentLabel?: string; previousLabel?: string }) {
  const { t, i18n } = useTranslation();
  if (!active || !payload || payload.length === 0) {
    return null;
  }

  const point = payload[0]?.payload;
  if (!point) {
    return null;
  }

  const title = point.isPartial ? `${point.label} (${t("zone.meterDetails.partial")})` : point.label;
  const unit = t("meters.unitKwh");

  return (
    <ChartTooltipCard
      title={title}
      rows={[
        {
          label: currentLabel ?? t("common.current"),
          value: `${formatLocalizedNumber(point.currentKwh, { minimumFractionDigits: 1, maximumFractionDigits: 1 }, i18n.language)} ${unit}`,
          color: "var(--chart-1)",
        },
        {
          label: previousLabel ?? t("common.previous"),
          value: `${formatLocalizedNumber(point.previousKwh, { minimumFractionDigits: 1, maximumFractionDigits: 1 }, i18n.language)} ${unit}`,
          color: "var(--chart-4)",
          dashed: true,
        },
      ]}
    />
  );
}

export function ZoneConsumptionChart({ data, currentLabel, previousLabel }: ZoneConsumptionChartProps) {
  const { t } = useTranslation();
  const gradientId = useId();

  if (data.length === 0) {
    return (
      <EmptyState
        title={t("zone.dashboard.noConsumptionAvailable")}
        description={t("zone.charts.noZoneSeriesDesc")}
        className="py-10"
      />
    );
  }

  return (
    <div className="space-y-3">
      <div className="flex flex-wrap items-center gap-4 text-[11.5px] text-muted-foreground">
        <span className="flex items-center gap-1.5">
          <span className="h-0.5 w-3 rounded-full bg-chart-1" />
          {currentLabel ?? t("common.current")}
        </span>
        <span className="flex items-center gap-1.5">
          <span className="w-3 border-t border-dashed border-chart-4" />
          {previousLabel ?? t("common.previous")}
        </span>
      </div>
      <div
        className="h-[300px] w-full"
        role="img"
        aria-label={t("zone.charts.zoneChartAria")}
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
              content={<ZoneChartTooltip currentLabel={currentLabel} previousLabel={previousLabel} />}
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
          {t("endUser.meterData.currentPeriod")}
        </span>
        <span className="inline-flex items-center gap-2">
          <span
            className="h-0.5 w-4 border-t-2 border-dashed"
            style={{ borderColor: "var(--chart-4)" }}
          />
          {t("endUser.meterData.previousPeriod")}
        </span>
      </div>
    </div>
  );
}
