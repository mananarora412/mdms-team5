import { useCallback, useEffect, useState } from "react";
import { useTranslation } from "react-i18next";
import { useSearchParams } from "react-router-dom";
import { Activity, AlertCircle, CalendarDays, Gauge } from "lucide-react";
import {
  CartesianGrid,
  Line,
  LineChart,
  ResponsiveContainer,
  Tooltip,
  XAxis,
  YAxis,
} from "recharts";
import { useAuth } from "../../auth/context/useAuth";
import {
  RealtimeEventTypes,
  useRealtimeInvalidation,
} from "../../../shared/realtime";
import {
  Button,
  ChartCard,
  DataTable,
  EmptyState,
  Input,
  PageHeader,
  TimeRangeToggle,
  type Column,
} from "../../../shared/components";
import {
  Select,
  SelectContent,
  SelectItem,
  SelectTrigger,
  SelectValue,
} from "../../../shared/components/ui/select";
import { formatLocalizedDateTime, formatLocalizedNumber } from "../../../shared/i18n/format";
import { formatChartDateRange, formatGranularityLabel } from "../../../shared/utils/chartContext";
import { isApiError, type SortDirection } from "../../../shared/types/api";
import { ConsumptionTooltip } from "../components/ConsumptionTooltip";
import {
  getConsumptionAnalytics,
  getMeterReadingsPaged,
  getMeters,
} from "../services/endUserService";
import type {
  ConsumptionAnalytics,
  ConsumptionRange,
  Meter,
  MeterReading,
} from "../types/endUser";

const PAGE_SIZE = 10;
const RANGE_OPTIONS: readonly ConsumptionRange[] = ["Day", "Week", "Month", "Year"];
const VALID_RANGES = new Set<string>(RANGE_OPTIONS);
const VALID_SORT_COLUMNS = new Set([
  "readingTime",
  "readingValue",
  "consumption",
  "meterNumber",
]);

export default function MeterDataPage() {
  const { t, i18n } = useTranslation();
  const { user } = useAuth();
  const userId = user?.userId;
  const [searchParams, setSearchParams] = useSearchParams();

  const rawRange = searchParams.get("range") ?? "Week";
  const range: ConsumptionRange = VALID_RANGES.has(rawRange)
    ? (rawRange as ConsumptionRange)
    : "Week";
  const rawMeterId = searchParams.get("meterId");
  const parsedMeterId = rawMeterId ? Number(rawMeterId) : undefined;
  const selectedMeterId =
    parsedMeterId && Number.isInteger(parsedMeterId) && parsedMeterId > 0
      ? parsedMeterId
      : undefined;
  const fromDate = searchParams.get("from") ?? "";
  const toDate = searchParams.get("to") ?? "";
  const rawPage = Number(searchParams.get("page") ?? "1");
  const page = Number.isInteger(rawPage) && rawPage > 0 ? rawPage : 1;
  const rawSortBy = searchParams.get("sortBy") ?? "readingTime";
  const sortBy = VALID_SORT_COLUMNS.has(rawSortBy) ? rawSortBy : "readingTime";
  const rawSortDir = searchParams.get("sortDir");
  const sortDir: SortDirection =
    rawSortDir === "asc" || rawSortDir === "desc" ? rawSortDir : "desc";

  const [meters, setMeters] = useState<Meter[]>([]);
  const [analytics, setAnalytics] = useState<ConsumptionAnalytics | null>(null);
  const [chartError, setChartError] = useState<string | null>(null);
  const [readings, setReadings] = useState<MeterReading[]>([]);
  const [totalReadings, setTotalReadings] = useState(0);
  const [readingsError, setReadingsError] = useState<string | null>(null);

  const hasMismatchedDates = Boolean(fromDate) !== Boolean(toDate);
  const isInvalidOrder = Boolean(fromDate && toDate && fromDate > toDate);
  const dateRangeError = hasMismatchedDates
    ? t("endUser.meterData.dateRangeMismatch")
    : isInvalidOrder
      ? t("endUser.meterData.dateRangeOrder")
      : null;

  const chartKey = `${userId ?? ""}|${range}|${selectedMeterId ?? ""}|${fromDate}|${toDate}`;
  const readingsKey = `${userId ?? ""}|${selectedMeterId ?? ""}|${fromDate}|${toDate}|${page}|${sortBy}|${sortDir}`;
  const [loadedChartKey, setLoadedChartKey] = useState<string | null>(null);
  const [loadedReadingsKey, setLoadedReadingsKey] = useState<string | null>(null);

  const chartLoading = !dateRangeError && Boolean(userId) && loadedChartKey !== chartKey;
  const readingsLoading =
    !dateRangeError && Boolean(userId) && loadedReadingsKey !== readingsKey;

  const updateParams = useCallback(
    (updates: Record<string, string | number | undefined | null>) => {
      const next = new URLSearchParams(searchParams);
      for (const [key, value] of Object.entries(updates)) {
        if (value === undefined || value === null || value === "") {
          next.delete(key);
        } else {
          next.set(key, String(value));
        }
      }
      setSearchParams(next, { replace: true });
    },
    [searchParams, setSearchParams],
  );

  useEffect(() => {
    if (!userId) return;
    let cancelled = false;
    getMeters(userId)
      .then((items) => {
        if (!cancelled) setMeters(items);
      })
      .catch(() => {
        if (!cancelled) setMeters([]);
      });
    return () => {
      cancelled = true;
    };
  }, [userId]);

  useEffect(() => {
    if (!userId || dateRangeError) return;
    let cancelled = false;

    getConsumptionAnalytics({
      userId,
      timeRange: range,
      meterId: selectedMeterId,
      from: fromDate || undefined,
      to: toDate || undefined,
    })
      .then((data) => {
        if (!cancelled) {
          setChartError(null);
          setAnalytics(data);
        }
      })
      .catch((error: unknown) => {
        if (cancelled) return;
        setAnalytics(null);
        setChartError(
          isApiError(error) ? error.message : t("endUser.meterData.chartLoadError"),
        );
      })
      .finally(() => {
        if (!cancelled) setLoadedChartKey(chartKey);
      });

    return () => {
      cancelled = true;
    };
  }, [userId, range, selectedMeterId, fromDate, toDate, chartKey, dateRangeError, t]);

  useEffect(() => {
    if (!userId || dateRangeError) return;
    let cancelled = false;

    getMeterReadingsPaged({
      meterId: selectedMeterId,
      from: fromDate || undefined,
      to: toDate || undefined,
      page,
      pageSize: PAGE_SIZE,
      sortBy,
      sortDir,
    })
      .then((result) => {
        if (cancelled) return;
        setReadingsError(null);
        setReadings(result.items);
        setTotalReadings(result.totalCount);
      })
      .catch((error: unknown) => {
        if (cancelled) return;
        setReadings([]);
        setTotalReadings(0);
        setReadingsError(
          isApiError(error) ? error.message : t("endUser.meterData.readingsLoadError"),
        );
      })
      .finally(() => {
        if (!cancelled) setLoadedReadingsKey(readingsKey);
      });

    return () => {
      cancelled = true;
    };
  }, [userId, selectedMeterId, fromDate, toDate, page, sortBy, sortDir, readingsKey, dateRangeError, t]);

  const refreshMeterDataSilently = useCallback(async () => {
    if (!userId || dateRangeError) return;
    try {
      const [nextAnalytics, nextReadings] = await Promise.all([
        getConsumptionAnalytics({
          userId,
          timeRange: range,
          meterId: selectedMeterId,
          from: fromDate || undefined,
          to: toDate || undefined,
        }),
        getMeterReadingsPaged({
          meterId: selectedMeterId,
          from: fromDate || undefined,
          to: toDate || undefined,
          page,
          pageSize: PAGE_SIZE,
          sortBy,
          sortDir,
        }),
      ]);
      setChartError(null);
      setAnalytics(nextAnalytics);
      setReadingsError(null);
      setReadings(nextReadings.items);
      setTotalReadings(nextReadings.totalCount);
    } catch {
      // Preserve current visible data on transient background refresh failures.
    }
  }, [userId, dateRangeError, range, selectedMeterId, fromDate, toDate, page, sortBy, sortDir]);

  useRealtimeInvalidation({
    eventTypes: [RealtimeEventTypes.ReadingIngested],
    onInvalidate: refreshMeterDataSilently,
    enabled: Boolean(userId) && !dateRangeError,
    debounceMs: 600,
  });

  const handleSortChange = (columnKey: string, direction: "asc" | "desc" | null) => {
    if (!direction) {
      updateParams({ sortBy: "readingTime", sortDir: "desc", page: 1 });
      return;
    }
    updateParams({ sortBy: columnKey, sortDir: direction, page: 1 });
  };

  const columns: Column<MeterReading>[] = [
    {
      key: "readingTime",
      header: t("endUser.billDetails.date"),
      cell: (row) => (
        <span className="num">
          {formatLocalizedDateTime(row.readingTime, undefined, i18n.language)}
        </span>
      ),
      sortable: true,
    },
    ...(meters.length > 1 && !selectedMeterId
      ? [
          {
            key: "meterNumber",
            header: t("endUser.meterData.meter"),
            cell: (row: MeterReading) => (
              <span className="font-mono text-xs">{row.meterNumber}</span>
            ),
            sortable: true,
          },
        ]
      : []),
    {
      key: "readingValue",
      header: t("endUser.meterData.meterReading"),
      cell: (row) => (
        <span className="num">
          {formatLocalizedNumber(row.readingValue, { minimumFractionDigits: 2, maximumFractionDigits: 2 }, i18n.language)}{" "}
          {t("meters.unitKwh")}
        </span>
      ),
      align: "right",
      sortable: true,
    },
    {
      key: "consumption",
      header: t("endUser.billDetails.consumption"),
      cell: (row) => (
        <span className="num">
          {row.consumption !== null
            ? `${formatLocalizedNumber(row.consumption, { minimumFractionDigits: 2, maximumFractionDigits: 2 }, i18n.language)} ${t("meters.unitKwh")}`
            : "—"}
        </span>
      ),
      align: "right",
      sortable: true,
    },
    {
      key: "notes",
      header: t("endUser.meterData.notes"),
      cell: (row) => (
        <span className="text-muted-foreground">
          {row.notes || row.source || "—"}
        </span>
      ),
      hideBelow: "md",
    },
  ];

  const series = analytics?.points ?? [];
  const hasChartData = Boolean(!dateRangeError && analytics?.hasData && series.length > 0);
  const hasFilters = Boolean(selectedMeterId || fromDate || toDate);
  const currentRangeLabel = formatChartDateRange(analytics?.from, analytics?.to, i18n.language);
  const previousRangeLabel = formatChartDateRange(
    analytics?.previousFrom,
    analytics?.previousTo,
    i18n.language,
  );
  const chartDescription = analytics
    ? [
        currentRangeLabel,
        `${formatGranularityLabel(analytics.granularity)} (${analytics.unit})`,
        previousRangeLabel ? `vs. ${previousRangeLabel}` : null,
      ]
        .filter(Boolean)
        .join(" · ")
    : t("endUser.meterData.comparisonDesc");
  const currentLegendLabel = currentRangeLabel
    ? `${t("endUser.meterData.currentPeriod")} (${currentRangeLabel})`
    : t("endUser.meterData.currentPeriod");
  const previousLegendLabel = previousRangeLabel
    ? `${t("endUser.meterData.previousPeriod")} (${previousRangeLabel})`
    : t("endUser.meterData.previousPeriod");

  return (
    <div className="space-y-6">
      <PageHeader
        eyebrow={t("endUser.bills.eyebrow")}
        title={t("endUser.meterData.title")}
        subtitle={t("endUser.meterData.subtitle")}
      />

      <ChartCard
        title={t("endUser.meterData.comparisonTitle")}
        description={chartDescription}
        controls={
          <TimeRangeToggle<ConsumptionRange>
            options={RANGE_OPTIONS}
            value={range}
            onChange={(nextRange) => updateParams({ range: nextRange, page: 1 })}
            label={t("endUser.meterData.timeRangeAria")}
          />
        }
      >
        <div className="mb-4 flex flex-wrap items-center gap-2.5 rounded-lg border border-border bg-surface px-3 py-2 text-xs text-muted-foreground">
          {meters.length > 1 && (
            <div className="flex items-center gap-2">
              <label htmlFor="meter-select" className="text-xs font-medium">
                {t("endUser.meterData.meter")}
              </label>
              <Select
                value={selectedMeterId ? String(selectedMeterId) : "all"}
                onValueChange={(value) =>
                  updateParams({
                    meterId: value === "all" ? null : value,
                    page: 1,
                  })
                }
              >
                <SelectTrigger id="meter-select" className="h-8 w-40 bg-card text-xs">
                  <SelectValue />
                </SelectTrigger>
                <SelectContent>
                  <SelectItem value="all">{t("endUser.meterData.allMeters")}</SelectItem>
                  {meters.map((meter) => (
                    <SelectItem key={meter.meterId} value={String(meter.meterId)}>
                      {meter.meterNumber}
                    </SelectItem>
                  ))}
                </SelectContent>
              </Select>
            </div>
          )}

          <CalendarDays className="size-3.5" />
          <label htmlFor="usage-from">{t("common.from")}</label>
          <Input
            id="usage-from"
            type="date"
            value={fromDate}
            onChange={(event) =>
              updateParams({ from: event.target.value || null, page: 1 })
            }
            className="h-8 w-auto text-xs"
          />
          <label htmlFor="usage-to">{t("common.to")}</label>
          <Input
            id="usage-to"
            type="date"
            value={toDate}
            onChange={(event) =>
              updateParams({ to: event.target.value || null, page: 1 })
            }
            className="h-8 w-auto text-xs"
          />
          {hasFilters && (
            <Button
              type="button"
              variant="ghost"
              size="sm"
              onClick={() =>
                updateParams({ meterId: null, from: null, to: null, page: 1 })
              }
            >
              {t("common.reset")}
            </Button>
          )}
          <div className="ml-auto flex flex-wrap items-center gap-4 text-[11.5px] text-muted-foreground">
            <span className="flex items-center gap-1.5">
              <span className="h-0.5 w-3 rounded-full bg-chart-1" />
              {currentLegendLabel}
            </span>
            <span className="flex items-center gap-1.5">
              <span className="w-3 border-t border-dashed border-chart-4" />
              {previousLegendLabel}
            </span>
          </div>
        </div>

        <div
          className="h-[300px] w-full"
          role="img"
          aria-label={t("endUser.meterData.comparisonChartAria", {
            range: t(`common.${range.toLowerCase()}`, { defaultValue: range }),
          })}
        >
          {dateRangeError ? (
            <EmptyState
              title={t("endUser.meterData.invalidDateRange")}
              description={dateRangeError}
              className="h-full"
            />
          ) : chartError ? (
            <EmptyState
              icon={AlertCircle}
              title={t("endUser.dashboard.chartUnavailable")}
              description={chartError}
              className="h-full"
            />
          ) : hasChartData ? (
            <ResponsiveContainer width="100%" height="100%">
              <LineChart data={series} margin={{ top: 8, right: 8, left: 0, bottom: 0 }}>
                <CartesianGrid stroke="var(--chart-grid)" vertical={false} />
                <XAxis
                  dataKey="label"
                  tickLine={false}
                  axisLine={false}
                  dy={6}
                  tick={{ fill: "var(--subtle-foreground)", fontSize: 11 }}
                />
                <YAxis
                  tickLine={false}
                  axisLine={false}
                  width={58}
                  unit={` ${analytics?.unit ?? "kWh"}`}
                  tick={{ fill: "var(--subtle-foreground)", fontSize: 11 }}
                />
                <Tooltip
                  content={
                    <ConsumptionTooltip
                      currentLabel={currentLegendLabel}
                      previousLabel={previousLegendLabel}
                    />
                  }
                  cursor={{ stroke: "var(--border-strong)", strokeWidth: 1 }}
                />
                <Line
                  type="monotone"
                  dataKey="previousKwh"
                  name={t("endUser.meterData.previousPeriod")}
                  stroke="var(--chart-4)"
                  strokeDasharray="5 4"
                  dot={
                    series.length === 1
                      ? { r: 3, fill: "var(--chart-4)", strokeWidth: 0 }
                      : false
                  }
                  activeDot={false}
                  strokeWidth={1.5}
                />
                <Line
                  type="monotone"
                  dataKey="currentKwh"
                  name={t("endUser.meterData.currentPeriod")}
                  stroke="var(--chart-1)"
                  dot={
                    series.length === 1
                      ? { r: 4, fill: "var(--chart-1)", strokeWidth: 0 }
                      : false
                  }
                  strokeWidth={2}
                  activeDot={{
                    r: 4,
                    fill: "var(--card)",
                    stroke: "var(--chart-1)",
                    strokeWidth: 2,
                  }}
                />
              </LineChart>
            </ResponsiveContainer>
          ) : (
            <EmptyState
              title={chartLoading ? t("endUser.dashboard.loadingConsumption") : t("endUser.dashboard.noConsumptionData")}
              description={t("endUser.meterData.noConsumptionForRange")}
              className="h-full"
            />
          )}
        </div>
      </ChartCard>

      <section className="space-y-3">
        <div className="flex items-center gap-2">
          <Gauge className="size-4 text-primary" />
          <h2 className="text-sm font-semibold text-foreground">{t("endUser.meterData.recentReadings")}</h2>
          <span className="ml-auto flex items-center gap-1 text-xs text-muted-foreground">
            <Activity className="size-3.5" />
            {t("endUser.meterData.cadenceRecords", {
              cadence: range === "Day" ? t("endUser.meterData.hourly") : t("endUser.meterData.daily"),
              count: totalReadings,
            })}
          </span>
        </div>

        {dateRangeError ? (
          <EmptyState
            icon={Gauge}
            title={t("endUser.meterData.fixDateRange")}
            description={dateRangeError}
          />
        ) : readingsError ? (
          <div className="panel">
            <EmptyState
              icon={AlertCircle}
              title={t("endUser.meterData.readingsLoadError")}
              description={readingsError}
            />
          </div>
        ) : (
          <DataTable<MeterReading>
            columns={columns}
            rows={readings}
            getRowKey={(row) => String(row.readingId)}
            loading={readingsLoading}
            sortColumn={sortBy}
            sortDirection={sortDir}
            onSortChange={handleSortChange}
            currentPage={page}
            pageSize={PAGE_SIZE}
            totalRecords={totalReadings}
            onPageChange={(nextPage) => updateParams({ page: nextPage })}
            empty={
              <EmptyState
                icon={Gauge}
                title={t("endUser.meterData.noReadingsTitle")}
                description={t("endUser.meterData.noReadingsDesc")}
              />
            }
          />
        )}
      </section>
    </div>
  );
}
