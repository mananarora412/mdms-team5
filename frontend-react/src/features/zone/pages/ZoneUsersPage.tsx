import { useCallback, useEffect, useMemo, useState } from "react";
import { useNavigate, useSearchParams } from "react-router-dom";
import { Eye, Mail, Pencil, Power, Upload, UserPlus, Users } from "lucide-react";
import {
  Button,
  ConfirmDialog,
  DataTable,
  EmptyState,
  PageHeader,
  StatusBadge,
  toast,
  type Column,
  type RowActionItem,
} from "../../../shared/components";
import { ROUTES } from "../../../app/routePaths";
import { useZone } from "../context/zoneContext";
import {
  createZoneCustomer,
  getZoneUsersPage,
  resendZoneCustomerSetup,
  updateZoneCustomer,
  updateZoneCustomerStatus,
} from "../services/zoneUserService";
import type {
  UserSortDirection,
  ZoneCustomerMutationResult,
  ZoneCustomerRow,
  ZoneUserSortColumn,
} from "../types/user";
import { CustomerDetailsModal } from "../components/CustomerDetailsModal";
import {
  CustomerFormModal,
  type CustomerFormErrors,
  type CustomerFormValues,
} from "../components/CustomerFormModal";
import { CsvImportModal } from "../components/CsvImportModal";
import { extractFormApiError, getApiErrorMessage } from "../utils/apiErrorHelpers";

const PAGE_SIZE = 10;

function showSetupEmailToast(
  verb: "created" | "setup link re-sent",
  result: ZoneCustomerMutationResult,
) {
  const { user, emailDeliveryStatus, emailDeliveryMessage } = result;
  if (emailDeliveryStatus === "Failed") {
    toast.warning(
      verb === "created"
        ? `Customer ${user.fullName} created, but the setup email failed to send (${emailDeliveryMessage ?? "check SMTP configuration"}). You can use Resend Setup Link to try again.`
        : `Setup link regenerated for ${user.fullName}, but email delivery failed (${emailDeliveryMessage ?? "check SMTP configuration"}).`,
    );
    return;
  }

  if (emailDeliveryStatus === "SimulatedInDevelopment") {
    toast.success(
      verb === "created"
        ? `Customer ${user.fullName} created (${user.email}). Setup link logged in backend development console.`
        : `Setup link refreshed for ${user.fullName} and logged in backend development console.`,
    );
    return;
  }

  toast.success(
    verb === "created"
      ? `Customer ${user.fullName} created. Setup email sent to ${user.email}.`
      : `Setup link sent to ${user.email}.`,
  );
}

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

  // View / Add / Edit / Status / Resend modals
  const [selectedCustomer, setSelectedCustomer] =
    useState<ZoneCustomerRow | null>(null);
  const [formOpen, setFormOpen] = useState(false);
  const [formMode, setFormMode] = useState<"add" | "edit">("add");
  const [editingCustomer, setEditingCustomer] =
    useState<ZoneCustomerRow | null>(null);
  const [formSubmitting, setFormSubmitting] = useState(false);
  const [formServerError, setFormServerError] = useState<string | null>(null);
  const [formServerErrors, setFormServerErrors] = useState<CustomerFormErrors>({});

  const [toggleTarget, setToggleTarget] = useState<ZoneCustomerRow | null>(null);
  const [toggleSubmitting, setToggleSubmitting] = useState(false);
  const [resendTarget, setResendTarget] = useState<ZoneCustomerRow | null>(null);
  const [resendSubmitting, setResendSubmitting] = useState(false);
  const [importOpen, setImportOpen] = useState(false);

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

  const clearServerFormFeedback = useCallback(
    (field?: keyof CustomerFormValues) => {
      setFormServerError(null);
      if (field) {
        setFormServerErrors((prev) => {
          if (!prev[field]) return prev;
          const next = { ...prev };
          delete next[field];
          return next;
        });
      } else {
        setFormServerErrors({});
      }
    },
    [setFormServerError, setFormServerErrors],
  );

  const handleOpenAdd = useCallback(() => {
    setFormMode("add");
    setEditingCustomer(null);
    setFormServerError(null);
    setFormServerErrors({});
    setFormOpen(true);
  }, [
    setEditingCustomer,
    setFormMode,
    setFormOpen,
    setFormServerError,
    setFormServerErrors,
  ]);

  const handleOpenEdit = useCallback((customer: ZoneCustomerRow) => {
    setFormMode("edit");
    setEditingCustomer(customer);
    setFormServerError(null);
    setFormServerErrors({});
    setFormOpen(true);
  }, [
    setEditingCustomer,
    setFormMode,
    setFormOpen,
    setFormServerError,
    setFormServerErrors,
  ]);

  const handleCustomerSubmit = useCallback(
    async (mode: "add" | "edit", values: CustomerFormValues) => {
      if (!zoneId) return;
      setFormSubmitting(true);
      setFormServerError(null);
      setFormServerErrors({});

      try {
        if (mode === "add") {
          const result = await createZoneCustomer({
            fullName: values.fullName,
            email: values.email,
            phone: values.phone,
            zoneId,
          });
          setFormOpen(false);
          setReloadTick((t) => t + 1);
          refreshZone();
          showSetupEmailToast("created", result);
        } else if (editingCustomer) {
          const result = await updateZoneCustomer(editingCustomer.userId, {
            fullName: values.fullName,
            phone: values.phone,
            zoneId,
          });
          setFormOpen(false);
          setReloadTick((t) => t + 1);
          refreshZone();
          toast.success(`Updated customer details for ${result.user.fullName}.`);
        }
      } catch (err: unknown) {
        const extracted = extractFormApiError<keyof CustomerFormValues>(
          err,
          {
            fullName: "fullName",
            email: "email",
            phone: "phone",
          },
          mode === "add"
            ? "Could not create customer account."
            : "Could not update customer details.",
          {
            duplicate_email: "email",
          },
        );
        setFormServerError(extracted.formError);
        setFormServerErrors(extracted.fieldErrors);
      } finally {
        setFormSubmitting(false);
      }
    },
    [
      editingCustomer,
      refreshZone,
      setFormOpen,
      setFormServerError,
      setFormServerErrors,
      setFormSubmitting,
      setReloadTick,
      zoneId,
    ],
  );

  const handleConfirmToggleStatus = useCallback(async () => {
    if (!toggleTarget || toggleSubmitting) return;
    const nextStatus =
      toggleTarget.status === "Deactivated" ? "Active" : "Deactivated";
    setToggleSubmitting(true);
    try {
      const result = await updateZoneCustomerStatus(
        toggleTarget.userId,
        nextStatus,
      );
      setToggleTarget(null);
      setReloadTick((t) => t + 1);
      refreshZone();
      if (nextStatus === "Deactivated") {
        const meterNote =
          result.affectedMeterCount > 0
            ? ` (${result.affectedMeterCount} assigned meter${result.affectedMeterCount === 1 ? "" : "s"} also deactivated)`
            : "";
        toast.success(`Deactivated ${result.user.fullName}${meterNote}.`);
      } else {
        toast.success(`Activated ${result.user.fullName}.`);
      }
    } catch (err: unknown) {
      setToggleTarget(null);
      toast.error(
        getApiErrorMessage(err, "Unable to update customer account status."),
      );
    } finally {
      setToggleSubmitting(false);
    }
  }, [
    refreshZone,
    setReloadTick,
    setToggleSubmitting,
    setToggleTarget,
    toggleSubmitting,
    toggleTarget,
  ]);

  const handleConfirmResendSetup = useCallback(async () => {
    if (!resendTarget || resendSubmitting) return;
    setResendSubmitting(true);
    try {
      const result = await resendZoneCustomerSetup(resendTarget.userId);
      setResendTarget(null);
      setReloadTick((t) => t + 1);
      showSetupEmailToast("setup link re-sent", result);
    } catch (err: unknown) {
      setResendTarget(null);
      toast.error(
        getApiErrorMessage(err, "Unable to resend customer setup link."),
      );
    } finally {
      setResendSubmitting(false);
    }
  }, [
    resendSubmitting,
    resendTarget,
    setReloadTick,
    setResendSubmitting,
    setResendTarget,
  ]);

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
    (row: ZoneCustomerRow): RowActionItem[] => {
      const isDeactivated = row.status === "Deactivated";
      const isPending = row.status === "Pending";
      const actions: RowActionItem[] = [
        {
          label: "View",
          icon: Eye,
          onClick: () => setSelectedCustomer(row),
        },
        {
          label: "Edit",
          icon: Pencil,
          onClick: () => handleOpenEdit(row),
        },
      ];

      if (isPending) {
        actions.push({
          label: "Resend Setup Link",
          icon: Mail,
          onClick: () => setResendTarget(row),
        });
      }

      actions.push({
        label: isDeactivated ? "Activate" : "Deactivate",
        icon: Power,
        variant: isDeactivated ? "default" : "destructive",
        onClick: () => setToggleTarget(row),
      });

      return actions;
    },
    [handleOpenEdit, setResendTarget, setSelectedCustomer, setToggleTarget],
  );

  const combinedError = zoneError ?? error;
  const loading = isZoneLoading || (Boolean(zoneId) && settledQueryKey !== queryKey);
  const hasSearch = debouncedSearch.trim().length > 0;

  const emptyStateNode =
    totalZoneConsumers === 0 && !hasSearch ? (
      <EmptyState
        icon={Users}
        title="No customers in this zone"
        description="Provision your first consumer account in this zone to get started."
        action={
          <Button size="sm" onClick={handleOpenAdd}>
            <UserPlus className="mr-1.5 size-3.5" />
            Add Customer
          </Button>
        }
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
        subtitle="Manage consumer accounts, contact details, onboarding setup links, and associated smart meters in your zone."
        actions={
          <div className="flex flex-wrap items-center gap-2">
            <Button
              variant="outline"
              size="sm"
              onClick={() => setImportOpen(true)}
              disabled={!zoneId}
            >
              <Upload className="mr-1.5 size-3.5" />
              Import CSV
            </Button>
            <Button size="sm" onClick={handleOpenAdd} disabled={!zoneId}>
              <UserPlus className="mr-1.5 size-3.5" />
              Add Customer
            </Button>
          </div>
        }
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

      <CustomerFormModal
        open={formOpen}
        onOpenChange={setFormOpen}
        mode={formMode}
        zoneName={zone?.zoneName}
        initialCustomer={editingCustomer}
        submitting={formSubmitting}
        serverFormError={formServerError}
        serverErrors={formServerErrors}
        onClearServerError={clearServerFormFeedback}
        onValidatedSubmit={handleCustomerSubmit}
      />

      <ConfirmDialog
        open={Boolean(toggleTarget)}
        onOpenChange={(open) => {
          if (!open && !toggleSubmitting) setToggleTarget(null);
        }}
        loading={toggleSubmitting}
        title={
          toggleTarget?.status === "Deactivated"
            ? `Activate ${toggleTarget.fullName}?`
            : `Deactivate ${toggleTarget?.fullName ?? "customer"}?`
        }
        description={
          toggleTarget?.status === "Deactivated"
            ? `Activating ${toggleTarget.fullName} (${toggleTarget.email}) restores their ability to sign in to the customer portal. Assigned meters remain deactivated unless reactivated individually.`
            : toggleTarget
              ? `Deactivating ${toggleTarget.fullName} (${toggleTarget.email}) will block their sign-in access and automatically deactivate ${toggleTarget.meterCount} assigned meter${toggleTarget.meterCount === 1 ? "" : "s"} in your zone. Historical bills and readings are preserved.`
              : ""
        }
        confirmText={
          toggleTarget?.status === "Deactivated" ? "Activate" : "Deactivate"
        }
        variant={
          toggleTarget?.status === "Deactivated" ? "default" : "destructive"
        }
        onConfirm={handleConfirmToggleStatus}
      />

      <ConfirmDialog
        open={Boolean(resendTarget)}
        onOpenChange={(open) => {
          if (!open && !resendSubmitting) setResendTarget(null);
        }}
        loading={resendSubmitting}
        title={`Resend setup link to ${resendTarget?.fullName ?? "customer"}?`}
        description={
          resendTarget
            ? `This generates a new single-use password setup link for ${resendTarget.email} and invalidates any previous unused setup link.`
            : ""
        }
        confirmText="Resend Setup Link"
        onConfirm={handleConfirmResendSetup}
      />

      <CsvImportModal
        kind="customers"
        open={importOpen}
        onOpenChange={setImportOpen}
        zoneName={zone?.zoneName}
        onImported={() => {
          setReloadTick((t) => t + 1);
          refreshZone();
        }}
      />
    </div>
  );
}
