import { useCallback, useEffect, useMemo, useState } from "react";
import { useNavigate, useSearchParams } from "react-router-dom";
import { Eye, Users } from "lucide-react";
import {
  Button,
  DataTable,
  EmptyState,
  PageHeader,
  StatusBadge,
  type Column,
  type RowActionItem,
} from "../../../shared/components";
import { ROUTES } from "../../../app/routePaths";
import { useZone } from "../context/zoneContext";
import { getZoneUsersPage } from "../services/zoneUserService";
import type {
  UserSortDirection,
  ZoneCustomerRow,
  ZoneUserSortColumn,
} from "../types/user";
import { CustomerDetailsModal } from "../components/CustomerDetailsModal";

const PAGE_SIZE = 10;

export default function ZoneUsersPage() {
  const navigate = useNavigate();
  const [searchParams, setSearchParams] = useSearchParams();
  const {
    zoneId,
    zone,
    isLoading: isZoneLoading,
    error: zoneError,
    refresh: refreshZone,
  } = useZone();

  const [rows, setRows] = useState<ZoneCustomerRow[]>([]);
  const [totalRecords, setTotalRecords] = useState(0);
  const [totalZoneConsumers, setTotalZoneConsumers] = useState(0);
  const [settledQueryKey, setSettledQueryKey] = useState<string | null>(null);
  const [error, setError] = useState<string | null>(null);
  const [reloadTick, setReloadTick] = useState(0);

  // Query state is reflected in the URL so refresh, Back and Forward preserve the table view.
  const searchInput = searchParams.get("search") ?? "";
  const rawSort = searchParams.get("sortBy");
  const sortColumn: ZoneUserSortColumn | null =
    rawSort === "userId" || rawSort === "fullName" || rawSort === "email" || rawSort === "meterCount" || rawSort === "status"
      ? rawSort
      : null;
  const rawDirection = searchParams.get("sortDir");
  const sortDirection: UserSortDirection | null = rawDirection === "asc" || rawDirection === "desc"
    ? rawDirection
    : null;
  const parsedPage = Number(searchParams.get("page"));
  const currentPage = Number.isInteger(parsedPage) && parsedPage > 0 ? parsedPage : 1;
  const [debouncedSearch, setDebouncedSearch] = useState(searchInput);

  // View Customer modal state
  const [selectedCustomer, setSelectedCustomer] =
    useState<ZoneCustomerRow | null>(null);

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

  useEffect(() => {
    const timer = window.setTimeout(() => setDebouncedSearch(searchInput), 250);
    return () => window.clearTimeout(timer);
  }, [searchInput]);

  const queryKey = JSON.stringify({
    zoneId,
    debouncedSearch,
    sortColumn,
    sortDirection,
    currentPage,
    reloadTick,
  });

  useEffect(() => {
    if (!zoneId) return;
    let active = true;

    getZoneUsersPage({
      zoneId,
      search: debouncedSearch,
      sortColumn,
      sortDirection,
      page: currentPage,
      pageSize: PAGE_SIZE,
    })
      .then((result) => {
        if (!active) return;
        setError(null);
        setRows(result.rows);
        setTotalRecords(result.totalRecords);
        setTotalZoneConsumers(result.totalZoneConsumers);
        setSettledQueryKey(queryKey);
      })
      .catch((err: unknown) => {
        if (!active) return;
        setError(
          err instanceof Error
            ? err.message
            : "Failed to load customers for this zone.",
        );
        setSettledQueryKey(queryKey);
      });

    return () => {
      active = false;
    };
  }, [
    zoneId,
    debouncedSearch,
    sortColumn,
    sortDirection,
    currentPage,
    queryKey,
  ]);

  const handleSearchChange = useCallback((value: string) => {
    updateTableParams({ search: value || null, page: null }, true);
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

  const handleClearSearch = useCallback(() => {
    setDebouncedSearch("");
    updateTableParams({ search: null, page: null });
  }, [setDebouncedSearch, updateTableParams]);

  const handlePageChange = useCallback((page: number) => {
    updateTableParams({ page: page > 1 ? String(page) : null });
  }, [updateTableParams]);

  const handleViewMeter = useCallback(
    (meterId: number) => {
      setSelectedCustomer(null);
      navigate(ROUTES.ZONE.METER_DETAILS.replace(":meterId", String(meterId)));
    },
    [navigate, setSelectedCustomer],
  );

  const columns = useMemo<Column<ZoneCustomerRow>[]>(
    () => [
      {
        key: "userId",
        header: "Customer ID",
        sortable: true,
        width: "120px",
        cell: (row) => (
          <span className="num font-mono font-medium text-foreground">
            #{row.userId}
          </span>
        ),
      },
      {
        key: "fullName",
        header: "Name",
        sortable: true,
        cell: (row) => (
          <span className="font-medium text-foreground">{row.fullName}</span>
        ),
      },
      {
        key: "email",
        header: "Email",
        sortable: true,
        cell: (row) => (
          <span className="text-muted-foreground">{row.email}</span>
        ),
      },
      {
        key: "phone",
        header: "Phone",
        width: "140px",
        cell: (row) => (
          <span className="num text-muted-foreground">{row.phone}</span>
        ),
      },
      {
        key: "meterCount",
        header: "Meters",
        sortable: true,
        align: "right",
        width: "110px",
        cell: (row) => (
          <span className="num font-medium text-foreground">
            {row.meterCount}
          </span>
        ),
      },
      {
        key: "status",
        header: "Status",
        sortable: true,
        align: "center",
        width: "130px",
        cell: (row) => <StatusBadge status={row.status} />,
      },
    ],
    [],
  );

  const getRowActions = useCallback(
    (row: ZoneCustomerRow): RowActionItem[] => [
      {
        label: "View",
        icon: Eye,
        onClick: () => setSelectedCustomer(row),
      },
    ],
    [setSelectedCustomer],
  );

  const combinedError = zoneError ?? error;
  const loading = isZoneLoading || (Boolean(zoneId) && settledQueryKey !== queryKey);
  const hasSearch = debouncedSearch.trim().length > 0;

  const emptyStateNode =
    totalZoneConsumers === 0 && !hasSearch ? (
      <EmptyState
        icon={Users}
        title="No customers in this zone"
        description="There are currently no consumer accounts registered under this zone."
      />
    ) : (
      <EmptyState
        icon={Users}
        title="No matching customers"
        description="No customers match your current search query."
        action={
          <Button variant="outline" size="sm" onClick={handleClearSearch}>
            Clear search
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
        title="User Management"
        subtitle="View consumer accounts in your zone, contact details, and associated smart meters."
      />

      {combinedError && (
        <div className="panel flex flex-wrap items-center justify-between gap-4 border-destructive/30 bg-destructive-soft/40 p-4">
          <div>
            <p className="text-sm font-medium text-foreground">
              Unable to load Zone Customers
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

      <DataTable<ZoneCustomerRow>
        columns={columns}
        rows={rows}
        getRowKey={(row) => String(row.userId)}
        loading={loading}
        loadingRowCount={PAGE_SIZE}
        searchValue={searchInput}
        onSearchChange={handleSearchChange}
        searchPlaceholder="Search by ID, name, email, or phone..."
        sortColumn={sortColumn}
        sortDirection={sortDirection}
        onSortChange={handleSortChange}
        currentPage={currentPage}
        pageSize={PAGE_SIZE}
        totalRecords={totalRecords}
        onPageChange={handlePageChange}
        rowActions={getRowActions}
        onRowClick={setSelectedCustomer}
        empty={emptyStateNode}
      />

      <CustomerDetailsModal
        open={Boolean(selectedCustomer)}
        onOpenChange={(open) => {
          if (!open) setSelectedCustomer(null);
        }}
        zoneId={zoneId}
        customer={selectedCustomer}
        onViewMeter={handleViewMeter}
      />
    </div>
  );
}
