import { useCallback, useEffect, useMemo, useState } from "react";
import { useNavigate, useParams, useSearchParams } from "react-router-dom";
import { ArrowLeft, Download, FileSpreadsheet, Gauge, ShieldAlert } from "lucide-react";
import {
  Button,
  ChartCard,
  DataTable,
  EmptyState,
  PageHeader,
  Skeleton,
  StatusBadge,
  TimeRangeToggle,
  toast,
  type Column,
} from "../../../shared/components";
import { ROUTES } from "../../../app/routePaths";
import { useZone } from "../context/zoneContext";
import { MeterUsageChart } from "../components/MeterUsageChart";
import { exportMeterUsageReport } from "../services/zoneReportsService";
import {
  getMeterConsumptionSeries,
  getMeterRecentReadingsPage,
  getZoneMeterDetails,
} from "../services/zoneMeterDetailsService";
import {
  MeterAccessError,
  type MeterConsumptionPoint,
  type MeterDetailsMetadata,
  type MeterRecentReadingRow,
  type MeterUsageRange,
  type ReadingsGranularity,
} from "../types/meterDetails";

const RANGE_OPTIONS: readonly MeterUsageRange[] = [
  "Day",
  "Week",
  "Month",
  "Year",
] as const;

const READINGS_PAGE_SIZE = 10;

const DATE_FORMATTER = new Intl.DateTimeFormat("en-US", {
  month: "short",
  day: "numeric",
  year: "numeric",
});

const DATE_TIME_FORMATTER = new Intl.DateTimeFormat("en-US", {
  month: "short",
  day: "numeric",
  year: "numeric",
  hour: "2-digit",
  minute: "2-digit",
  hour12: false,
});

function formatDate(iso: string): string {
  const parsed = new Date(`${iso}T00:00:00`);
  if (Number.isNaN(parsed.getTime())) return iso;
  return DATE_FORMATTER.format(parsed);
}

function formatReadingTimestamp(
  timestamp: string,
  granularity: ReadingsGranularity,
): string {
  if (granularity === "daily") {
    return formatDate(timestamp);
  }
  const parsed = new Date(timestamp);
  if (Number.isNaN(parsed.getTime())) return timestamp;
  return DATE_TIME_FORMATTER.format(parsed);
}

export default function ZoneMeterDetailsPage() {
  const navigate = useNavigate();
  const [searchParams, setSearchParams] = useSearchParams();
  const { meterId: meterIdParam } = useParams<{ meterId: string }>();
  const {
    zoneId,
    zone,
    isLoading: isZoneLoading,
    error: zoneError,
    refresh: refreshZone,
  } = useZone();

  const parsedMeterId = Number(meterIdParam);
  const hasValidParam =
    Boolean(meterIdParam) &&
    Number.isInteger(parsedMeterId) &&
    parsedMeterId > 0;

  const [reloadTick, setReloadTick] = useState(0);
  const [exportingFormat, setExportingFormat] = useState<"csv" | "pdf" | null>(
    null,
  );

  // 1. Metadata & owner state
  const [metadata, setMetadata] = useState<MeterDetailsMetadata | null>(null);
  const [metadataError, setMetadataError] = useState<Error | null>(null);
  const [settledMetaKey, setSettledMetaKey] = useState<string | null>(null);

  // 2. Usage chart state (persisted in URL query params)
  const rawRange = searchParams.get("range");
  const range: MeterUsageRange =
    rawRange === "Day" || rawRange === "Week" || rawRange === "Month" || rawRange === "Year"
      ? rawRange
      : "Week";
  const [series, setSeries] = useState<MeterConsumptionPoint[]>([]);
  const [chartError, setChartError] = useState<string | null>(null);
  const [settledChartKey, setSettledChartKey] = useState<string | null>(null);

  // 3. Recent readings table state (persisted in URL query params)
  const parsedReadingsPage = Number(searchParams.get("page"));
  const readingsPage =
    Number.isInteger(parsedReadingsPage) && parsedReadingsPage > 0 ? parsedReadingsPage : 1;
  const [readingsRows, setReadingsRows] = useState<MeterRecentReadingRow[]>([]);
  const [readingsTotal, setReadingsTotal] = useState(0);
  const [granularity, setGranularity] = useState<ReadingsGranularity>("none");
  const [readingsError, setReadingsError] = useState<string | null>(null);
  const [settledReadingsKey, setSettledReadingsKey] = useState<string | null>(
    null,
  );

  const updateDetailParams = useCallback(
    (updates: Record<string, string | null>) => {
      const next = new URLSearchParams(searchParams);
      for (const [key, value] of Object.entries(updates)) {
        if (value) next.set(key, value);
        else next.delete(key);
      }
      if (next.toString() !== searchParams.toString()) {
        setSearchParams(next);
      }
    },
    [searchParams, setSearchParams],
  );

  const metaKey = `${parsedMeterId}-${zoneId}-${reloadTick}`;
  const isMetaLoading =
    hasValidParam && Boolean(zoneId) && settledMetaKey !== metaKey;

  useEffect(() => {
    if (!hasValidParam || !zoneId) return;
    let active = true;

    getZoneMeterDetails(parsedMeterId, zoneId)
      .then((result) => {
        if (!active) return;
        setMetadata(result);
        setMetadataError(null);
        setSettledMetaKey(metaKey);
      })
      .catch((err: unknown) => {
        if (!active) return;
        setMetadata(null);
        setMetadataError(
          err instanceof Error
            ? err
            : new Error("Failed to load meter details."),
        );
        setSettledMetaKey(metaKey);
      });

    return () => {
      active = false;
    };
  }, [hasValidParam, parsedMeterId, zoneId, metaKey]);

  const authorizedMeterId =
    metadata && metadata.meter.zoneId === zoneId
      ? metadata.meter.meterId
      : null;

  const chartKey = `${authorizedMeterId ?? "none"}-${range}-${reloadTick}`;
  const isChartLoading =
    authorizedMeterId !== null && settledChartKey !== chartKey;

  useEffect(() => {
    if (authorizedMeterId === null) return;
    let active = true;

    getMeterConsumptionSeries(authorizedMeterId, range)
      .then((points) => {
        if (!active) return;
        setSeries(points);
        setChartError(null);
        setSettledChartKey(chartKey);
      })
      .catch((err: unknown) => {
        if (!active) return;
        setSeries([]);
        setChartError(
          err instanceof Error
            ? err.message
            : "Failed to load meter consumption series.",
        );
        setSettledChartKey(chartKey);
      });

    return () => {
      active = false;
    };
  }, [authorizedMeterId, range, chartKey]);

  const readingsKey = `${authorizedMeterId ?? "none"}-${readingsPage}-${reloadTick}`;
  const isReadingsLoading =
    authorizedMeterId !== null && settledReadingsKey !== readingsKey;

  useEffect(() => {
    if (authorizedMeterId === null) return;
    let active = true;

    getMeterRecentReadingsPage(
      authorizedMeterId,
      readingsPage,
      READINGS_PAGE_SIZE,
    )
      .then((result) => {
        if (!active) return;
        setReadingsRows(result.rows);
        setReadingsTotal(result.totalRecords);
        setGranularity(result.granularity);
        setReadingsError(null);
        setSettledReadingsKey(readingsKey);
      })
      .catch((err: unknown) => {
        if (!active) return;
        setReadingsRows([]);
        setReadingsTotal(0);
        setGranularity("none");
        setReadingsError(
          err instanceof Error
            ? err.message
            : "Failed to load recent meter readings.",
        );
        setSettledReadingsKey(readingsKey);
      });

    return () => {
      active = false;
    };
  }, [authorizedMeterId, readingsPage, readingsKey]);

  const readingColumns = useMemo<Column<MeterRecentReadingRow>[]>(
    () => [
      {
        key: "timestamp",
        header: granularity === "daily" ? "Reading Date" : "Reading Date & Time",
        cell: (row) => (
          <div className="flex items-center gap-2">
            <span className="num font-medium text-foreground">
              {formatReadingTimestamp(row.timestamp, granularity)}
            </span>
            {row.isPartial && (
              <span className="rounded-full bg-warning-soft px-2 py-0.5 text-[10px] font-medium text-warning">
                Partial
              </span>
            )}
          </div>
        ),
      },
      {
        key: "readingValue",
        header: "Meter Reading",
        align: "right",
        cell: (row) =>
          row.readingValue !== null ? (
            <span className="num font-medium text-foreground">
              {row.readingValue.toLocaleString(undefined, {
                minimumFractionDigits: 2,
                maximumFractionDigits: 2,
              })}{" "}
              <span className="text-xs font-normal text-muted-foreground">
                kWh
              </span>
            </span>
          ) : (
            <span className="text-muted-foreground">—</span>
          ),
      },
      {
        key: "consumption",
        header: "Consumption",
        align: "right",
        cell: (row) =>
          row.consumption !== null ? (
            <span className="num font-medium text-foreground">
              {row.consumption.toLocaleString(undefined, {
                minimumFractionDigits: 2,
                maximumFractionDigits: 2,
              })}{" "}
              <span className="text-xs font-normal text-muted-foreground">
                kWh
              </span>
            </span>
          ) : (
            <span className="text-muted-foreground">—</span>
          ),
      },
      {
        key: "notes",
        header: "Notes",
        hideBelow: "md",
        cell: (row) => (
          <span className="text-xs text-muted-foreground">{row.notes}</span>
        ),
      },
    ],
    [granularity],
  );

  const backButton = (
    <Button
      variant="outline"
      size="sm"
      onClick={() => navigate(ROUTES.ZONE.METERS)}
    >
      <ArrowLeft className="mr-1.5 size-3.5" />
      Back to Meter Management
    </Button>
  );

  // Invalid route parameter state
  if (!hasValidParam) {
    return (
      <div className="space-y-6">
        <PageHeader
          eyebrow={
            zone
              ? `${zone.zoneName} Zone · ${zone.pincode}`
              : "Zone Administration"
          }
          title="Meter Details"
          subtitle="Inspect smart meter telemetry, ownership, and reading history."
          actions={backButton}
        />
        <div className="panel">
          <EmptyState
            icon={ShieldAlert}
            title="Invalid meter identifier"
            description={`"${meterIdParam ?? ""}" is not a valid numeric meter identifier.`}
            action={backButton}
          />
        </div>
      </div>
    );
  }

  const isAccessBlocked = metadataError instanceof MeterAccessError;
  const meter = metadata?.meter ?? null;
  const owner = metadata?.owner ?? null;
  const hasPartialBucket = series.some((point) => point.isPartial);
  const isDeactivated = meter?.status === "Deactivated";

  const handleExportMeterReport = async (format: "csv" | "pdf") => {
    if (!authorizedMeterId) return;
    setExportingFormat(format);
    try {
      await exportMeterUsageReport({ meterId: authorizedMeterId, format });
      toast.success(`Meter report exported as ${format.toUpperCase()}.`);
    } catch (err: unknown) {
      toast.error(
        err instanceof Error
          ? err.message
          : `Failed to export meter ${format.toUpperCase()} report.`,
      );
    } finally {
      setExportingFormat(null);
    }
  };

  return (
    <div className="space-y-6">
      <PageHeader
        eyebrow={
          zone
            ? `${zone.zoneName} Zone · ${zone.pincode}`
            : "Zone Administration"
        }
        title={meter ? `Meter ${meter.meterNumber}` : "Meter Details"}
        subtitle={
          meter
            ? `${meter.tariffCategory} smart meter assigned to ${owner?.fullName ?? `Customer #${meter.ownerUserId}`}.`
            : "Inspect smart meter telemetry, ownership, and reading history."
        }
        actions={
          <div className="flex flex-wrap items-center gap-2">
            {meter && (
              <>
                <Button
                  variant="outline"
                  size="sm"
                  disabled={exportingFormat !== null}
                  onClick={() => handleExportMeterReport("csv")}
                >
                  <FileSpreadsheet className="mr-1.5 size-3.5" />
                  {exportingFormat === "csv" ? "Exporting..." : "Export CSV"}
                </Button>
                <Button
                  variant="outline"
                  size="sm"
                  disabled={exportingFormat !== null}
                  onClick={() => handleExportMeterReport("pdf")}
                >
                  <Download className="mr-1.5 size-3.5" />
                  {exportingFormat === "pdf" ? "Exporting..." : "Export PDF"}
                </Button>
              </>
            )}
            {backButton}
          </div>
        }
      />

      {(zoneError || (metadataError && !isAccessBlocked)) && (
        <div className="panel flex flex-wrap items-center justify-between gap-4 border-destructive/30 bg-destructive-soft/40 p-4">
          <div>
            <p className="text-sm font-medium text-foreground">
              Unable to load Meter Details
            </p>
            <p className="mt-0.5 text-xs text-muted-foreground">
              {zoneError ?? metadataError?.message}
            </p>
          </div>
          <Button
            variant="outline"
            size="sm"
            onClick={() => {
              refreshZone();
              setReloadTick((t) => t + 1);
            }}
          >
            Retry
          </Button>
        </div>
      )}

      {isAccessBlocked && (
        <div className="panel">
          <EmptyState
            icon={ShieldAlert}
            title={
              metadataError.code === "OUT_OF_ZONE"
                ? "Meter outside current zone"
                : "Meter not found"
            }
            description={metadataError.message}
            action={backButton}
          />
        </div>
      )}

      {(isZoneLoading || isMetaLoading) && !meter && !metadataError && (
        <div className="space-y-4">
          <Skeleton className="h-[180px] rounded-2xl" />
          <Skeleton className="h-[380px] rounded-2xl" />
          <Skeleton className="h-[320px] rounded-2xl" />
        </div>
      )}

      {meter && (
        <>
          {/* Meter Information Summary */}
          <section className="panel p-5 sm:p-6" aria-label="Meter information">
            <div className="mb-4 flex flex-wrap items-center justify-between gap-3 border-b border-border pb-4">
              <div>
                <p className="eyebrow text-muted-foreground">Meter Profile</p>
                <h2 className="mt-1 font-mono text-lg font-semibold text-foreground">
                  {meter.meterNumber}
                </h2>
              </div>
              <StatusBadge status={meter.status} size="md" />
            </div>

            <dl className="grid grid-cols-1 gap-4 sm:grid-cols-2 lg:grid-cols-3">
              <div>
                <dt className="text-xs font-medium text-muted-foreground">
                  Meter ID
                </dt>
                <dd className="mt-1 font-mono text-sm font-medium text-foreground">
                  {meter.meterNumber}
                </dd>
              </div>

              <div>
                <dt className="text-xs font-medium text-muted-foreground">
                  Owner
                </dt>
                <dd className="mt-1 text-sm font-medium text-foreground">
                  {owner?.fullName ?? `Customer #${meter.ownerUserId}`}
                </dd>
              </div>

              <div>
                <dt className="text-xs font-medium text-muted-foreground">
                  Tariff Category
                </dt>
                <dd className="mt-1 text-sm font-medium text-foreground">
                  {meter.tariffCategory}
                </dd>
              </div>

              <div>
                <dt className="text-xs font-medium text-muted-foreground">
                  Installed Date
                </dt>
                <dd className="mt-1 num text-sm font-medium text-foreground">
                  {formatDate(meter.installedDate)}
                </dd>
              </div>

              <div>
                <dt className="text-xs font-medium text-muted-foreground">
                  Last Reading
                </dt>
                <dd className="mt-1 num text-sm font-semibold text-foreground">
                  {meter.lastReading.toLocaleString(undefined, {
                    minimumFractionDigits: 2,
                    maximumFractionDigits: 2,
                  })}{" "}
                  <span className="text-xs font-normal text-muted-foreground">
                    kWh
                  </span>
                </dd>
              </div>

              <div>
                <dt className="text-xs font-medium text-muted-foreground">
                  Installation Address
                </dt>
                <dd className="mt-1 text-sm text-foreground">{meter.address}</dd>
              </div>
            </dl>
          </section>

          {/* Usage Chart */}
          <ChartCard
            title="Energy Usage"
            description={
              isDeactivated
                ? `Meter ${meter.meterNumber} is currently deactivated; series reflects recorded historical values.`
                : `Meter-level consumption for ${meter.meterNumber} (${range} view).`
            }
            controls={
              <TimeRangeToggle<MeterUsageRange>
                options={RANGE_OPTIONS}
                value={range}
                onChange={(nextRange) =>
                  updateDetailParams({ range: nextRange === "Week" ? null : nextRange })
                }
                label="Meter usage time range"
              />
            }
            footer={
              <p className="text-xs text-muted-foreground">
                Source: meter-scoped{" "}
                <span className="font-mono text-[11px]">consumptionSeries</span>{" "}
                ({range}).
                {hasPartialBucket &&
                  " Includes partial readings for the active period."}
                {isDeactivated && " Meter is deactivated."}
              </p>
            }
          >
            {chartError ? (
              <div className="flex flex-wrap items-center justify-between gap-3 rounded-xl border border-destructive/30 bg-destructive-soft/40 p-4">
                <p className="text-xs text-foreground">{chartError}</p>
                <Button
                  variant="outline"
                  size="sm"
                  onClick={() => setReloadTick((t) => t + 1)}
                >
                  Retry
                </Button>
              </div>
            ) : isChartLoading ? (
              <Skeleton className="h-[300px] w-full rounded-xl" />
            ) : (
              <MeterUsageChart data={series} />
            )}
          </ChartCard>

          {/* Recent Readings Table */}
          <section className="space-y-3" aria-label="Recent readings">
            <div className="flex flex-wrap items-baseline justify-between gap-2">
              <div>
                <h2 className="text-sm font-semibold text-foreground">
                  Recent Readings
                </h2>
                <p className="text-xs text-muted-foreground">
                  {granularity === "hourly"
                    ? "Showing hourly smart meter telemetry, most recent first."
                    : granularity === "daily"
                      ? "Hourly telemetry unavailable; showing historical daily readings, most recent first."
                      : "Most recent recorded meter readings."}
                </p>
              </div>
              {granularity !== "none" && (
                <span className="rounded-full border border-border bg-surface px-2.5 py-0.5 text-[11px] font-medium text-muted-foreground">
                  {granularity === "hourly"
                    ? "Hourly granularity"
                    : "Daily granularity"}
                </span>
              )}
            </div>

            {readingsError && (
              <div className="panel flex flex-wrap items-center justify-between gap-3 border-destructive/30 bg-destructive-soft/40 p-4">
                <p className="text-xs text-foreground">{readingsError}</p>
                <Button
                  variant="outline"
                  size="sm"
                  onClick={() => setReloadTick((t) => t + 1)}
                >
                  Retry
                </Button>
              </div>
            )}

            <DataTable<MeterRecentReadingRow>
              columns={readingColumns}
              rows={readingsRows}
              getRowKey={(row) => row.id}
              loading={isReadingsLoading}
              loadingRowCount={READINGS_PAGE_SIZE}
              currentPage={readingsPage}
              pageSize={READINGS_PAGE_SIZE}
              totalRecords={readingsTotal}
              onPageChange={(nextPage) =>
                updateDetailParams({ page: nextPage > 1 ? String(nextPage) : null })
              }
              empty={
                <EmptyState
                  icon={Gauge}
                  title="No readings available"
                  description="No hourly or daily readings have been recorded for this meter."
                />
              }
            />
          </section>
        </>
      )}
    </div>
  );
}
