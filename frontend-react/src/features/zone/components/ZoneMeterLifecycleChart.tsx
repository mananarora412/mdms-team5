import { Gauge, RefreshCw } from "lucide-react";
import { useTranslation } from "react-i18next";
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
import { formatLocalizedNumber, translateStatusLabel } from "../../../shared/i18n/format";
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
  const { t, i18n } = useTranslation();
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
      label: translateStatusLabel(item.status, t),
      value: item.count,
      percentage: item.percentage,
      color: STATUS_COLOR_MAP[item.status] ?? "var(--chart-1)",
    }));

  const chartSegments = segments.filter((segment) => segment.value > 0);
  const summaryParts = analytics
    ? [
        t("zone.charts.lifecycleActive", { count: formatLocalizedNumber(analytics.activeMeters, undefined, i18n.language) }),
        t("zone.charts.lifecycleDeactivated", { count: formatLocalizedNumber(analytics.deactivatedMeters, undefined, i18n.language) }),
        ...(analytics.pendingMeters > 0
          ? [t("zone.charts.lifecyclePending", { count: formatLocalizedNumber(analytics.pendingMeters, undefined, i18n.language) })]
          : []),
      ]
    : [];

  return (
    <ChartCard
      title={t("zone.charts.lifecycleTitle", { year: effectiveYear })}
      description={
        analytics && analytics.hasData
          ? `${t("zone.charts.metersTracked", { count: analytics.totalMeters })} · ${summaryParts.join(" · ")}`
          : t("zone.charts.lifecycleFallbackDesc", { year: effectiveYear })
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
            <SelectTrigger aria-label={t("zone.charts.selectLifecycleYearAria")}>
              <SelectValue placeholder={t("common.year")} />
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
              {t("zone.charts.lifecycleUnavailable")}
            </p>
            <p className="mt-0.5 text-xs text-muted-foreground">{error}</p>
          </div>
          {onRetry && (
            <Button variant="outline" size="sm" onClick={onRetry}>
              <RefreshCw className="mr-1.5 size-3.5" />
              {t("common.retry")}
            </Button>
          )}
        </div>
      ) : !analytics || !analytics.hasData || chartSegments.length === 0 ? (
        <EmptyState
          icon={Gauge}
          title={t("zone.charts.noLifecycleDataTitle", { year: effectiveYear })}
          description={t("zone.charts.noLifecycleDataDesc")}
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
                        title={matched?.label ?? name}
                        rows={[
                          {
                            label: t("endUser.billDetails.meters"),
                            value: `${formatLocalizedNumber(Number(item.value ?? 0), undefined, i18n.language)} (${formatLocalizedNumber(matched?.percentage ?? 0, { minimumFractionDigits: 1, maximumFractionDigits: 1 }, i18n.language)}%)`,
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
                  {entry.label}
                </div>
                <div className="mt-1.5 flex items-baseline justify-between gap-2">
                  <span className="num text-2xl font-semibold text-foreground">
                    {formatLocalizedNumber(entry.value, undefined, i18n.language)}
                  </span>
                  <span className="num text-xs text-muted-foreground">
                    {formatLocalizedNumber(entry.percentage, { minimumFractionDigits: 1, maximumFractionDigits: 1 }, i18n.language)}%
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
