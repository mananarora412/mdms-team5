import { useCallback, useEffect, useState } from "react";
import { useLocation, useNavigate, useSearchParams } from "react-router-dom";
import { Gauge, Plus } from "lucide-react";
import {
  Button,
  ConfirmDialog,
  EmptyState,
  MeterTable,
  PageHeader,
  toast,
} from "../../../shared/components";
import { ROUTES } from "../../../app/routePaths";
import { useZone } from "../context/zoneContext";
import {
  getZoneConsumers,
  getZoneMetersPage,
} from "../services/zoneMeterService";
import type {
  MeterSortColumn,
  MeterStatusFilter,
  SortDirection,
  ZoneConsumerOption,
  ZoneMeterRow,
} from "../types/meter";
import {
  MeterFormModal,
  type MeterFormValues,
} from "../components/MeterFormModal";

const PAGE_SIZE = 10;

interface ZoneMetersLocationState {
  openAddMeter?: boolean;
}

export default function ZoneMetersPage() {
  const navigate = useNavigate();
  const location = useLocation();
  const [searchParams, setSearchParams] = useSearchParams();
  const {
    zoneId,
    zone,
    isLoading: isZoneLoading,
    error: zoneError,
    refresh: refreshZone,
  } = useZone();

  const [consumers, setConsumers] = useState<ZoneConsumerOption[]>([]);
  const [settledConsumersKey, setSettledConsumersKey] = useState<string | null>(
    null,
  );

  const [rows, setRows] = useState<ZoneMeterRow[]>([]);
  const [totalRecords, setTotalRecords] = useState(0);
  const [totalZoneMeters, setTotalZoneMeters] = useState(0);
  const [settledQueryKey, setSettledQueryKey] = useState<string | null>(null);
  const [error, setError] = useState<string | null>(null);
  const [reloadTick, setReloadTick] = useState(0);

  // Query state is reflected in the URL so refresh, Back and Forward preserve the table view.
  const searchInput = searchParams.get("search") ?? "";
  const rawStatus = searchParams.get("status");
  const statusFilter: MeterStatusFilter =
    rawStatus === "Active" || rawStatus === "Deactivated" ? rawStatus : "all";
  const rawSort = searchParams.get("sortBy");
  const sortColumn: MeterSortColumn | null =
    rawSort === "meterNumber" || rawSort === "ownerName" || rawSort === "status" || rawSort === "lastReading"
      ? rawSort
      : null;
  const rawDirection = searchParams.get("sortDir");
  const sortDirection: SortDirection | null = rawDirection === "asc" || rawDirection === "desc"
    ? rawDirection
    : null;
  const parsedPage = Number(searchParams.get("page"));
  const currentPage = Number.isInteger(parsedPage) && parsedPage > 0 ? parsedPage : 1;
  const [debouncedSearch, setDebouncedSearch] = useState(searchInput);

  const shouldOpenAddOnMount = Boolean(
    (location.state as ZoneMetersLocationState | null)?.openAddMeter ||
      new URLSearchParams(location.search).get("action") === "add",
  );

  // Modal & ConfirmDialog state
  const [formOpen, setFormOpen] = useState(shouldOpenAddOnMount);
  const [formMode, setFormMode] = useState<"add" | "edit">("add");
  const [editingMeter, setEditingMeter] = useState<ZoneMeterRow | null>(null);
  const [toggleTarget, setToggleTarget] = useState<ZoneMeterRow | null>(null);

  // Clear navigation state/query param after consuming it so refresh doesn't re-open
  useEffect(() => {
    if (shouldOpenAddOnMount) {
      navigate(location.pathname, { replace: true, state: null });
    }
  }, [shouldOpenAddOnMount, location.pathname, navigate]);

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

  // Keep the URL as the source of truth; delay only the service query while typing.
  useEffect(() => {
    const timer = window.setTimeout(() => setDebouncedSearch(searchInput), 250);
    return () => window.clearTimeout(timer);
  }, [searchInput]);

  const consumersKey = `${zoneId}-${reloadTick}`;
  const consumersLoaded = settledConsumersKey === consumersKey;

  // Load zone consumers once per zoneId (for owner-name resolution and Add/Edit dropdown)
  useEffect(() => {
    if (!zoneId) return;
    let active = true;

    getZoneConsumers(zoneId)
      .then((result) => {
        if (!active) return;
        setError(null);
        setConsumers(result);
        setSettledConsumersKey(consumersKey);
      })
      .catch((err: unknown) => {
        if (!active) return;
        setError(
          err instanceof Error
            ? err.message
            : "Failed to load zone customer directory.",
        );
        setSettledConsumersKey(consumersKey);
      });

    return () => {
      active = false;
    };
  }, [zoneId, consumersKey]);

  const queryKey = JSON.stringify({
    zoneId,
    debouncedSearch,
    statusFilter,
    sortColumn,
    sortDirection,
    currentPage,
    reloadTick,
  });

  // Fetch paginated meters whenever query state or consumers change
  useEffect(() => {
    if (!zoneId || !consumersLoaded) return;
    let active = true;

    getZoneMetersPage(
      {
        zoneId,
        search: debouncedSearch,
        status: statusFilter,
        sortColumn,
        sortDirection,
        page: currentPage,
        pageSize: PAGE_SIZE,
      },
    )
      .then((result) => {
        if (!active) return;
        setError(null);
        setRows(result.rows);
        setTotalRecords(result.totalRecords);
        setTotalZoneMeters(result.totalZoneMeters);
        setSettledQueryKey(queryKey);
      })
      .catch((err: unknown) => {
        if (!active) return;
        setError(
          err instanceof Error
            ? err.message
            : "Failed to load meters for this zone.",
        );
        setSettledQueryKey(queryKey);
      });

    return () => {
      active = false;
    };
  }, [
    zoneId,
    consumersLoaded,
    consumers,
    debouncedSearch,
    statusFilter,
    sortColumn,
    sortDirection,
    currentPage,
    queryKey,
  ]);

  const handleSearchChange = useCallback((value: string) => {
    updateTableParams({ search: value || null, page: null }, true);
  }, [updateTableParams]);

  const handleStatusFilterChange = useCallback((value: string) => {
    updateTableParams({ status: value === "all" ? null : value, page: null });
  }, [updateTableParams]);

  const handleSortChange = useCallback(
    (columnKey: string, direction: "asc" | "desc" | null) => {
      updateTableParams({
        sortBy: direction ? columnKey : null,
        sortDir: direction,
        page: null,
      });
    },
    [updateTableParams],
  );

  const handleResetFilters = useCallback(() => {
    setDebouncedSearch("");
    updateTableParams({ search: null, status: null, page: null });
  }, [setDebouncedSearch, updateTableParams]);

  const handlePageChange = useCallback((page: number) => {
    updateTableParams({ page: page > 1 ? String(page) : null });
  }, [updateTableParams]);

  const handleOpenAdd = useCallback(() => {
    setFormMode("add");
    setEditingMeter(null);
    setFormOpen(true);
  }, [setEditingMeter, setFormMode, setFormOpen]);

  const handleOpenEdit = useCallback((meter: ZoneMeterRow) => {
    setFormMode("edit");
    setEditingMeter(meter);
    setFormOpen(true);
  }, [setEditingMeter, setFormMode, setFormOpen]);

  const handleViewDetails = useCallback(
    (meter: ZoneMeterRow) => {
      navigate(
        ROUTES.ZONE.METER_DETAILS.replace(":meterId", String(meter.meterId)),
      );
    },
    [navigate],
  );

  const handleValidatedSubmit = useCallback(
    (mode: "add" | "edit", values: MeterFormValues) => {
      setFormOpen(false);
      toast.info(
        mode === "add"
          ? `Validation passed for ${values.meterNumber}. Nothing was saved because meter write APIs are pending.`
          : `Validation passed for ${values.meterNumber}. Changes were not saved because meter write APIs are pending.`,
      );
    },
    [setFormOpen],
  );

  const handleConfirmToggleStatus = useCallback(() => {
    if (!toggleTarget) return;
    const actionLabel =
      toggleTarget.status === "Active" ? "Deactivation" : "Activation";
    const meterNumber = toggleTarget.meterNumber;
    setToggleTarget(null);
    toast.info(
      `${actionLabel} confirmed for ${meterNumber}. Nothing changed because meter status APIs are pending.`,
    );
  }, [setToggleTarget, toggleTarget]);

  const combinedError = zoneError ?? error;
  const loading = isZoneLoading || (Boolean(zoneId) && (!consumersLoaded || settledQueryKey !== queryKey));
  const hasActiveFilters =
    debouncedSearch.trim().length > 0 || statusFilter !== "all";

  const emptyStateNode =
    totalZoneMeters === 0 && !hasActiveFilters ? (
      <EmptyState
        icon={Gauge}
        title="No meters in this zone"
        description="There are currently no smart meters registered under this zone."
        action={
          <Button size="sm" onClick={handleOpenAdd}>
            <Plus className="mr-1.5 size-3.5" />
            Add Meter
          </Button>
        }
      />
    ) : (
      <EmptyState
        icon={Gauge}
        title="No matching meters"
        description="No meters match your current search query or status filter."
        action={
          <Button variant="outline" size="sm" onClick={handleResetFilters}>
            Clear filters
          </Button>
        }
      />
    );

  return (
    <div className="space-y-6">
      <PageHeader
        eyebrow={
          zone ? `${zone.zoneName} Zone · ${zone.pincode}` : "Zone Administration"
        }
        title="Meter Management"
        subtitle="Inspect smart meters assigned to your zone, filter by operational status, and validate meter records."
        actions={
          <Button size="sm" onClick={handleOpenAdd}>
            <Plus className="mr-1.5 size-3.5" />
            Add Meter
          </Button>
        }
      />

      {combinedError && (
        <div className="panel flex flex-wrap items-center justify-between gap-4 border-destructive/30 bg-destructive-soft/40 p-4">
          <div>
            <p className="text-sm font-medium text-foreground">
              Unable to load Zone Meters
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
              setReloadTick((t) => t + 1);
            }}
          >
            Retry
          </Button>
        </div>
      )}

      <MeterTable<ZoneMeterRow>
        rows={rows}
        loading={loading}
        showZoneColumn={false}
        searchValue={searchInput}
        onSearchChange={handleSearchChange}
        searchPlaceholder="Search by meter ID or owner..."
        statusFilter={statusFilter}
        onStatusFilterChange={handleStatusFilterChange}
        sortColumn={sortColumn}
        sortDirection={sortDirection}
        onSortChange={handleSortChange}
        currentPage={currentPage}
        pageSize={PAGE_SIZE}
        totalRecords={totalRecords}
        onPageChange={handlePageChange}
        onViewDetails={handleViewDetails}
        onEdit={handleOpenEdit}
        onToggleStatus={setToggleTarget}
        onRowClick={handleViewDetails}
        empty={emptyStateNode}
      />

      <MeterFormModal
        open={formOpen}
        onOpenChange={setFormOpen}
        mode={formMode}
        zoneName={zone?.zoneName}
        consumers={consumers}
        initialMeter={editingMeter}
        onValidatedSubmit={handleValidatedSubmit}
      />

      <ConfirmDialog
        open={Boolean(toggleTarget)}
        onOpenChange={(open) => {
          if (!open) setToggleTarget(null);
        }}
        title={
          toggleTarget?.status === "Active"
            ? `Deactivate ${toggleTarget.meterNumber}?`
            : `Activate ${toggleTarget?.meterNumber ?? "meter"}?`
        }
        description={
          toggleTarget?.status === "Active"
            ? `This previews deactivation for ${toggleTarget.meterNumber} (${toggleTarget.ownerName}). Meter status APIs are pending, so no change will be saved.`
            : `This previews activation for ${toggleTarget?.meterNumber ?? ""} (${toggleTarget?.ownerName ?? ""}). Meter status APIs are pending, so no change will be saved.`
        }
        confirmText={
          toggleTarget?.status === "Active" ? "Deactivate" : "Activate"
        }
        variant={
          toggleTarget?.status === "Active" ? "destructive" : "default"
        }
        onConfirm={handleConfirmToggleStatus}
      />
    </div>
  );
}
