import { useCallback, useEffect, useState } from "react";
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
            : "Failed to load zone dashboard metrics.",
        );
      })
      .finally(() => {
        if (!active) return;
        setSettledKey(fetchKey);
      });

    return () => {
      active = false;
    };
  }, [zoneId, fetchKey]);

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
            : "Failed to load zone consumption series.",
        );
      })
      .finally(() => {
        if (!active) return;
        setSettledSeriesKey(seriesFetchKey);
      });

    return () => {
      active = false;
    };
  }, [zoneId, range, seriesFetchKey]);

  const combinedError = zoneError ?? error;
  const loading = isZoneLoading || (Boolean(zoneId) && settledKey !== fetchKey);
  const seriesLoading = Boolean(zoneId) && settledSeriesKey !== seriesFetchKey;

  const chartData = seriesResult?.points ?? [];
  const hasChartData = Boolean(seriesResult?.hasData && chartData.length > 0);
  const rangeDescriptor: Record<ZoneDashboardRange, string> = {
    Day: "Daily zone consumption vs prior day",
    Week: "Daily zone consumption vs previous week",
    Month: "Weekly zone consumption vs previous month",
    Year: "Monthly zone consumption vs previous year",
  };
  const chartDescription = seriesResult?.periodLabel
    ? `${rangeDescriptor[range]} (${seriesResult.periodLabel}).`
    : `${rangeDescriptor[range]}.`;

  const deltaPercent = data?.metrics.usageDeltaPercent ?? null;
  const formattedDelta =
    deltaPercent !== null
      ? `${deltaPercent >= 0 ? "+" : ""}${deltaPercent}%`
      : null;
  const deltaLabel = data?.metrics.comparisonPeriodLabel
    ? `vs ${data.metrics.comparisonPeriodLabel}`
    : "vs prior period";

  const hasPartialBucket = chartData.some((point) => point.isPartial);

  return (
    <div className="space-y-6">
      <PageHeader
        eyebrow={
          zone ? `${zone.zoneName} Zone · ${zone.pincode}` : "Zone Administration"
        }
        title="Zone Dashboard"
        subtitle="Monitor active smart meters, zone consumption trends, and pending operational alerts."
        actions={
          <>
            <Button
              variant="outline"
              size="sm"
              onClick={() => navigate(ROUTES.ZONE.REPORTS)}
            >
              <FileBarChart className="mr-1.5 size-3.5" />
              Generate Report
            </Button>
            <Button
              size="sm"
              onClick={() =>
                navigate(ROUTES.ZONE.METERS, { state: { openAddMeter: true } })
              }
            >
              <Plus className="mr-1.5 size-3.5" />
              Add Meter
            </Button>
          </>
        }
      />

      {combinedError && (
        <div className="panel flex flex-wrap items-center justify-between gap-4 border-destructive/30 bg-destructive-soft/40 p-4">
          <div>
            <p className="text-sm font-medium text-foreground">
              Unable to load Zone Dashboard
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
            Retry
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
              label="Active Meters"
              value={data.metrics.activeMeters}
              icon={Gauge}
              caption={`${data.metrics.totalMeters} total in zone · ${data.metrics.deactivatedMeters} deactivated`}
            />

            <StatCard
              label="Average Usage"
              value={
                data.metrics.currentPeriodLabel === "Unavailable"
                  ? "—"
                  : data.metrics.currentAvgPerMeterKwh.toFixed(1)
              }
              unit={
                data.metrics.currentPeriodLabel === "Unavailable"
                  ? undefined
                  : "kWh / meter"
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
                  ? "No consumption data available"
                  : `${data.metrics.isCurrentMonthPartial ? "Partial month" : "Period"}: ${data.metrics.currentPeriodLabel} · ${data.metrics.currentTotalKwh.toLocaleString()} kWh total`
              }
            />

            <StatCard
              label="Pending Alerts"
              value={data.metrics.pendingAlerts}
              icon={ShieldAlert}
              tone={data.metrics.pendingAlerts > 0 ? "alert" : "default"}
              caption={`${data.metrics.openAlerts} open · ${data.metrics.acknowledgedAlerts} acknowledged`}
            />
          </div>

          <ChartCard
            title="Zone Consumption"
            description={chartDescription}
            controls={
              <TimeRangeToggle<ZoneDashboardRange>
                options={RANGE_OPTIONS}
                value={range}
                onChange={handleRangeChange}
                label="Zone consumption time range"
              />
            }
            footer={
              <p className="text-xs text-muted-foreground">
                Zone-scoped{" "}
                <span className="font-mono text-[11px]">
                  {range.toLowerCase()}
                </span>{" "}
                consumption aggregate for {zone?.zoneName ?? "assigned"} zone
                {data.latestDate ? ` through ${data.latestDate}` : ""}.
                {hasPartialBucket &&
                  " Includes partial readings for the current period."}
              </p>
            }
          >
            {seriesLoading ? (
              <Skeleton className="h-[300px] w-full rounded-xl" />
            ) : seriesError ? (
              <div className="flex flex-wrap items-center justify-between gap-4 rounded-xl border border-destructive/30 bg-destructive-soft/40 p-4">
                <div>
                  <p className="text-sm font-medium text-foreground">
                    Consumption chart unavailable
                  </p>
                  <p className="mt-0.5 text-xs text-muted-foreground">
                    {seriesError}
                  </p>
                </div>
                <Button variant="outline" size="sm" onClick={loadDashboard}>
                  Retry
                </Button>
              </div>
            ) : hasChartData ? (
              <ZoneConsumptionChart data={chartData} />
            ) : (
              <EmptyState
                icon={Zap}
                title={`No consumption data for ${range}`}
                description="No zone consumption readings were recorded for the selected time range."
              />
            )}
          </ChartCard>
        </>
      ) : null}
    </div>
  );
}
