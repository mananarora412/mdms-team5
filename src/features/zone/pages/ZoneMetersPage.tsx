import { useCallback, useEffect, useState } from "react";
import { useLocation, useNavigate } from "react-router-dom";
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

  // Query state
  const [searchInput, setSearchInput] = useState("");
  const [debouncedSearch, setDebouncedSearch] = useState("");
  const [statusFilter, setStatusFilter] = useState<MeterStatusFilter>("all");
  const [sortColumn, setSortColumn] = useState<MeterSortColumn | null>(
    "meterNumber",
  );
  const [sortDirection, setSortDirection] = useState<SortDirection | null>(
    "asc",
  );
  const [currentPage, setCurrentPage] = useState(1);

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

  // Debounce search input
  useEffect(() => {
    const timer = window.setTimeout(() => {
      setDebouncedSearch(searchInput);
    }, 250);
    return () => window.clearTimeout(timer);
  }, [searchInput]);

  const consumersKey = `${zoneId}-${reloadTick}`;
  const consumersLoaded = settledConsumersKey === consumersKey;

  // Load zone consumers once per zoneId (for owner-name resolution and Add/Edit dropdown)
  useEffect(() => {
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
    if (!consumersLoaded) return;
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
      consumers,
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
    setSearchInput(value);
    setCurrentPage(1);
  }, []);

  const handleStatusFilterChange = useCallback((value: string) => {
    setStatusFilter(value as MeterStatusFilter);
    setCurrentPage(1);
  }, []);

  const handleSortChange = useCallback(
    (columnKey: string, direction: "asc" | "desc" | null) => {
      setSortColumn(direction ? (columnKey as MeterSortColumn) : null);
      setSortDirection(direction);
      setCurrentPage(1);
    },
    [],
  );

  const handleResetFilters = useCallback(() => {
    setSearchInput("");
    setDebouncedSearch("");
    setStatusFilter("all");
    setCurrentPage(1);
  }, []);

  const handleOpenAdd = useCallback(() => {
    setFormMode("add");
    setEditingMeter(null);
    setFormOpen(true);
  }, []);

  const handleOpenEdit = useCallback((meter: ZoneMeterRow) => {
    setFormMode("edit");
    setEditingMeter(meter);
    setFormOpen(true);
  }, []);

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
          ? `Validation passed for ${values.meterNumber}. New meters are not persisted in Phase 1 (read-only mode).`
          : `Validation passed for ${values.meterNumber}. Edits are not persisted in Phase 1 (read-only mode).`,
      );
    },
    [],
  );

  const handleConfirmToggleStatus = useCallback(() => {
    if (!toggleTarget) return;
    const actionLabel =
      toggleTarget.status === "Active" ? "Deactivation" : "Activation";
    const meterNumber = toggleTarget.meterNumber;
    setToggleTarget(null);
    toast.info(
      `${actionLabel} confirmed for ${meterNumber}. Status changes are not persisted in Phase 1 (read-only mode).`,
    );
  }, [toggleTarget]);

  const combinedError = zoneError ?? error;
  const loading = isZoneLoading || !consumersLoaded || settledQueryKey !== queryKey;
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
        onPageChange={setCurrentPage}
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
            ? `This will mark meter ${toggleTarget.meterNumber} (${toggleTarget.ownerName}) as deactivated. In Phase 1 read-only mode, this confirmation will not persist to the server.`
            : `This will mark meter ${toggleTarget?.meterNumber ?? ""} (${toggleTarget?.ownerName ?? ""}) as active. In Phase 1 read-only mode, this confirmation will not persist to the server.`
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
