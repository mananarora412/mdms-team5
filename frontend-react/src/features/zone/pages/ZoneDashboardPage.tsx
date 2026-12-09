import { useCallback, useEffect, useState } from "react";
import { useTranslation } from "react-i18next";
import { useNavigate, useSearchParams } from "react-router-dom";
import { FileBarChart, Gauge, Plus, ShieldAlert, Zap } from "lucide-react";
import {
  Button,
  ChartCard,
  EmptyState,
  PageHeader,
  Skeleton,
  StatCard,
  TimeRangeToggle,
} from "../../../shared/components";
import { ROUTES } from "../../../app/routePaths";
import { formatLocalizedNumber } from "../../../shared/i18n/format";
import { formatLocalizedDateTime } from "../../../shared/i18n/format";
import { formatChartDateRange } from "../../../shared/utils/chartContext";
import { useRealtimeInvalidation } from "../../../shared/realtime/useRealtimeInvalidation";
import { RealtimeEventTypes } from "../../../shared/types/realtime";
import { useZone } from "../context/zoneContext";
import {
  getZoneConsumptionAnalytics,
  getZoneDashboardData,
} from "../services/zoneDashboardService";
import type {
  ZoneConsumptionSeriesResult,
  ZoneDashboardData,
  ZoneDashboardRange,
} from "../types/dashboard";
import { ZoneConsumptionChart } from "../components/ZoneConsumptionChart";

const RANGE_OPTIONS: readonly ZoneDashboardRange[] = [
  "Day",
  "Week",
  "Month",
  "Year",
] as const;

function parseRange(value: string | null): ZoneDashboardRange {
  const matched = RANGE_OPTIONS.find(
    (option) => option.toLowerCase() === value?.trim().toLowerCase(),
  );
  return matched ?? "Week";
}

export default function ZoneDashboardPage() {
  const { t, i18n } = useTranslation();
  const navigate = useNavigate();
  const [searchParams, setSearchParams] = useSearchParams();
  const {
    zoneId,
    zone,
    isLoading: isZoneLoading,
    error: zoneError,
    refresh: refreshZone,
  } = useZone();

  const range = parseRange(searchParams.get("range"));
  const [data, setData] = useState<ZoneDashboardData | null>(null);
  const [settledKey, setSettledKey] = useState<string | null>(null);
  const [reloadTick, setReloadTick] = useState<number>(0);
  const [error, setError] = useState<string | null>(null);

  const [seriesResult, setSeriesResult] =
    useState<ZoneConsumptionSeriesResult | null>(null);
  const [settledSeriesKey, setSettledSeriesKey] = useState<string | null>(null);
  const [seriesError, setSeriesError] = useState<string | null>(null);

  const fetchKey = `${zoneId}-${reloadTick}`;
  const seriesFetchKey = `${zoneId}-${range}-${reloadTick}`;

  const loadDashboard = useCallback(() => {
    if (!zoneId) return;
    setError(null);
    setSeriesError(null);
    setReloadTick((t) => t + 1);
  }, [zoneId, setError, setSeriesError, setReloadTick]);

  useRealtimeInvalidation({
    eventTypes: [
      RealtimeEventTypes.ReadingIngested,
      RealtimeEventTypes.AlertCreated,
      RealtimeEventTypes.AlertLifecycleChanged,
      RealtimeEventTypes.BillGenerated,
      RealtimeEventTypes.BillOverdue,
    ],
    onInvalidate: loadDashboard,
    enabled: Boolean(zoneId),
  });

  const handleRangeChange = useCallback(
    (nextRange: ZoneDashboardRange) => {
      const next = new URLSearchParams(searchParams);
      if (nextRange === "Week") {
        next.delete("range");
      } else {
        next.set("range", nextRange);
      }
      setSearchParams(next, { replace: true });
    },
    [searchParams, setSearchParams],
  );

  useEffect(() => {
    if (!zoneId) return;
    let active = true;
    getZoneDashboardData(zoneId)
      .then((result) => {
        if (!active) return;
        setError(null);
        setData(result);
      })
      .catch((err: unknown) => {
        if (!active) return;
        setError(
          err instanceof Error
            ? err.message
            : t("zone.dashboard.loadError"),
        );
      })
      .finally(() => {
        if (!active) return;
        setSettledKey(fetchKey);
      });

    return () => {
      active = false;
    };
  }, [zoneId, fetchKey, t]);

  useEffect(() => {
    if (!zoneId) return;
    let active = true;
    getZoneConsumptionAnalytics(zoneId, range)
      .then((result) => {
        if (!active) return;
        setSeriesError(null);
        setSeriesResult(result);
      })
      .catch((err: unknown) => {
        if (!active) return;
        setSeriesResult(null);
        setSeriesError(
          err instanceof Error
            ? err.message
            : t("zone.dashboard.seriesLoadError"),
        );
      })
      .finally(() => {
        if (!active) return;
        setSettledSeriesKey(seriesFetchKey);
      });

    return () => {
      active = false;
    };
  }, [zoneId, range, seriesFetchKey, t]);

  const combinedError = zoneError ?? error;
  const loading = isZoneLoading || (Boolean(zoneId) && settledKey !== fetchKey);
  const seriesLoading = Boolean(zoneId) && settledSeriesKey !== seriesFetchKey;

  const chartData = seriesResult?.points ?? [];
  const hasChartData = Boolean(seriesResult?.hasData && chartData.length > 0);
  const chartDescription = t("zone.dashboard.chartSubtitle", {
    period: t(`common.${range.toLowerCase()}`, { defaultValue: range }),
    unit: seriesResult?.unit ?? t("meters.unitKwh"),
  });

  const deltaPercent = data?.metrics.usageDeltaPercent ?? null;
  const formattedDelta =
    deltaPercent !== null
      ? `${deltaPercent >= 0 ? "+" : ""}${formatLocalizedNumber(deltaPercent, undefined, i18n.language)}%`
      : null;
  const deltaLabel = data?.metrics.comparisonPeriodLabel
    ? t("zone.dashboard.vsPeriod", { period: data.metrics.comparisonPeriodLabel })
    : t("zone.dashboard.vsPriorPeriod");

  return (
    <div className="space-y-6">
      <PageHeader
        eyebrow={
          zone
            ? t("zone.dashboard.zoneEyebrow", { zone: zone.zoneName, pincode: zone.pincode })
            : t("roles.zone-admin.subtitle")
        }
        title={t("pages.zoneDashboard")}
        subtitle={t("zone.dashboard.subtitle")}
        actions={
          <>
            <Button
              variant="outline"
              size="sm"
              onClick={() => navigate(ROUTES.ZONE.REPORTS)}
            >
              <FileBarChart className="mr-1.5 size-3.5" />
              {t("zone.dashboard.generateReport")}
            </Button>
            <Button
              size="sm"
              onClick={() =>
                navigate(ROUTES.ZONE.METERS, { state: { openAddMeter: true } })
              }
            >
              <Plus className="mr-1.5 size-3.5" />
              {t("zone.dashboard.addMeter")}
            </Button>
          </>
        }
      />

      {combinedError && (
        <div className="panel flex flex-wrap items-center justify-between gap-4 border-destructive/30 bg-destructive-soft/40 p-4">
          <div>
            <p className="text-sm font-medium text-foreground">
              {t("zone.dashboard.unableToLoad")}
            </p>
            <p className="mt-0.5 text-xs text-muted-foreground">
              {combinedError}
            </p>
          </div>
          <Button
            variant="outline"
            size="sm"
            onClick={() => {
              refreshZone();
              loadDashboard();
            }}
          >
            {t("common.retry")}
          </Button>
        </div>
      )}

      {loading && !data ? (
        <div className="space-y-4">
          <div className="grid grid-cols-1 gap-4 md:grid-cols-3">
            <Skeleton className="h-[132px] rounded-2xl" />
            <Skeleton className="h-[132px] rounded-2xl" />
            <Skeleton className="h-[132px] rounded-2xl" />
          </div>
          <Skeleton className="h-[380px] rounded-2xl" />
        </div>
      ) : data ? (
        <>
          <div className="grid grid-cols-1 gap-4 md:grid-cols-3">
            <StatCard
              label={t("zone.dashboard.activeMeters")}
              value={formatLocalizedNumber(data.metrics.activeMeters, undefined, i18n.language)}
              icon={Gauge}
              caption={t("zone.dashboard.activeMetersCaption", {
                active: formatLocalizedNumber(data.metrics.activeMeters, undefined, i18n.language),
                total: formatLocalizedNumber(data.metrics.totalMeters, undefined, i18n.language),
                deactivated: formatLocalizedNumber(data.metrics.deactivatedMeters, undefined, i18n.language),
              })}
            />

            <StatCard
              label={t("zone.dashboard.averageUsage")}
              value={
                data.metrics.currentPeriodLabel === "Unavailable"
                  ? "—"
                  : formatLocalizedNumber(
                      data.metrics.currentAvgPerMeterKwh,
                      { minimumFractionDigits: 1, maximumFractionDigits: 1 },
                      i18n.language,
                    )
              }
              unit={
                data.metrics.currentPeriodLabel === "Unavailable"
                  ? undefined
                  : t("zone.dashboard.kwhPerMeter")
              }
              icon={Zap}
              delta={
                formattedDelta !== null && deltaPercent !== null
                  ? {
                      value: formattedDelta,
                      direction: deltaPercent >= 0 ? "up" : "down",
                      label: deltaLabel,
                    }
                  : undefined
              }
              caption={
                data.metrics.currentPeriodLabel === "Unavailable"
                  ? t("zone.dashboard.noConsumptionAvailable")
                  : t(
                      data.metrics.isCurrentMonthPartial
                        ? "zone.dashboard.partialMonthCaption"
                        : "zone.dashboard.periodCaption",
                      {
                        period: data.metrics.currentPeriodLabel,
                        total: formatLocalizedNumber(data.metrics.currentTotalKwh, undefined, i18n.language),
                      },
                    )
              }
            />

            <StatCard
              label={t("zone.dashboard.pendingAlerts")}
              value={formatLocalizedNumber(data.metrics.pendingAlerts, undefined, i18n.language)}
              icon={ShieldAlert}
              tone={data.metrics.pendingAlerts > 0 ? "alert" : "default"}
              caption={t("zone.dashboard.pendingAlertsCaption", {
                open: formatLocalizedNumber(data.metrics.openAlerts, undefined, i18n.language),
                acknowledged: formatLocalizedNumber(data.metrics.acknowledgedAlerts, undefined, i18n.language),
                critical: formatLocalizedNumber(data.metrics.criticalPendingAlerts, undefined, i18n.language),
              })}
            />
          </div>

          <ChartCard
            title={t("zone.dashboard.zoneConsumption")}
            description={chartDescription}
            controls={
              <TimeRangeToggle<ZoneDashboardRange>
                options={RANGE_OPTIONS}
                value={range}
                onChange={handleRangeChange}
                label={t("zone.dashboard.timeRangeAria")}
              />
            }
          >
            {seriesLoading ? (
              <Skeleton className="h-[300px] w-full rounded-xl" />
            ) : seriesError ? (
              <div className="flex flex-wrap items-center justify-between gap-4 rounded-xl border border-destructive/30 bg-destructive-soft/40 p-4">
                <div>
                  <p className="text-sm font-medium text-foreground">
                    {t("endUser.dashboard.chartUnavailable")}
                  </p>
                  <p className="mt-0.5 text-xs text-muted-foreground">
                    {seriesError}
                  </p>
                </div>
                <Button variant="outline" size="sm" onClick={loadDashboard}>
                  {t("common.retry")}
                </Button>
              </div>
            ) : hasChartData ? (
              <ZoneConsumptionChart
                data={chartData}
                currentLabel={formatChartDateRange(seriesResult?.from, seriesResult?.to, i18n.language)
                  ? `${t("common.current")} (${formatChartDateRange(seriesResult?.from, seriesResult?.to, i18n.language)})`
                  : undefined}
                previousLabel={formatChartDateRange(seriesResult?.previousFrom, seriesResult?.previousTo, i18n.language)
                  ? `${t("common.previous")} (${formatChartDateRange(seriesResult?.previousFrom, seriesResult?.previousTo, i18n.language)})`
                  : undefined}
              />
            ) : (
              <EmptyState
                icon={Zap}
                title={t("zone.dashboard.noDataForRange", {
                  range: t(`common.${range.toLowerCase()}`, { defaultValue: range }),
                })}
                description={t("zone.dashboard.noDataForRangeDesc")}
              />
            )}
          </ChartCard>
          {data.latestReadingAt && (
            <p className="text-xs text-muted-foreground" role="status" aria-live="polite">
              {t("zone.dashboard.lastSynced", {
                time: formatLocalizedDateTime(data.latestReadingAt, undefined, i18n.language),
              })}
            </p>
          )}
        </>
      ) : null}
    </div>
  );
}
