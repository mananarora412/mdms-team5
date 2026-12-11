import { useCallback, useEffect, useMemo, useState } from "react";
import { useTranslation } from "react-i18next";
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
import { PermissionButton } from "../../../shared/components/PermissionButton";
import { formatLocalizedDate, formatLocalizedDateTime, formatLocalizedNumber } from "../../../shared/i18n/format";
import { formatChartDateRange, formatGranularityLabel } from "../../../shared/utils/chartContext";
import { ROUTES } from "../../../app/routePaths";
import { useZone } from "../context/zoneContext";
import { useRealtimeInvalidation } from "../../../shared/realtime/useRealtimeInvalidation";
import { RealtimeEventTypes } from "../../../shared/types/realtime";
import { MeterUsageChart } from "../components/MeterUsageChart";
import { exportMeterUsageReport } from "../services/zoneReportsService";
import {
  getMeterConsumptionSeries,
  getMeterRecentReadingsPage,
  getZoneMeterDetails,
} from "../services/zoneMeterDetailsService";
import {
  MeterAccessError,
  type MeterConsumptionSeries,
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

function formatDate(iso: string, language: string): string {
  return formatLocalizedDate(
    `${iso}T00:00:00`,
    {
      month: "short",
      day: "numeric",
      year: "numeric",
    },
    language,
  );
}

function formatReadingTimestamp(
  timestamp: string,
  granularity: ReadingsGranularity,
  language: string,
): string {
  if (granularity === "daily") {
    return formatDate(timestamp, language);
  }
  return formatLocalizedDateTime(
    timestamp,
    {
      month: "short",
      day: "numeric",
      year: "numeric",
      hour: "2-digit",
      minute: "2-digit",
      hour12: false,
    },
    language,
  );
}

export default function ZoneMeterDetailsPage() {
  const { t, i18n } = useTranslation();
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
  const refreshMeterData = useCallback(() => {
    setReloadTick((tick) => tick + 1);
  }, []);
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
  const [series, setSeries] = useState<MeterConsumptionSeries | null>(null);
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
            : new Error(t("zone.meterDetails.loadMetaError")),
        );
        setSettledMetaKey(metaKey);
      });

    return () => {
      active = false;
    };
  }, [hasValidParam, parsedMeterId, zoneId, metaKey, t]);

  const authorizedMeterId =
    metadata && metadata.meter.zoneId === zoneId
      ? metadata.meter.meterId
      : null;

  useRealtimeInvalidation({
    eventTypes: [RealtimeEventTypes.ReadingIngested],
    onInvalidate: refreshMeterData,
    enabled: authorizedMeterId !== null,
  });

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
        setSeries(null);
        setChartError(
          err instanceof Error
            ? err.message
            : t("zone.meterDetails.loadChartError"),
        );
        setSettledChartKey(chartKey);
      });

    return () => {
      active = false;
    };
  }, [authorizedMeterId, range, chartKey, t]);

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
            : t("zone.meterDetails.loadReadingsError"),
        );
        setSettledReadingsKey(readingsKey);
      });

    return () => {
      active = false;
    };
  }, [authorizedMeterId, readingsPage, readingsKey, t]);

  const readingColumns = useMemo<Column<MeterRecentReadingRow>[]>(
    () => [
      {
        key: "timestamp",
        header: granularity === "daily" ? t("zone.meterDetails.readingDate") : t("zone.meterDetails.readingDateTime"),
        cell: (row) => (
          <div className="flex items-center gap-2">
            <span className="num font-medium text-foreground">
              {formatReadingTimestamp(row.timestamp, granularity, i18n.language)}
            </span>
            {row.isPartial && (
              <span className="rounded-full bg-warning-soft px-2 py-0.5 text-[10px] font-medium text-warning">
                {t("zone.meterDetails.partial")}
              </span>
            )}
          </div>
        ),
      },
      {
        key: "readingValue",
        header: t("endUser.meterData.meterReading"),
        align: "right",
        cell: (row) =>
          row.readingValue !== null ? (
            <span className="num font-medium text-foreground">
              {formatLocalizedNumber(
                row.readingValue,
                { minimumFractionDigits: 2, maximumFractionDigits: 2 },
                i18n.language,
              )}{" "}
              <span className="text-xs font-normal text-muted-foreground">
                {t("meters.unitKwh")}
              </span>
            </span>
          ) : (
            <span className="text-muted-foreground">—</span>
          ),
      },
      {
        key: "consumption",
        header: t("endUser.billDetails.consumption"),
        align: "right",
        cell: (row) =>
          row.consumption !== null ? (
            <span className="num font-medium text-foreground">
              {formatLocalizedNumber(
                row.consumption,
                { minimumFractionDigits: 2, maximumFractionDigits: 2 },
                i18n.language,
              )}{" "}
              <span className="text-xs font-normal text-muted-foreground">
                {t("meters.unitKwh")}
              </span>
            </span>
          ) : (
            <span className="text-muted-foreground">—</span>
          ),
      },
      {
        key: "notes",
        header: t("endUser.meterData.notes"),
        hideBelow: "md",
        cell: (row) => (
          <span className="text-xs text-muted-foreground">{row.notes}</span>
        ),
      },
    ],
    [granularity, t, i18n.language],
  );

  const backButton = (
    <Button
      variant="outline"
      size="sm"
      onClick={() => navigate(ROUTES.ZONE.METERS)}
    >
      <ArrowLeft className="mr-1.5 size-3.5" />
      {t("zone.meterDetails.backToMeters")}
    </Button>
  );

  // Invalid route parameter state
  if (!hasValidParam) {
    return (
      <div className="space-y-6">
        <PageHeader
          eyebrow={
            zone
              ? t("zone.dashboard.zoneEyebrow", { zone: zone.zoneName, pincode: zone.pincode })
              : t("roles.zone-admin.subtitle")
          }
          title={t("zone.meterDetails.title")}
          subtitle={t("zone.meterDetails.subtitle")}
          actions={backButton}
        />
        <div className="panel">
          <EmptyState
            icon={ShieldAlert}
            title={t("zone.meterDetails.invalidIdTitle")}
            description={t("zone.meterDetails.invalidIdDesc", { id: meterIdParam ?? "" })}
            action={backButton}
          />
        </div>
      </div>
    );
  }

  const isAccessBlocked = metadataError instanceof MeterAccessError;
  const meter = metadata?.meter ?? null;
  const owner = metadata?.owner ?? null;
  const chartPoints = series?.points ?? [];
  const hasPartialBucket = chartPoints.some((point) => point.isPartial);
  const currentSeriesLabel = formatChartDateRange(series?.from, series?.to, i18n.language);
  const previousSeriesLabel = formatChartDateRange(series?.previousFrom, series?.previousTo, i18n.language);
  const isDeactivated = meter?.status === "Deactivated";

  const handleExportMeterReport = async (format: "csv" | "pdf") => {
    if (!authorizedMeterId) return;
    setExportingFormat(format);
    try {
      await exportMeterUsageReport({ meterId: authorizedMeterId, format });
      toast.success(t("zone.reports.meterExportSuccess", { format: format.toUpperCase() }));
    } catch (err: unknown) {
      toast.error(
        err instanceof Error
          ? err.message
          : t("zone.reports.meterExportError", { format: format.toUpperCase() }),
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
            ? t("zone.dashboard.zoneEyebrow", { zone: zone.zoneName, pincode: zone.pincode })
            : t("roles.zone-admin.subtitle")
        }
        title={meter ? t("zone.meterDetails.meterTitle", { meterNumber: meter.meterNumber }) : t("zone.meterDetails.title")}
        subtitle={
          meter
            ? t("zone.meterDetails.assignedSubtitle", {
                customer: owner?.fullName ?? t("zone.meterDetails.customerFallback", { id: meter.ownerUserId }),
                zone: zone?.zoneName ?? t("common.zone"),
              })
            : t("zone.meterDetails.subtitle")
        }
        actions={
          <div className="flex flex-wrap items-center gap-2">
            {meter && (
              <>
                <PermissionButton permission="reports.export"
                  variant="outline"
                  size="sm"
                  disabled={exportingFormat !== null}
                  onClick={() => handleExportMeterReport("csv")}
                >
                  <FileSpreadsheet className="mr-1.5 size-3.5" />
                  {exportingFormat === "csv" ? t("zone.meters.exporting") : t("zone.reports.exportCsv")}
                </PermissionButton>
                <PermissionButton permission="reports.export"
                  variant="outline"
                  size="sm"
                  disabled={exportingFormat !== null}
                  onClick={() => handleExportMeterReport("pdf")}
                >
                  <Download className="mr-1.5 size-3.5" />
                  {exportingFormat === "pdf" ? t("zone.meters.exporting") : t("zone.reports.exportPdf")}
                </PermissionButton>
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
              {t("zone.meterDetails.unableToLoad")}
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
            {t("common.retry")}
          </Button>
        </div>
      )}

      {isAccessBlocked && (
        <div className="panel">
          <EmptyState
            icon={ShieldAlert}
            title={
              metadataError.code === "OUT_OF_ZONE"
                ? t("zone.meterDetails.outsideZoneTitle")
                : t("zone.meterDetails.notFoundTitle")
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
          <section className="panel p-5 sm:p-6" aria-label={t("zone.meterDetails.meterInfoAria")}>
            <div className="mb-4 flex flex-wrap items-center justify-between gap-3 border-b border-border pb-4">
              <div>
                <p className="eyebrow text-muted-foreground">{t("zone.meterDetails.meterProfile")}</p>
                <h2 className="mt-1 font-mono text-lg font-semibold text-foreground">
                  {meter.meterNumber}
                </h2>
              </div>
              <StatusBadge status={meter.status} size="md" />
            </div>

            <dl className="grid grid-cols-1 gap-4 sm:grid-cols-2 lg:grid-cols-3">
              <div>
                <dt className="text-xs font-medium text-muted-foreground">
                  {t("meters.meterId")}
                </dt>
                <dd className="mt-1 font-mono text-sm font-medium text-foreground">
                  {meter.meterNumber}
                </dd>
              </div>

              <div>
                <dt className="text-xs font-medium text-muted-foreground">
                  {t("meters.owner")}
                </dt>
                <dd className="mt-1 text-sm font-medium text-foreground">
                  {owner?.fullName ?? t("zone.meterDetails.customerFallback", { id: meter.ownerUserId })}
                </dd>
              </div>

              <div>
                <dt className="text-xs font-medium text-muted-foreground">
                  {t("zone.meterDetails.tariffCategory")}
                </dt>
                <dd className="mt-1 text-sm font-medium text-foreground">
                  {meter.tariffCategory}
                </dd>
              </div>

              <div>
                <dt className="text-xs font-medium text-muted-foreground">
                  {t("zone.meterDetails.installedDate")}
                </dt>
                <dd className="mt-1 num text-sm font-medium text-foreground">
                  {formatDate(meter.installedDate, i18n.language)}
                </dd>
              </div>

              <div>
                <dt className="text-xs font-medium text-muted-foreground">
                  {t("meters.lastReading")}
                </dt>
                <dd className="mt-1 num text-sm font-semibold text-foreground">
                  {formatLocalizedNumber(
                    meter.lastReading,
                    { minimumFractionDigits: 2, maximumFractionDigits: 2 },
                    i18n.language,
                  )}{" "}
                  <span className="text-xs font-normal text-muted-foreground">
                    {t("meters.unitKwh")}
                  </span>
                </dd>
              </div>

              <div>
                <dt className="text-xs font-medium text-muted-foreground">
                  {t("zone.meterDetails.installationAddress")}
                </dt>
                <dd className="mt-1 text-sm text-foreground">{meter.address}</dd>
              </div>
            </dl>
          </section>

          {/* Usage Chart */}
          <ChartCard
            title={t("zone.meterDetails.energyUsage")}
            description={
              isDeactivated
                ? t("zone.meterDetails.deactivatedSeriesDesc", { meterNumber: meter.meterNumber })
                : `${formatGranularityLabel(series?.granularity)} (${series?.unit ?? t("meters.unitKwh")})`
            }
            controls={
              <TimeRangeToggle<MeterUsageRange>
                options={RANGE_OPTIONS}
                value={range}
                onChange={(nextRange) =>
                  updateDetailParams({ range: nextRange === "Week" ? null : nextRange })
                }
                label={t("zone.meterDetails.timeRangeAria")}
              />
            }
            footer={
              <p className="text-xs text-muted-foreground">
                {t("zone.meterDetails.seriesSource", {
                  range: t(`common.${range.toLowerCase()}`, { defaultValue: range }),
                })}
                {hasPartialBucket && ` ${t("zone.dashboard.includesPartial")}`}
                {isDeactivated && ` ${t("zone.meterDetails.meterIsDeactivated")}`}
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
                  {t("common.retry")}
                </Button>
              </div>
            ) : isChartLoading ? (
              <Skeleton className="h-[300px] w-full rounded-xl" />
            ) : (
              <MeterUsageChart
                data={chartPoints}
                currentLabel={currentSeriesLabel ? `${t("common.current")} (${currentSeriesLabel})` : undefined}
                previousLabel={previousSeriesLabel ? `${t("common.previous")} (${previousSeriesLabel})` : undefined}
              />
            )}
          </ChartCard>

          {/* Recent Readings Table */}
          <section className="space-y-3" aria-label={t("endUser.meterData.recentReadings")}>
            <div className="flex flex-wrap items-baseline justify-between gap-2">
              <div>
                <h2 className="text-sm font-semibold text-foreground">
                  {t("endUser.meterData.recentReadings")}
                </h2>
                <p className="text-xs text-muted-foreground">
                  {granularity === "hourly"
                    ? t("zone.meterDetails.hourlyDesc")
                    : granularity === "daily"
                      ? t("zone.meterDetails.dailyDesc")
                      : t("zone.meterDetails.recentDesc")}
                </p>
              </div>
              {granularity !== "none" && (
                <span className="rounded-full border border-border bg-surface px-2.5 py-0.5 text-[11px] font-medium text-muted-foreground">
                  {granularity === "hourly"
                    ? t("zone.meterDetails.hourlyGranularity")
                    : t("zone.meterDetails.dailyGranularity")}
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
                  {t("common.retry")}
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
                  title={t("zone.meterDetails.noReadingsTitle")}
                  description={t("zone.meterDetails.noReadingsDesc")}
                />
              }
            />
          </section>
        </>
      )}
    </div>
  );
}
