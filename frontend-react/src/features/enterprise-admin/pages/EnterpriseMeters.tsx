import { useCallback, useEffect, useMemo, useState } from "react";
import { useSearchParams } from "react-router-dom";
import { AlertTriangle, Gauge, Zap } from "lucide-react";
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
  ConfirmDialog,
  EmptyState,
  MeterTable,
  Modal,
  PageHeader,
  StatCard,
  StatusBadge,
  toast,
  type MeterFilterOption,
  type MeterTableRow,
} from "../../../shared/components";

import { getEnterpriseMetersData } from "../services/enterpriseMeterService";
import type { Meter, Zone, ConsumptionSeries } from "../types/EnterpriseMeters";





const PAGE_SIZE = 10;

export default function EnterpriseMeters() {
  const [searchParams, setSearchParams] = useSearchParams();
  const [meters, setMeters] = useState<Meter[]>([]);
  const [zones, setZones] = useState<Zone[]>([]);
  const [consumption, setConsumption] = useState<ConsumptionSeries[]>([]);
  const [totalRecords, setTotalRecords] = useState(0);
  const [overview, setOverview] = useState({ totalMeters: 0, activeMeters: 0, deactivatedMeters: 0 });

  const [loading, setLoading] = useState(true);
  const [error, setError] = useState<string | null>(null);

  const search = searchParams.get("search") ?? "";
  const zoneFilter = searchParams.get("zoneId") ?? "all";
  const statusFilter = searchParams.get("status") ?? "all";
  const parsedPage = Number(searchParams.get("page"));
  const currentPage = Number.isInteger(parsedPage) && parsedPage > 0 ? parsedPage : 1;

  const updateTableParams = useCallback((updates: Record<string, string | null>, replace = false) => {
    const next = new URLSearchParams(searchParams);
    for (const [key, value] of Object.entries(updates)) {
      if (value) next.set(key, value);
      else next.delete(key);
    }
    if (next.toString() !== searchParams.toString()) {
      setSearchParams(next, { replace });
    }
  }, [searchParams, setSearchParams]);

  const [selectedMeter, setSelectedMeter] = useState<MeterTableRow | null>(
    null,
  );
  const [toggleTarget, setToggleTarget] = useState<MeterTableRow | null>(null);

  useEffect(() => {
    const fetchData = async () => {
      try {
        setLoading(true);
        setError(null);

        const result = await getEnterpriseMetersData({
          page: currentPage,
          pageSize: PAGE_SIZE,
          search,
          status: statusFilter === "all" ? undefined : statusFilter,
          zoneId: zoneFilter === "all" ? undefined : Number(zoneFilter),
        });

        setMeters(result.meters);
        setZones(result.zones);
        setConsumption(result.consumption);
        setTotalRecords(result.totalCount);
        setOverview(result.overview);
      } catch (err) {
        console.error("Failed to fetch enterprise meter data:", err);
        setError(
          "Unable to load meter information. Please check the API server.",
        );
      } finally {
        setLoading(false);
      }
    };

    fetchData();
  }, [currentPage, search, statusFilter, zoneFilter]);

  const zoneOptions: MeterFilterOption[] = useMemo(
    () => [
      { value: "all", label: "All zones" },
      ...zones.map((zone) => ({
        value: String(zone.zoneId),
        label: zone.zoneName,
      })),
    ],
    [zones],
  );

  const meterRows: MeterTableRow[] = useMemo(() => {
    return meters.map((meter) => {
      return {
        meterId: meter.meterId,
        meterNumber: meter.meterNumber,
        ownerUserId: meter.ownerUserId,
        ownerName: meter.ownerName ?? "Unknown Consumer",
        zoneId: meter.zoneId,
        zoneName: meter.zoneName ?? `Zone ${meter.zoneId}`,
        status: meter.status,
        lastReading: meter.lastReading ?? 0,
        tariffCategory: meter.tariffCategory,
        address: meter.address,
        installedDate: meter.installedDate,
        lastSynced: meter.lastSynced,
      };
    });
  }, [meters]);

  const zoneConsumptionChartData = useMemo(() => {
    return zones.map((zone) => {
      const zoneSeries = consumption.filter(
        (item) =>
          item.scope === "zone" &&
          item.timeRange === "Month" &&
          Number(item.zoneId ?? item.scopeId) === Number(zone.zoneId),
      );

      const totalKwh = zoneSeries.reduce(
        (sum, item) => sum + Number(item.currentKwh ?? 0),
        0,
      );

      return {
        zone: zone.zoneName,
        consumption: Number(totalKwh.toFixed(1)),
      };
    });
  }, [zones, consumption]);

  const activeMeters = overview.activeMeters;
  const deactivatedMeters = overview.deactivatedMeters;

  return (
    <div className="space-y-6">
      <PageHeader
        eyebrow="Enterprise"
        title="Meter Management"
        subtitle="Monitor and manage smart meters across all distribution zones."
      />

      {error && (
        <div className="rounded-xl border border-destructive/25 bg-destructive-soft p-4 text-[13px] text-destructive">
          {error}
        </div>
      )}

      {/* Summary Cards */}
      <div className="grid gap-4 sm:grid-cols-2 xl:grid-cols-3">
        <StatCard
          label="Total Meters"
          value={overview.totalMeters}
          icon={Gauge}
          caption="Across all distribution zones"
        />

        <StatCard
          label="Active Meters"
          value={activeMeters}
          icon={Zap}
          caption="Operational meters"
        />

        <StatCard
          label="Deactivated Meters"
          value={deactivatedMeters}
          icon={AlertTriangle}
          tone={deactivatedMeters > 0 ? "alert" : "default"}
          caption="Meters requiring attention"
        />
      </div>

      {/* Consumption by Zone Chart (§3.8) */}
      <ChartCard
        title="Consumption by Zone"
        description="Monthly aggregated energy consumption across distribution zones"
      >
        <div className="h-[260px]">
          {zoneConsumptionChartData.length > 0 ? (
            <ResponsiveContainer width="100%" height="100%">
              <BarChart
                data={zoneConsumptionChartData}
                margin={{ top: 8, right: 8, left: -12, bottom: 0 }}
              >
                <CartesianGrid vertical={false} stroke="var(--chart-grid)" />
                <XAxis
                  dataKey="zone"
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
                    const value = Number(payload[0]?.value ?? 0);
                    return (
                      <ChartTooltipCard
                        title={String(label)}
                        rows={[
                          {
                            label: "Monthly Usage",
                            value: `${value.toLocaleString("en-IN")} kWh`,
                            color: "var(--chart-1)",
                          },
                        ]}
                      />
                    );
                  }}
                />
                <Bar
                  dataKey="consumption"
                  fill="var(--chart-1)"
                  radius={[4, 4, 1, 1]}
                  maxBarSize={36}
                />
              </BarChart>
            </ResponsiveContainer>
          ) : (
            <EmptyState
              title="No zone consumption data"
              description="Consumption by zone will appear here once meter readings sync."
              className="h-full"
            />
          )}
        </div>
      </ChartCard>

      {/* Shared MeterTable with Zone column & filter (§3.8) */}
      <MeterTable
        rows={meterRows}
        loading={loading}
        showZoneColumn
        zoneFilter={zoneFilter}
        onZoneFilterChange={(val) => {
          updateTableParams({ zoneId: val === "all" ? null : val, page: null });
        }}
        zoneOptions={zoneOptions}
        searchValue={search}
        onSearchChange={(val) => {
          updateTableParams({ search: val || null, page: null }, true);
        }}
        searchPlaceholder="Search meter ID, owner, or zone..."
        statusFilter={statusFilter}
        onStatusFilterChange={(val) => {
          updateTableParams({ status: val === "all" ? null : val, page: null });
        }}
        currentPage={currentPage}
        pageSize={PAGE_SIZE}
        totalRecords={totalRecords}
        onPageChange={(page) => updateTableParams({ page: page > 1 ? String(page) : null })}
        onViewDetails={(meter) => setSelectedMeter(meter)}
        onEdit={() =>
          toast.info(
            `Meter editing is unavailable until the meter write APIs are ready.`,
          )
        }
        onToggleStatus={(meter) => setToggleTarget(meter)}
        empty={
          <EmptyState
            icon={Gauge}
            title="No meters found"
            description="No smart meters match your current search or filter criteria."
          />
        }
      />

      {/* Meter Details Modal */}
      <Modal
        open={Boolean(selectedMeter)}
        onOpenChange={(open) => {
          if (!open) setSelectedMeter(null);
        }}
        title={selectedMeter?.meterNumber ?? "Meter details"}
        description={selectedMeter?.zoneName}
        size="md"
      >
        {selectedMeter && (
          <div className="space-y-3 text-[13px]">
            <div className="flex justify-between gap-4">
              <span className="text-muted-foreground">Owner</span>
              <span className="font-medium text-foreground">
                {selectedMeter.ownerName}
              </span>
            </div>
            <div className="flex justify-between gap-4">
              <span className="text-muted-foreground">Zone</span>
              <span className="font-medium text-foreground">
                {selectedMeter.zoneName}
              </span>
            </div>
            <div className="flex justify-between gap-4">
              <span className="text-muted-foreground">Address</span>
              <span className="text-right font-medium text-foreground">
                {selectedMeter.address ?? "—"}
              </span>
            </div>
            <div className="flex justify-between gap-4">
              <span className="text-muted-foreground">Tariff Category</span>
              <span className="font-medium text-foreground">
                {selectedMeter.tariffCategory ?? "—"}
              </span>
            </div>
            <div className="flex justify-between gap-4">
              <span className="text-muted-foreground">Last Reading</span>
              <span className="num font-medium text-foreground">
                {selectedMeter.lastReading.toLocaleString("en-IN")} kWh
              </span>
            </div>
            <div className="flex justify-between gap-4">
              <span className="text-muted-foreground">Status</span>
              <StatusBadge status={selectedMeter.status} />
            </div>
          </div>
        )}
      </Modal>

      {/* Activate / Deactivate ConfirmDialog */}
      <ConfirmDialog
        open={Boolean(toggleTarget)}
        onOpenChange={(open) => {
          if (!open) setToggleTarget(null);
        }}
        title={
          toggleTarget?.status === "Active"
            ? `Deactivate ${toggleTarget.meterNumber}?`
            : `Activate ${toggleTarget?.meterNumber}?`
        }
        description="This previews the confirmation workflow. Meter status APIs are pending, so no change will be saved."
        confirmText={
          toggleTarget?.status === "Active" ? "Deactivate" : "Activate"
        }
        variant={toggleTarget?.status === "Active" ? "destructive" : "default"}
        onConfirm={() => {
          if (toggleTarget) {
            toast.info(
              `Status change for ${toggleTarget.meterNumber} was not applied because meter status APIs are pending.`,
            );
          }
          setToggleTarget(null);
        }}
      />
    </div>
  );
}
