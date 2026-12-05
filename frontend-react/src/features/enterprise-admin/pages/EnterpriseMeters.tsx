import { useCallback, useEffect, useMemo, useState, type FormEvent } from "react";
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
  Button,
  EmptyState,
  Input,
  Label,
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
import { getZoneConsumers, updateMeter, updateMeterStatus } from "../services/enterpriseManagementService";
import { isApiError } from "../../../shared/types/api";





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
  const [editingMeter, setEditingMeter] = useState<MeterTableRow | null>(null);
  const [meterForm, setMeterForm] = useState({ meterNumber: "", ownerUserId: "", zoneId: "", address: "", installedDate: "", tariffCategory: "", lastReading: "" });
  const [consumers, setConsumers] = useState<Array<{ userId: number; fullName: string }>>([]);
  const [saving, setSaving] = useState(false);
  const [writeErrors, setWriteErrors] = useState<Record<string, string>>({});
  const [statusSaving, setStatusSaving] = useState(false);
  const [refreshKey, setRefreshKey] = useState(0);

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
  }, [currentPage, search, statusFilter, zoneFilter, refreshKey]);

  const openMeterEdit = async (meter: MeterTableRow) => {
    setEditingMeter(meter);
    setWriteErrors({});
    setMeterForm({ meterNumber: meter.meterNumber, ownerUserId: String(meter.ownerUserId), zoneId: String(meter.zoneId), address: meter.address ?? "", installedDate: meter.installedDate ?? "", tariffCategory: meter.tariffCategory ?? "", lastReading: String(meter.lastReading ?? "") });
    try { setConsumers((await getZoneConsumers(meter.zoneId)).data.items); }
    catch (err) { toast.error(err instanceof Error ? err.message : "Unable to load eligible consumers."); }
  };

  const saveMeter = async (event: FormEvent<HTMLFormElement>) => {
    event.preventDefault(); if (!editingMeter) return;
    setSaving(true);
    try {
      await updateMeter(editingMeter.meterId, { meterNumber: meterForm.meterNumber.trim(), ownerUserId: Number(meterForm.ownerUserId), zoneId: Number(meterForm.zoneId), address: meterForm.address.trim() || undefined, installedDate: meterForm.installedDate || undefined, tariffCategory: meterForm.tariffCategory.trim() || undefined, lastReading: meterForm.lastReading === "" ? undefined : Number(meterForm.lastReading) });
      toast.success("Meter updated."); setEditingMeter(null); setRefreshKey((key) => key + 1);
    } catch (err) { if (isApiError(err)) setWriteErrors(Object.fromEntries(Object.entries(err.fieldErrors).map(([key, messages]) => [(key.split(".").at(-1) ?? key).toLowerCase(), messages[0] ?? "Check this value."]))); toast.error(err instanceof Error ? err.message : "Unable to update meter."); }
    finally { setSaving(false); }
  };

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
        onEdit={(meter) => void openMeterEdit(meter)}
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
      <Modal open={Boolean(editingMeter)} onOpenChange={(open) => { if (!open) setEditingMeter(null); }} title="Edit meter" description="Update the meter, zone and consumer assignment." size="md">
        {editingMeter && <form className="space-y-4" onSubmit={(event) => void saveMeter(event)}>
          <div className="space-y-1.5"><Label htmlFor="meter-number">Meter number</Label><Input id="meter-number" required maxLength={50} value={meterForm.meterNumber} onChange={(e) => setMeterForm({ ...meterForm, meterNumber: e.target.value })} />{writeErrors.meternumber && <p className="text-xs text-destructive">{writeErrors.meternumber}</p>}</div>
          <div className="space-y-1.5"><Label htmlFor="meter-zone">Zone</Label><select id="meter-zone" className="w-full rounded-lg border border-border bg-background px-3 py-2 text-sm" value={meterForm.zoneId} onChange={async (e) => { const zoneId=e.target.value; setMeterForm({ ...meterForm, zoneId, ownerUserId: "" }); try { setConsumers((await getZoneConsumers(Number(zoneId))).data.items); } catch (err) { toast.error(err instanceof Error ? err.message : "Unable to load consumers."); } }} required>{zones.map((zone) => <option key={zone.zoneId} value={zone.zoneId}>{zone.zoneName}</option>)}</select></div>
          <div className="space-y-1.5"><Label htmlFor="meter-owner">Active consumer</Label><select id="meter-owner" className="w-full rounded-lg border border-border bg-background px-3 py-2 text-sm" value={meterForm.ownerUserId} onChange={(e) => setMeterForm({ ...meterForm, ownerUserId: e.target.value })} required><option value="">Select consumer</option>{consumers.map((consumer) => <option key={consumer.userId} value={consumer.userId}>{consumer.fullName}</option>)}</select>{writeErrors.owneruserid && <p className="text-xs text-destructive">{writeErrors.owneruserid}</p>}</div>
          <div className="space-y-1.5"><Label htmlFor="meter-address">Address</Label><Input id="meter-address" maxLength={300} value={meterForm.address} onChange={(e) => setMeterForm({ ...meterForm, address: e.target.value })} /></div>
          <div className="grid grid-cols-2 gap-3"><div className="space-y-1.5"><Label htmlFor="meter-installed">Installed date</Label><Input id="meter-installed" type="date" value={meterForm.installedDate} onChange={(e) => setMeterForm({ ...meterForm, installedDate: e.target.value })} /></div><div className="space-y-1.5"><Label htmlFor="meter-tariff">Tariff category</Label><Input id="meter-tariff" maxLength={50} value={meterForm.tariffCategory} onChange={(e) => setMeterForm({ ...meterForm, tariffCategory: e.target.value })} /></div></div>
          <div className="space-y-1.5"><Label htmlFor="meter-reading">Last reading (kWh)</Label><Input id="meter-reading" type="number" min="0" step="0.01" value={meterForm.lastReading} onChange={(e) => setMeterForm({ ...meterForm, lastReading: e.target.value })} /></div>
          <div className="flex justify-end gap-2"><Button type="button" variant="outline" onClick={() => setEditingMeter(null)}>Cancel</Button><Button type="submit" disabled={saving}>{saving ? "Saving…" : "Save changes"}</Button></div>
        </form>}
      </Modal>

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
        description="Change this meter’s operational status?"
        confirmText={
          toggleTarget?.status === "Active" ? "Deactivate" : "Activate"
        }
        variant={toggleTarget?.status === "Active" ? "destructive" : "default"}
        loading={statusSaving}
        onConfirm={() => { if (!toggleTarget) return; setStatusSaving(true); void updateMeterStatus(toggleTarget.meterId, toggleTarget.status === "Active" ? "Deactivated" : "Active").then(() => { toast.success("Meter status updated."); setRefreshKey((key) => key + 1); }).catch((err: unknown) => toast.error(err instanceof Error ? err.message : "Unable to update status.")).finally(() => { setStatusSaving(false); setToggleTarget(null); }); }}
      />
    </div>
  );
}
