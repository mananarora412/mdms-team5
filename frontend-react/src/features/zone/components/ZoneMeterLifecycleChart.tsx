import { Gauge, RefreshCw } from "lucide-react";
import {
  Cell,
  Pie,
  PieChart,
  ResponsiveContainer,
  Tooltip,
} from "recharts";
import {
  Button,
  ChartCard,
  ChartTooltipCard,
  EmptyState,
  Select,
  SelectContent,
  SelectItem,
  SelectTrigger,
  SelectValue,
  Skeleton,
} from "../../../shared/components";
import type { MeterLifecycleAnalytics } from "../types/reports";

interface ZoneMeterLifecycleChartProps {
  analytics: MeterLifecycleAnalytics | null;
  selectedYear: number | null;
  loading: boolean;
  error: string | null;
  onYearChange: (year: number) => void;
  onRetry?: () => void;
}

const STATUS_COLOR_MAP: Record<string, string> = {
  Active: "var(--chart-2)",
  Deactivated: "var(--chart-5)",
  Pending: "var(--chart-3)",
};

export function ZoneMeterLifecycleChart({
  analytics,
  selectedYear,
  loading,
  error,
  onYearChange,
  onRetry,
}: ZoneMeterLifecycleChartProps) {
  const effectiveYear =
    selectedYear ??
    analytics?.year ??
    analytics?.availableYears[0] ??
    new Date().getFullYear();

  const yearOptions = analytics?.availableYears?.length
    ? analytics.availableYears
    : [effectiveYear];

  const segments = (analytics?.breakdown ?? [])
    .filter((item) => item.count > 0 || item.status !== "Pending")
    .map((item) => ({
      name: item.status,
      value: item.count,
      percentage: item.percentage,
      color: STATUS_COLOR_MAP[item.status] ?? "var(--chart-1)",
    }));

  const chartSegments = segments.filter((segment) => segment.value > 0);
  const summaryParts = analytics
    ? [
        `${analytics.activeMeters.toLocaleString()} active`,
        `${analytics.deactivatedMeters.toLocaleString()} deactivated`,
        ...(analytics.pendingMeters > 0
          ? [`${analytics.pendingMeters.toLocaleString()} pending`]
          : []),
      ]
    : [];

  return (
    <ChartCard
      title={`Meter Lifecycle Distribution (${effectiveYear})`}
      description={
        analytics && analytics.hasData
          ? `${analytics.totalMeters.toLocaleString()} meters tracked · ${summaryParts.join(" · ")}`
          : `Active vs deactivated meters in ${effectiveYear}.`
      }
      controls={
        <div className="w-[116px]">
          <Select
            value={String(effectiveYear)}
            onValueChange={(value) => {
              const parsed = Number(value);
              if (Number.isInteger(parsed)) onYearChange(parsed);
            }}
            disabled={loading && !analytics}
          >
            <SelectTrigger aria-label="Select meter lifecycle year">
              <SelectValue placeholder="Year" />
            </SelectTrigger>
            <SelectContent>
              {yearOptions.map((year) => (
                <SelectItem key={year} value={String(year)}>
                  {year}
                </SelectItem>
              ))}
            </SelectContent>
          </Select>
        </div>
      }
      footer={
        analytics?.semanticsNote ? (
          <p className="text-xs text-muted-foreground">
            {analytics.semanticsNote}
          </p>
        ) : undefined
      }
    >
      {loading ? (
        <Skeleton className="h-[220px] w-full rounded-xl" />
      ) : error ? (
        <div className="flex flex-wrap items-center justify-between gap-4 rounded-xl border border-destructive/30 bg-destructive-soft/40 p-4">
          <div>
            <p className="text-sm font-medium text-foreground">
              Meter lifecycle analytics unavailable
            </p>
            <p className="mt-0.5 text-xs text-muted-foreground">{error}</p>
          </div>
          {onRetry && (
            <Button variant="outline" size="sm" onClick={onRetry}>
              <RefreshCw className="mr-1.5 size-3.5" />
              Retry
            </Button>
          )}
        </div>
      ) : !analytics || !analytics.hasData || chartSegments.length === 0 ? (
        <EmptyState
          icon={Gauge}
          title={`No meter lifecycle data for ${effectiveYear}`}
          description="No meters were installed by the end of the selected year."
        />
      ) : (
        <div className="flex flex-col items-center gap-6 md:flex-row md:justify-around">
          <div className="h-[220px] w-[220px] shrink-0">
            <ResponsiveContainer width="100%" height="100%">
              <PieChart>
                <Pie
                  data={chartSegments}
                  dataKey="value"
                  nameKey="name"
                  innerRadius={58}
                  outerRadius={86}
                  paddingAngle={2}
                  stroke="none"
                >
                  {chartSegments.map((entry) => (
                    <Cell key={entry.name} fill={entry.color} />
                  ))}
                </Pie>
                <Tooltip
                  content={({ active, payload }) => {
                    if (!active || !payload?.length) return null;
                    const item = payload[0];
                    const name = String(item.name);
                    const matched = chartSegments.find((s) => s.name === name);
                    return (
                      <ChartTooltipCard
                        title={name}
                        rows={[
                          {
                            label: "Meters",
                            value: `${Number(item.value ?? 0).toLocaleString()} (${matched?.percentage.toFixed(1) ?? "0.0"}%)`,
                            color: matched?.color ?? "var(--chart-1)",
                          },
                        ]}
                      />
                    );
                  }}
                />
              </PieChart>
            </ResponsiveContainer>
          </div>

          <div className="grid w-full max-w-md grid-cols-1 gap-3 sm:grid-cols-2">
            {segments.map((entry) => (
              <div
                key={entry.name}
                className="rounded-xl border border-border bg-surface/50 p-4"
              >
                <div className="flex items-center gap-2 text-xs text-muted-foreground">
                  <span
                    className="size-2.5 rounded-full"
                    style={{ background: entry.color }}
                  />
                  {entry.name}
                </div>
                <div className="mt-1.5 flex items-baseline justify-between gap-2">
                  <span className="num text-2xl font-semibold text-foreground">
                    {entry.value.toLocaleString()}
                  </span>
                  <span className="num text-xs text-muted-foreground">
                    {entry.percentage.toFixed(1)}%
                  </span>
                </div>
              </div>
            ))}
          </div>
        </div>
      )}
    </ChartCard>
  );
}
