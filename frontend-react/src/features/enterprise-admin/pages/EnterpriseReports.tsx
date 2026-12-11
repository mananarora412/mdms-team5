import { useEffect, useMemo, useState } from "react";
import { useTranslation } from "react-i18next";
import { AlertTriangle, Gauge, TrendingUp, Users, Zap } from "lucide-react";
import {
  Bar,
  BarChart,
  CartesianGrid,
  ResponsiveContainer,
  Tooltip,
  XAxis,
  YAxis,
} from "recharts";

import {
  ChartCard,
  ChartTooltipCard,
  DataTable,
  EmptyState,
  Button,
  PageHeader,
  Select,
  SelectContent,
  SelectItem,
  SelectTrigger,
  SelectValue,
  StatCard,
  TimeRangeToggle,
  type TimeRange,
} from "../../../shared/components";
import { PermissionButton } from "../../../shared/components/PermissionButton";
import { formatLocalizedNumber } from "../../../shared/i18n/format";
import { formatChartDateRange } from "../../../shared/utils/chartContext";
import { exportEnterpriseZoneComparison, getEnterpriseReportsData } from "../services/enterpriseReportsService";
import type { EnterpriseReportZone, ZoneComparisonReportDto } from "../services/enterpriseReportsService";
import { toast } from "sonner";





export default function EnterpriseReports() {
  const { t, i18n } = useTranslation();
  const [zones, setZones] = useState<EnterpriseReportZone[]>([]);
  const [report, setReport] = useState<ZoneComparisonReportDto | null>(null);
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState<string | null>(null);
  const [exporting, setExporting] = useState<"csv" | "pdf" | null>(null);
  const [retryKey, setRetryKey] = useState(0);
  const [selectedZone, setSelectedZone] = useState("all");
  const [period, setPeriod] = useState<TimeRange>("Month");

  useEffect(() => {
    const loadData = async () => {
      try {
        setLoading(true);
        setError(null);

        const result = await getEnterpriseReportsData(period);
        setZones(result.zones);
        setReport(result.report);
      } catch (error) {
        console.error("Failed to load enterprise reports:", error);
        setError(t("enterprise.reports.loadError"));
      } finally {
        setLoading(false);
      }
    };

    loadData();
  }, [period, retryKey, t]);

  const exportReport = async (format: "csv" | "pdf") => {
    setExporting(format);
    try {
      await exportEnterpriseZoneComparison(period, format, selectedZone === "all" ? undefined : Number(selectedZone));
      toast.success(t("enterprise.reports.exportSuccess", { format: format.toUpperCase() }));
    } catch (exportError) {
      toast.error(exportError instanceof Error ? exportError.message : t("enterprise.reports.exportError"));
    } finally {
      setExporting(null);
    }
  };

  const selectedComparison = report?.zones.find((item) => String(item.zoneId) === selectedZone);
  const totalConsumption = selectedComparison?.currentTotalKwh ?? report?.totalCurrentKwh ?? 0;
  const previousConsumption = selectedComparison?.previousTotalKwh ?? report?.totalPreviousKwh ?? 0;

  const consumptionChange =
    previousConsumption > 0
      ? ((totalConsumption - previousConsumption) / previousConsumption) * 100
      : 0;

  const selectedCounts = zones.filter((zone) => selectedZone === "all" || String(zone.zoneId) === selectedZone);
  const totalMeters = selectedCounts.reduce((total, zone) => total + zone.meterCount, 0);
  const totalConsumers = selectedCounts.reduce((total, zone) => total + zone.customerCount, 0);

  const zoneConsumption = useMemo(() => {
    return (report?.zones ?? [])
      .filter((zone) => selectedZone === "all" || String(zone.zoneId) === selectedZone)
      .map((zone) => ({
        zoneId: zone.zoneId,
        zoneName: zone.zoneName,
        current: zone.currentTotalKwh,
        previous: zone.previousTotalKwh,
        change: zone.changePercent ?? 0,
      }));
  }, [report, selectedZone]);

  const formatNumber = (value: number) =>
    formatLocalizedNumber(value, { maximumFractionDigits: 2 }, i18n.language);

  const zoneTableColumns = [
    {
      key: "zoneName",
      header: t("common.zone"),
      cell: (row: (typeof zoneConsumption)[number]) => (
        <span className="font-medium text-foreground">{row.zoneName}</span>
      ),
    },
    {
      key: "current",
      header: t("enterprise.reports.currentConsumption"),
      align: "right" as const,
      cell: (row: (typeof zoneConsumption)[number]) => (
        <span className="num">{formatNumber(row.current)} {t("meters.unitKwh")}</span>
      ),
    },
    {
      key: "previous",
      header: t("enterprise.reports.previousConsumption"),
      align: "right" as const,
      cell: (row: (typeof zoneConsumption)[number]) => (
        <span className="num text-muted-foreground">
          {formatNumber(row.previous)} {t("meters.unitKwh")}
        </span>
      ),
    },
    {
      key: "change",
      header: t("enterprise.dashboard.change"),
      align: "right" as const,
      cell: (row: (typeof zoneConsumption)[number]) => {
        const positive = row.change >= 0;

        return (
          <span
            className={`num font-medium ${
              positive ? "text-destructive" : "text-success"
            }`}
          >
            {positive ? "+" : ""}
            {formatNumber(row.change)}%
          </span>
        );
      },
    },
  ];

  const localizedPeriod = t(`common.${period.toLowerCase()}`, { defaultValue: period });
  const currentReportPeriod = formatChartDateRange(report?.from, report?.to, i18n.language);
  const previousReportPeriod = formatChartDateRange(report?.previousFrom, report?.previousTo, i18n.language);

  return (
    <div className="space-y-6">
      <PageHeader
        eyebrow={t("roles.enterprise.label")}
        title={t("pages.reportsAnalytics")}
        subtitle={t("enterprise.reports.subtitle")}
        actions={
          <div className="flex flex-wrap items-center justify-end gap-2">
            <span className="text-[12.5px] font-medium text-muted-foreground">
              {t("common.zone")}
            </span>

            <Select value={selectedZone} onValueChange={setSelectedZone}>
              <SelectTrigger className="w-[170px]" aria-label={t("meters.filterByZoneAria")}>
                <SelectValue placeholder={t("meters.allZones")} />
              </SelectTrigger>
              <SelectContent>
                <SelectItem value="all">{t("meters.allZones")}</SelectItem>
                {zones.map((zone) => (
                  <SelectItem key={zone.zoneId} value={String(zone.zoneId)}>
                    {zone.zoneName}
                  </SelectItem>
                ))}
              </SelectContent>
            </Select>
            <PermissionButton permission="reports.export" size="sm" variant="outline" disabled={loading || exporting !== null} onClick={() => void exportReport("csv")}>
              {exporting === "csv" ? t("zone.meters.exporting") : t("zone.reports.exportCsv")}
            </PermissionButton>
            <PermissionButton permission="reports.export" size="sm" variant="outline" disabled={loading || exporting !== null} onClick={() => void exportReport("pdf")}>
              {exporting === "pdf" ? t("zone.meters.exporting") : t("zone.reports.exportPdf")}
            </PermissionButton>
          </div>
        }
      />

      {error && <div role="alert" className="panel flex flex-wrap items-center justify-between gap-3 border border-destructive/30 p-4 text-sm text-destructive"><span className="flex items-center gap-2"><AlertTriangle className="size-4" />{error}</span><Button size="sm" variant="outline" onClick={() => setRetryKey((key) => key + 1)}>{t("common.retry")}</Button></div>}

      {/* Summary Cards */}
      <div className="grid grid-cols-1 gap-4 sm:grid-cols-2 xl:grid-cols-4">
        <StatCard
          label={t("endUser.billDetails.totalConsumption")}
          value={loading ? "..." : formatNumber(totalConsumption)}
          unit={t("meters.unitKwh")}
          icon={Zap}
          caption={t("enterprise.reports.periodSelectedZones", { period: localizedPeriod })}
          tone="default"
        />

        <StatCard
          label={t("enterprise.reports.consumptionChange")}
          value={loading ? "..." : `${formatNumber(consumptionChange)}%`}
          icon={TrendingUp}
          caption={t("enterprise.reports.comparedWithPrevious")}
          tone={consumptionChange > 0 ? "alert" : "default"}
        />

        <StatCard
          label={t("enterprise.dashboard.totalMeters")}
          value={loading ? "..." : formatNumber(totalMeters)}
          icon={Gauge}
          caption={t("enterprise.reports.metersInSelectedZones")}
          tone="default"
        />

        <StatCard
          label={t("enterprise.reports.totalConsumers")}
          value={loading ? "..." : formatNumber(totalConsumers)}
          icon={Users}
          caption={t("enterprise.reports.consumersInSelectedZones")}
          tone="default"
        />
      </div>

      {/* Grouped Bar Chart: Zone-wise Consumption Comparison (§3.8) */}
      <ChartCard
        title={t("enterprise.reports.zoneWiseTitle")}
        description={`Total consumption (${t("meters.unitKwh")})`}
        controls={<TimeRangeToggle options={["Week", "Month", "Year"]} value={period} onChange={setPeriod} />}
      >
        <div className="mb-3 flex flex-wrap items-center gap-4 text-[11.5px] text-muted-foreground">
          <span className="flex items-center gap-1.5">
            <span className="size-2 rounded-[3px] bg-chart-2" />
            {currentReportPeriod
              ? `${t("endUser.meterData.currentPeriod")} (${currentReportPeriod})`
              : t("endUser.meterData.currentPeriod")}
          </span>
          <span className="flex items-center gap-1.5">
            <span className="size-2 rounded-[3px] bg-chart-5" />
            {previousReportPeriod
              ? `${t("endUser.meterData.previousPeriod")} (${previousReportPeriod})`
              : t("endUser.meterData.previousPeriod")}
          </span>
        </div>

        <div className="h-[280px]">
          {zoneConsumption.length > 0 ? (
            <ResponsiveContainer width="100%" height="100%">
              <BarChart
                data={zoneConsumption}
                barGap={6}
                barCategoryGap="28%"
                margin={{ top: 8, right: 8, left: -12, bottom: 0 }}
              >
                <CartesianGrid vertical={false} stroke="var(--chart-grid)" />
                <XAxis
                  dataKey="zoneName"
                  tickLine={false}
                  axisLine={false}
                  dy={8}
                  tick={{ fill: "var(--muted-foreground)", fontSize: 12 }}
                />
                <YAxis
                  tickLine={false}
                  axisLine={false}
                  width={62}
                  unit={` ${t("meters.unitKwh")}`}
                  tick={{ fill: "var(--subtle-foreground)", fontSize: 11 }}
                />
                <Tooltip
                  cursor={{ fill: "var(--surface-hover)", opacity: 0.6 }}
                  content={({ active, payload, label }) => {
                    if (!active || !payload?.length) return null;
                    const cur = Number(
                      payload.find((p) => p.dataKey === "current")?.value ?? 0,
                    );
                    const prev = Number(
                      payload.find((p) => p.dataKey === "previous")?.value ?? 0,
                    );
                    return (
                      <ChartTooltipCard
                        title={String(label)}
                        rows={[
                          {
                            label: currentReportPeriod
                              ? `${t("common.current")} (${currentReportPeriod})`
                              : t("common.current"),
                            value: `${formatNumber(cur)} ${t("meters.unitKwh")}`,
                            color: "var(--chart-2)",
                          },
                          {
                            label: previousReportPeriod
                              ? `${t("common.previous")} (${previousReportPeriod})`
                              : t("common.previous"),
                            value: `${formatNumber(prev)} ${t("meters.unitKwh")}`,
                            color: "var(--chart-5)",
                          },
                        ]}
                      />
                    );
                  }}
                />
                <Bar
                  dataKey="previous"
                  fill="var(--chart-5)"
                  radius={[4, 4, 1, 1]}
                  maxBarSize={30}
                />
                <Bar
                  dataKey="current"
                  fill="var(--chart-2)"
                  radius={[4, 4, 1, 1]}
                  maxBarSize={30}
                />
              </BarChart>
            </ResponsiveContainer>
          ) : (
            <EmptyState
              title={loading ? t("endUser.dashboard.loadingConsumption") : t("endUser.dashboard.noConsumptionData")}
              description={t("enterprise.reports.noSeriesForPeriod")}
              className="h-full"
            />
          )}
        </div>
      </ChartCard>

      {/* Zone Consumption Table */}
      <ChartCard
        title={t("endUser.meterData.comparisonTitle")}
        description={t("enterprise.reports.comparisonTableDesc")}
      >
        <DataTable
          columns={zoneTableColumns}
          rows={zoneConsumption}
          getRowKey={(row) => row.zoneName}
          loading={loading}
          empty={
            <EmptyState
              title={t("endUser.dashboard.noConsumptionData")}
              description={t("enterprise.reports.comparisonEmptyDesc")}
            />
          }
        />
      </ChartCard>

      {/* Infrastructure Distribution */}
      <div className="grid grid-cols-1 gap-4 xl:grid-cols-2">
        <ChartCard
          title={t("enterprise.reports.meterDistributionTitle")}
          description={t("enterprise.reports.meterDistributionDesc")}
        >
          <div className="space-y-4">
            {zones
              .filter(
                (zone) =>
                  selectedZone === "all" ||
                  String(zone.zoneId) === selectedZone,
              )
              .map((zone) => {
                const count = zone.meterCount;

                const percentage =
                  totalMeters > 0
                    ? (count / totalMeters) * 100
                    : 0;

                return (
                  <div key={zone.zoneId}>
                    <div className="mb-1.5 flex items-center justify-between">
                      <span className="text-[13px] font-medium text-foreground">
                        {zone.zoneName}
                      </span>

                      <span className="num text-[12.5px] text-muted-foreground">
                        {t("heatmap.metersLabel", { count })}
                      </span>
                    </div>

                    <div className="h-2 overflow-hidden rounded-full bg-muted">
                      <div
                        className="h-full rounded-full bg-chart-1 transition-soft"
                        style={{ width: `${percentage}%` }}
                      />
                    </div>
                  </div>
                );
              })}
          </div>
        </ChartCard>

        <ChartCard
          title={t("enterprise.reports.consumerDistributionTitle")}
          description={t("enterprise.reports.consumerDistributionDesc")}
        >
          <div className="space-y-4">
            {zones
              .filter(
                (zone) =>
                  selectedZone === "all" ||
                  String(zone.zoneId) === selectedZone,
              )
              .map((zone) => {
                const count = zone.customerCount;

                const percentage =
                  totalConsumers > 0
                    ? (count / totalConsumers) * 100
                    : 0;

                return (
                  <div key={zone.zoneId}>
                    <div className="mb-1.5 flex items-center justify-between">
                      <span className="text-[13px] font-medium text-foreground">
                        {zone.zoneName}
                      </span>

                      <span className="num text-[12.5px] text-muted-foreground">
                        {t("enterprise.reports.consumersCount", { count })}
                      </span>
                    </div>

                    <div className="h-2 overflow-hidden rounded-full bg-muted">
                      <div
                        className="h-full rounded-full bg-chart-4 transition-soft"
                        style={{ width: `${percentage}%` }}
                      />
                    </div>
                  </div>
                );
              })}
          </div>
        </ChartCard>
      </div>
    </div>
  );
}
