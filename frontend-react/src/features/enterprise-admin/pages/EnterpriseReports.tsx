import { useEffect, useMemo, useState } from "react";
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
import { exportEnterpriseZoneComparison, getEnterpriseReportsData } from "../services/enterpriseReportsService";
import type { EnterpriseReportZone, ZoneComparisonReportDto } from "../services/enterpriseReportsService";
import { toast } from "sonner";





const formatNumber = (value: number) =>
  new Intl.NumberFormat("en-IN", {
    maximumFractionDigits: 2,
  }).format(value);

export default function EnterpriseReports() {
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
        setError("Unable to load Enterprise report data. Check the API connection and retry.");
      } finally {
        setLoading(false);
      }
    };

    loadData();
  }, [period, retryKey]);

  const exportReport = async (format: "csv" | "pdf") => {
    setExporting(format);
    try {
      await exportEnterpriseZoneComparison(period, format, selectedZone === "all" ? undefined : Number(selectedZone));
      toast.success(`Enterprise report exported as ${format.toUpperCase()}.`);
    } catch (exportError) {
      toast.error(exportError instanceof Error ? exportError.message : "Unable to export the Enterprise report.");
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

  const zoneTableColumns = [
    {
      key: "zoneName",
      header: "Zone",
      cell: (row: (typeof zoneConsumption)[number]) => (
        <span className="font-medium text-foreground">{row.zoneName}</span>
      ),
    },
    {
      key: "current",
      header: "Current Consumption",
      align: "right" as const,
      cell: (row: (typeof zoneConsumption)[number]) => (
        <span className="num">{formatNumber(row.current)} kWh</span>
      ),
    },
    {
      key: "previous",
      header: "Previous Consumption",
      align: "right" as const,
      cell: (row: (typeof zoneConsumption)[number]) => (
        <span className="num text-muted-foreground">
          {formatNumber(row.previous)} kWh
        </span>
      ),
    },
    {
      key: "change",
      header: "Change",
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

  return (
    <div className="space-y-6">
      <PageHeader
        eyebrow="Enterprise"
        title="Reports & Analytics"
        subtitle="Compare electricity consumption between zones across reporting periods."
        actions={
          <div className="flex flex-wrap items-center justify-end gap-2">
            <span className="text-[12.5px] font-medium text-muted-foreground">
              Zone
            </span>

            <Select value={selectedZone} onValueChange={setSelectedZone}>
              <SelectTrigger className="w-[170px]" aria-label="Filter by zone">
                <SelectValue placeholder="All Zones" />
              </SelectTrigger>
              <SelectContent>
                <SelectItem value="all">All Zones</SelectItem>
                {zones.map((zone) => (
                  <SelectItem key={zone.zoneId} value={String(zone.zoneId)}>
                    {zone.zoneName}
                  </SelectItem>
                ))}
              </SelectContent>
            </Select>
            <Button size="sm" variant="outline" disabled={loading || exporting !== null} onClick={() => void exportReport("csv")}>
              {exporting === "csv" ? "Exporting…" : "Export CSV"}
            </Button>
            <Button size="sm" variant="outline" disabled={loading || exporting !== null} onClick={() => void exportReport("pdf")}>
              {exporting === "pdf" ? "Exporting…" : "Export PDF"}
            </Button>
          </div>
        }
      />

      {error && <div role="alert" className="panel flex flex-wrap items-center justify-between gap-3 border border-destructive/30 p-4 text-sm text-destructive"><span className="flex items-center gap-2"><AlertTriangle className="size-4" />{error}</span><Button size="sm" variant="outline" onClick={() => setRetryKey((key) => key + 1)}>Retry</Button></div>}

      {/* Summary Cards */}
      <div className="grid grid-cols-1 gap-4 sm:grid-cols-2 xl:grid-cols-4">
        <StatCard
          label="Total Consumption"
          value={loading ? "..." : formatNumber(totalConsumption)}
          unit="kWh"
          icon={Zap}
          caption={`${period} period · selected zones`}
          tone="default"
        />

        <StatCard
          label="Consumption Change"
          value={loading ? "..." : `${consumptionChange.toFixed(2)}%`}
          icon={TrendingUp}
          caption="Compared with previous period"
          tone={consumptionChange > 0 ? "alert" : "default"}
        />

        <StatCard
          label="Total Meters"
          value={loading ? "..." : totalMeters}
          icon={Gauge}
          caption="Meters in selected zones"
          tone="default"
        />

        <StatCard
          label="Total Consumers"
          value={loading ? "..." : totalConsumers}
          icon={Users}
          caption="Consumers in selected zones"
          tone="default"
        />
      </div>

      {/* Grouped Bar Chart: Zone-wise Consumption Comparison (§3.8) */}
      <ChartCard
        title="Zone-wise Consumption"
        description={`Current vs previous period consumption (${period})`}
        controls={<TimeRangeToggle options={["Week", "Month", "Year"]} value={period} onChange={setPeriod} />}
      >
        <div className="mb-3 flex items-center gap-4 text-[11.5px] text-muted-foreground">
          <span className="flex items-center gap-1.5">
            <span className="size-2 rounded-[3px] bg-chart-2" />
            Current period
          </span>
          <span className="flex items-center gap-1.5">
            <span className="size-2 rounded-[3px] bg-chart-5" />
            Previous period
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
                  width={52}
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
                            label: "Current",
                            value: `${formatNumber(cur)} kWh`,
                            color: "var(--chart-2)",
                          },
                          {
                            label: "Previous",
                            value: `${formatNumber(prev)} kWh`,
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
              title={loading ? "Loading consumption data…" : "No consumption data"}
              description="No consumption series data available for this period."
              className="h-full"
            />
          )}
        </div>
      </ChartCard>

      {/* Zone Consumption Table */}
      <ChartCard
        title="Consumption Comparison"
        description="Detailed consumption comparison across enterprise zones."
      >
        <DataTable
          columns={zoneTableColumns}
          rows={zoneConsumption}
          getRowKey={(row) => row.zoneName}
          loading={loading}
          empty={
            <EmptyState
              title="No consumption data"
              description="Zone consumption comparison data will appear here."
            />
          }
        />
      </ChartCard>

      {/* Infrastructure Distribution */}
      <div className="grid grid-cols-1 gap-4 xl:grid-cols-2">
        <ChartCard
          title="Meter Distribution"
          description="Number of meters deployed in each zone."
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
                        {count} meters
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
          title="Consumer Distribution"
          description="Consumers registered in each zone."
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
                        {count} consumers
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
