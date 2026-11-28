import { useCallback, useEffect, useState } from "react";
import { useNavigate } from "react-router-dom";
import { FileBarChart, Gauge, Plus, ShieldAlert, Zap } from "lucide-react";
import {
  Button,
  ChartCard,
  PageHeader,
  Skeleton,
  StatCard,
  TimeRangeToggle,
} from "../../../shared/components";
import { ROUTES } from "../../../app/routePaths";
import { useZone } from "../context/zoneContext";
import { getZoneDashboardData } from "../services/zoneDashboardService";
import type {
  ZoneDashboardData,
  ZoneDashboardRange,
} from "../types/dashboard";
import { ZoneConsumptionChart } from "../components/ZoneConsumptionChart";

const RANGE_OPTIONS: readonly ZoneDashboardRange[] = ["Week", "Month"] as const;

export default function ZoneDashboardPage() {
  const navigate = useNavigate();
  const {
    zoneId,
    zone,
    isLoading: isZoneLoading,
    error: zoneError,
    refresh: refreshZone,
  } = useZone();

  const [range, setRange] = useState<ZoneDashboardRange>("Week");
  const [data, setData] = useState<ZoneDashboardData | null>(null);
  const [isLoading, setIsLoading] = useState<boolean>(true);
  const [error, setError] = useState<string | null>(null);

  const loadDashboard = useCallback(() => {
    setIsLoading(true);
    setError(null);
    getZoneDashboardData(zoneId)
      .then((result) => {
        setData(result);
      })
      .catch((err: unknown) => {
        setError(
          err instanceof Error
            ? err.message
            : "Failed to load zone dashboard metrics.",
        );
      })
      .finally(() => {
        setIsLoading(false);
      });
  }, [zoneId]);

  useEffect(() => {
    let active = true;
    getZoneDashboardData(zoneId)
      .then((result) => {
        if (!active) return;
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
        setIsLoading(false);
      });

    return () => {
      active = false;
    };
  }, [zoneId]);

  const combinedError = zoneError ?? error;
  const loading = isZoneLoading || isLoading;

  const chartData =
    range === "Week"
      ? (data?.weeklySeries ?? [])
      : (data?.monthlySeries ?? []);

  const chartDescription =
    range === "Week"
      ? data?.weeklyRangeLabel
        ? `Daily zone consumption (${data.weeklyRangeLabel}) vs previous week.`
        : "Daily zone consumption vs previous week."
      : data?.monthlyRangeLabel
        ? `Weekly zone consumption (${data.monthlyRangeLabel}) vs previous month.`
        : "Weekly zone consumption vs previous month.";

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
                onChange={setRange}
                label="Zone consumption time range"
              />
            }
            footer={
              <p className="text-xs text-muted-foreground">
                Zone-scoped <span className="font-mono text-[11px]">consumptionSeries</span> for{" "}
                {zone?.zoneName ?? "assigned"} zone
                {data.latestDate ? ` through ${data.latestDate}` : ""}.
                {hasPartialBucket &&
                  " Includes partial readings for the current period."}
              </p>
            }
          >
            <ZoneConsumptionChart data={chartData} />
          </ChartCard>
        </>
      ) : null}
    </div>
  );
}
