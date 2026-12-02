import { useCallback, useEffect, useMemo, useState, type FormEvent } from "react";
import { FileBarChart, RefreshCw } from "lucide-react";
import {
  Button,
  ChartCard,
  DataTable,
  EmptyState,
  Input,
  Label,
  PageHeader,
  Select,
  SelectContent,
  SelectItem,
  SelectTrigger,
  SelectValue,
  Skeleton,
  toast,
  type Column,
} from "../../../shared/components";
import { useZone } from "../context/zoneContext";
import { ZoneUsageTrendChart } from "../components/ZoneUsageTrendChart";
import {
  formatReportPeriodRange,
  getZoneReportBounds,
  getZoneReportData,
} from "../services/zoneReportsService";
import type {
  ZoneReportBounds,
  ZoneReportBucket,
  ZoneReportData,
} from "../types/reports";

const TABLE_PAGE_SIZE = 10;

type ReportSortColumn =
  | "key"
  | "meterCount"
  | "readingCount"
  | "totalKwh"
  | "avgPerReadingKwh";

export default function ZoneReportsPage() {
  const {
    zoneId,
    zone,
    isLoading: isZoneLoading,
    error: zoneError,
    refresh: refreshZone,
  } = useZone();

  // 1. Bounds & meter list
  const [bounds, setBounds] = useState<ZoneReportBounds | null>(null);
  const [boundsError, setBoundsError] = useState<string | null>(null);
  const [settledBoundsZoneId, setSettledBoundsZoneId] = useState<number | null>(
    null,
  );
  const [boundsReloadTick, setBoundsReloadTick] = useState(0);

  // 2. Filter inputs & applied state
  const [startDateInput, setStartDateInput] = useState("");
  const [endDateInput, setEndDateInput] = useState("");
  const [meterFilterInput, setMeterFilterInput] = useState<string>("all");
  const [filterError, setFilterError] = useState<string | null>(null);

  const [appliedStartDate, setAppliedStartDate] = useState("");
  const [appliedEndDate, setAppliedEndDate] = useState("");
  const [appliedMeterId, setAppliedMeterId] = useState<number | "all">("all");
  const [reportTick, setReportTick] = useState(0);

  // 3. Report data state
  const [reportData, setReportData] = useState<ZoneReportData | null>(null);
  const [reportError, setReportError] = useState<string | null>(null);
  const [settledReportKey, setSettledReportKey] = useState<string | null>(null);

  // 4. Summary table sorting & pagination
  const [sortColumn, setSortColumn] = useState<ReportSortColumn | null>("key");
  const [sortDirection, setSortDirection] = useState<"asc" | "desc" | null>(
    "desc",
  );
  const [currentPage, setCurrentPage] = useState(1);

  const isBoundsLoading = settledBoundsZoneId !== zoneId;

  useEffect(() => {
    let active = true;

    getZoneReportBounds(zoneId)
      .then((result) => {
        if (!active) return;
        setBounds(result);
        setBoundsError(null);
        setStartDateInput(result.defaultStartDate);
        setEndDateInput(result.defaultEndDate);
        setMeterFilterInput("all");
        setAppliedStartDate(result.defaultStartDate);
        setAppliedEndDate(result.defaultEndDate);
        setAppliedMeterId("all");
        setFilterError(null);
        setCurrentPage(1);
        setSettledBoundsZoneId(zoneId);
      })
      .catch((err: unknown) => {
        if (!active) return;
        setBounds(null);
        setBoundsError(
          err instanceof Error
            ? err.message
            : "Failed to load zone report metadata.",
        );
        setSettledBoundsZoneId(zoneId);
      });

    return () => {
      active = false;
    };
  }, [zoneId, boundsReloadTick]);

  const hasAppliedRange = Boolean(appliedStartDate && appliedEndDate);
  const reportKey = hasAppliedRange
    ? `${zoneId}-${appliedStartDate}-${appliedEndDate}-${appliedMeterId}-${reportTick}`
    : null;
  const isReportLoading = reportKey !== null && settledReportKey !== reportKey;

  useEffect(() => {
    if (!hasAppliedRange || !reportKey) return;
    let active = true;

    getZoneReportData({
      zoneId,
      startDate: appliedStartDate,
      endDate: appliedEndDate,
      meterId: appliedMeterId,
    })
      .then((result) => {
        if (!active) return;
        setReportData(result);
        setReportError(null);
        setSettledReportKey(reportKey);
      })
      .catch((err: unknown) => {
        if (!active) return;
        setReportData(null);
        setReportError(
          err instanceof Error
            ? err.message
            : "Failed to load report consumption data.",
        );
        setSettledReportKey(reportKey);
      });

    return () => {
      active = false;
    };
  }, [
    zoneId,
    hasAppliedRange,
    appliedStartDate,
    appliedEndDate,
    appliedMeterId,
    reportKey,
  ]);

  const validateDates = useCallback(
    (start: string, end: string): string | null => {
      if (!start || !end) {
        return "Both start date and end date are required.";
      }
      if (start > end) {
        return "Start date cannot be later than end date.";
      }
      if (bounds?.minDate && end < bounds.minDate) {
        return `Selected range is before the earliest available reading (${bounds.minDate}).`;
      }
      if (bounds?.maxDate && start > bounds.maxDate) {
        return `Selected range is after the latest available reading (${bounds.maxDate}).`;
      }
      return null;
    },
    [bounds],
  );

  const handleMeterFilterChange = useCallback(
    (value: string) => {
      setMeterFilterInput(value);
      const validationMsg = validateDates(startDateInput, endDateInput);
      if (!validationMsg) {
        setFilterError(null);
        setAppliedStartDate(startDateInput);
        setAppliedEndDate(endDateInput);
        setAppliedMeterId(value === "all" ? "all" : Number(value));
        setCurrentPage(1);
      }
    },
    [startDateInput, endDateInput, validateDates],
  );

  const handleGenerateReport = (e: FormEvent) => {
    e.preventDefault();
    const validationMsg = validateDates(startDateInput, endDateInput);
    if (validationMsg) {
      setFilterError(validationMsg);
      return;
    }

    setFilterError(null);
    const nextMeterId =
      meterFilterInput === "all" ? "all" : Number(meterFilterInput);
    setAppliedStartDate(startDateInput);
    setAppliedEndDate(endDateInput);
    setAppliedMeterId(nextMeterId);
    setCurrentPage(1);
    setReportTick((t) => t + 1);

    const selectedMeter =
      nextMeterId === "all"
        ? "All zone meters"
        : (bounds?.meters.find((m) => m.meterId === nextMeterId)?.meterNumber ??
          `Meter #${nextMeterId}`);
    toast.success(
      `Report updated for ${selectedMeter} (${startDateInput} to ${endDateInput}).`,
    );
  };

  const handleStartDateChange = (nextStart: string) => {
    setStartDateInput(nextStart);
    const validationMsg = validateDates(nextStart, endDateInput);
    setFilterError(validationMsg);
    if (!validationMsg) {
      setAppliedStartDate(nextStart);
      setAppliedEndDate(endDateInput);
      setAppliedMeterId(
        meterFilterInput === "all" ? "all" : Number(meterFilterInput),
      );
      setCurrentPage(1);
    }
  };

  const handleEndDateChange = (nextEnd: string) => {
    setEndDateInput(nextEnd);
    const validationMsg = validateDates(startDateInput, nextEnd);
    setFilterError(validationMsg);
    if (!validationMsg) {
      setAppliedStartDate(startDateInput);
      setAppliedEndDate(nextEnd);
      setAppliedMeterId(
        meterFilterInput === "all" ? "all" : Number(meterFilterInput),
      );
      setCurrentPage(1);
    }
  };

  const sortedBuckets = useMemo(() => {
    const buckets = reportData?.buckets ?? [];
    if (!sortColumn || !sortDirection) return buckets;
    const factor = sortDirection === "desc" ? -1 : 1;

    return [...buckets].sort((a, b) => {
      const valA = a[sortColumn];
      const valB = b[sortColumn];
      if (valA === null && valB === null) return 0;
      if (valA === null) return 1;
      if (valB === null) return -1;
      if (typeof valA === "number" && typeof valB === "number") {
        return (valA - valB) * factor;
      }
      return String(valA).localeCompare(String(valB)) * factor;
    });
  }, [reportData, sortColumn, sortDirection]);

  const pagedBuckets = useMemo(() => {
    const start = Math.max(0, (currentPage - 1) * TABLE_PAGE_SIZE);
    return sortedBuckets.slice(start, start + TABLE_PAGE_SIZE);
  }, [sortedBuckets, currentPage]);

  const granularity = reportData?.granularity ?? "daily";

  const columns = useMemo<Column<ZoneReportBucket>[]>(
    () => [
      {
        key: "key",
        header:
          granularity === "daily"
            ? "Date"
            : granularity === "weekly"
              ? "Week"
              : "Month",
        sortable: true,
        cell: (row) => (
          <div className="flex items-center gap-2">
            <span className="num font-medium text-foreground">
              {formatReportPeriodRange(row, granularity)}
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
        key: "meterCount",
        header: "Meters",
        sortable: true,
        align: "right",
        width: "110px",
        cell: (row) => (
          <span className="num text-muted-foreground">{row.meterCount}</span>
        ),
      },
      {
        key: "readingCount",
        header: "Readings",
        sortable: true,
        align: "right",
        width: "120px",
        hideBelow: "sm",
        cell: (row) => (
          <span className="num text-muted-foreground">{row.readingCount}</span>
        ),
      },
      {
        key: "totalKwh",
        header: "Total Consumption",
        sortable: true,
        align: "right",
        width: "180px",
        cell: (row) =>
          row.totalKwh !== null ? (
            <span className="num font-semibold text-foreground">
              {row.totalKwh.toLocaleString(undefined, {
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
        key: "avgPerReadingKwh",
        header: "Avg / Reading",
        sortable: true,
        align: "right",
        width: "160px",
        hideBelow: "md",
        cell: (row) =>
          row.avgPerReadingKwh !== null ? (
            <span className="num text-foreground">
              {row.avgPerReadingKwh.toLocaleString(undefined, {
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
    ],
    [granularity],
  );

  const selectedMeterLabel = useMemo(() => {
    if (appliedMeterId === "all") {
      return `All meters in ${zone?.zoneName ?? "current"} zone`;
    }
    const found = bounds?.meters.find((m) => m.meterId === appliedMeterId);
    return found
      ? `${found.meterNumber} (${found.tariffCategory})`
      : `Meter #${appliedMeterId}`;
  }, [appliedMeterId, bounds, zone]);

  const combinedError = zoneError ?? boundsError ?? reportError;

  return (
    <div className="space-y-6">
      <PageHeader
        eyebrow={
          zone ? `${zone.zoneName} Zone · ${zone.pincode}` : "Zone Administration"
        }
        title="Reports & Analytics"
        subtitle="Analyze daily, weekly, and monthly energy consumption across your zone or for an individual meter."
      />

      {combinedError && (
        <div className="panel flex flex-wrap items-center justify-between gap-4 border-destructive/30 bg-destructive-soft/40 p-4">
          <div>
            <p className="text-sm font-medium text-foreground">
              Unable to load Zone Report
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
              setBoundsReloadTick((t) => t + 1);
              setReportTick((t) => t + 1);
            }}
          >
            <RefreshCw className="mr-1.5 size-3.5" />
            Retry
          </Button>
        </div>
      )}

      {/* Filter Bar */}
      <form
        onSubmit={handleGenerateReport}
        noValidate
        className="panel p-4 sm:p-5"
      >
        <div className="grid grid-cols-1 gap-4 sm:grid-cols-2 lg:grid-cols-4 lg:items-end">
          <div className="space-y-1.5">
            <Label htmlFor="report-start-date">Start Date</Label>
            <Input
              id="report-start-date"
              type="date"
              value={startDateInput}
              min={bounds?.minDate || undefined}
              max={bounds?.maxDate || undefined}
              onChange={(e) => handleStartDateChange(e.target.value)}
              disabled={isBoundsLoading}
              error={Boolean(filterError)}
            />
          </div>

          <div className="space-y-1.5">
            <Label htmlFor="report-end-date">End Date</Label>
            <Input
              id="report-end-date"
              type="date"
              value={endDateInput}
              min={bounds?.minDate || undefined}
              max={bounds?.maxDate || undefined}
              onChange={(e) => handleEndDateChange(e.target.value)}
              disabled={isBoundsLoading}
              error={Boolean(filterError)}
            />
          </div>

          <div className="space-y-1.5">
            <Label htmlFor="report-meter">Meter Scope</Label>
            <Select
              value={meterFilterInput}
              onValueChange={handleMeterFilterChange}
              disabled={isBoundsLoading}
            >
              <SelectTrigger id="report-meter">
                <SelectValue placeholder="All zone meters" />
              </SelectTrigger>
              <SelectContent>
                <SelectItem value="all">All zone meters</SelectItem>
                {(bounds?.meters ?? []).map((meter) => (
                  <SelectItem
                    key={meter.meterId}
                    value={String(meter.meterId)}
                  >
                    {meter.meterNumber} · {meter.tariffCategory}
                  </SelectItem>
                ))}
              </SelectContent>
            </Select>
          </div>

          <div className="flex items-center justify-end">
            <Button
              type="submit"
              className="w-full lg:w-auto"
              disabled={isBoundsLoading || isReportLoading}
            >
              <FileBarChart className="mr-1.5 size-4" />
              Generate Report
            </Button>
          </div>
        </div>

        {filterError && (
          <p className="mt-3 text-xs text-destructive">{filterError}</p>
        )}
      </form>

      {/* Energy Usage Trend Line Chart */}
      <ChartCard
        title="Energy Usage Trend"
        description={
          hasAppliedRange
            ? `${selectedMeterLabel} · ${appliedStartDate} to ${appliedEndDate}`
            : "Select a date range and meter scope to view consumption trends."
        }
        footer={
          reportData && (
            <div className="flex flex-wrap items-center justify-between gap-2 text-xs text-muted-foreground">
              <span>
                Source: <span className="font-mono text-[11px]">meterDailyReadings</span>{" "}
                ({reportData.granularity} aggregation across {reportData.totalReadings} readings).
                {reportData.missingConsumptionCount > 0 &&
                  ` ${reportData.missingConsumptionCount} readings had missing consumption.`}
              </span>
              <span className="num font-medium text-foreground">
                Total:{" "}
                {reportData.totalConsumptionKwh !== null
                  ? `${reportData.totalConsumptionKwh.toLocaleString(undefined, {
                      minimumFractionDigits: 2,
                      maximumFractionDigits: 2,
                    })} kWh`
                  : "—"}
              </span>
            </div>
          )
        }
      >
        {isZoneLoading || isBoundsLoading || isReportLoading ? (
          <Skeleton className="h-[300px] w-full rounded-xl" />
        ) : (
          <ZoneUsageTrendChart
            data={reportData?.buckets ?? []}
            granularity={granularity}
          />
        )}
      </ChartCard>

      {/* Reconciled Summary Table */}
      <section className="space-y-3" aria-label="Consumption summary table">
        <div>
          <h2 className="text-sm font-semibold text-foreground">
            Consumption Summary
          </h2>
          <p className="text-xs text-muted-foreground">
            Period-by-period breakdown reconciled with the energy usage trend
            chart ({granularity} granularity).
          </p>
        </div>

        <DataTable<ZoneReportBucket>
          columns={columns}
          rows={pagedBuckets}
          getRowKey={(row) => row.key}
          loading={isZoneLoading || isBoundsLoading || isReportLoading}
          loadingRowCount={TABLE_PAGE_SIZE}
          sortColumn={sortColumn}
          sortDirection={sortDirection}
          onSortChange={(col, dir) => {
            setSortColumn(dir ? (col as ReportSortColumn) : null);
            setSortDirection(dir);
            setCurrentPage(1);
          }}
          currentPage={currentPage}
          pageSize={TABLE_PAGE_SIZE}
          totalRecords={sortedBuckets.length}
          onPageChange={setCurrentPage}
          footer={
            reportData && reportData.buckets.length > 0 ? (
              <div className="flex flex-wrap items-center justify-between gap-2 border-t border-border bg-surface px-5 py-2.5 text-xs">
                <span className="text-muted-foreground">
                  Reconciled total across {reportData.buckets.length}{" "}
                  {granularity === "daily"
                    ? "days"
                    : granularity === "weekly"
                      ? "weeks"
                      : "months"}
                </span>
                <span className="num font-semibold text-foreground">
                  {reportData.totalConsumptionKwh !== null
                    ? `${reportData.totalConsumptionKwh.toLocaleString(
                        undefined,
                        {
                          minimumFractionDigits: 2,
                          maximumFractionDigits: 2,
                        },
                      )} kWh`
                    : "—"}
                </span>
              </div>
            ) : undefined
          }
          empty={
            <EmptyState
              icon={FileBarChart}
              title="No summary rows"
              description="Adjust the date range or meter selection and click Generate Report."
            />
          }
        />
      </section>
    </div>
  );
}
