import { useCallback, useEffect, useMemo, useState } from "react";
import type { TFunction } from "i18next";
import { useTranslation } from "react-i18next";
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
  t: TFunction,
) {
  const { user, emailDeliveryStatus, emailDeliveryMessage } = result;
  if (emailDeliveryStatus === "Failed") {
    toast.warning(
      verb === "created"
        ? t("zone.users.setupEmailFailedCreated", {
            name: user.fullName,
            reason: emailDeliveryMessage ?? t("zone.users.checkSmtp"),
          })
        : t("zone.users.setupEmailFailedResent", {
            name: user.fullName,
            reason: emailDeliveryMessage ?? t("zone.users.checkSmtp"),
          }),
    );
    return;
  }

  if (emailDeliveryStatus === "SimulatedInDevelopment") {
    toast.success(
      verb === "created"
        ? t("zone.users.setupEmailSimCreated", { name: user.fullName, email: user.email })
        : t("zone.users.setupEmailSimResent", { name: user.fullName }),
    );
    return;
  }

  toast.success(
    verb === "created"
      ? t("zone.users.setupEmailSentCreated", { name: user.fullName, email: user.email })
      : t("zone.users.setupEmailSentResent", { email: user.email }),
  );
}

export default function ZoneUsersPage() {
  const { t } = useTranslation();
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
            : t("zone.users.loadError"),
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
    t,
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
          showSetupEmailToast("created", result, t);
        } else if (editingCustomer) {
          const result = await updateZoneCustomer(editingCustomer.userId, {
            fullName: values.fullName,
            phone: values.phone,
            zoneId,
          });
          setFormOpen(false);
          setReloadTick((t) => t + 1);
          refreshZone();
          toast.success(t("zone.users.updatedToast", { name: result.user.fullName }));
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
            ? t("zone.users.createError")
            : t("zone.users.updateError"),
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
      t,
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
        toast.success(
          result.affectedMeterCount > 0
            ? t("zone.users.deactivatedWithMetersToast", {
                name: result.user.fullName,
                count: result.affectedMeterCount,
              })
            : t("zone.users.deactivatedToast", { name: result.user.fullName }),
        );
      } else {
        toast.success(t("zone.users.activatedToast", { name: result.user.fullName }));
      }
    } catch (err: unknown) {
      setToggleTarget(null);
      toast.error(
        getApiErrorMessage(err, t("zone.users.toggleStatusError")),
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
    t,
  ]);

  const handleConfirmResendSetup = useCallback(async () => {
    if (!resendTarget || resendSubmitting) return;
    setResendSubmitting(true);
    try {
      const result = await resendZoneCustomerSetup(resendTarget.userId);
      setResendTarget(null);
      setReloadTick((t) => t + 1);
      showSetupEmailToast("setup link re-sent", result, t);
    } catch (err: unknown) {
      setResendTarget(null);
      toast.error(
        getApiErrorMessage(err, t("zone.users.resendError")),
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
    t,
  ]);

  const columns = useMemo<Column<ZoneCustomerRow>[]>(
    () => [
      {
        key: "userId",
        header: t("profile.roleId.endUser"),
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
        header: t("zone.users.name"),
        sortable: true,
        cell: (row) => (
          <span className="font-medium text-foreground">{row.fullName}</span>
        ),
      },
      {
        key: "email",
        header: t("common.email"),
        sortable: true,
        cell: (row) => (
          <span className="text-muted-foreground">{row.email}</span>
        ),
      },
      {
        key: "phone",
        header: t("common.phone"),
        width: "140px",
        cell: (row) => (
          <span className="num text-muted-foreground">{row.phone}</span>
        ),
      },
      {
        key: "meterCount",
        header: t("endUser.billDetails.meters"),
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
        header: t("common.status"),
        sortable: true,
        align: "center",
        width: "130px",
        cell: (row) => <StatusBadge status={row.status} />,
      },
    ],
    [t],
  );

  const getRowActions = useCallback(
    (row: ZoneCustomerRow): RowActionItem[] => {
      const isDeactivated = row.status === "Deactivated";
      const isPending = row.status === "Pending";
      const actions: RowActionItem[] = [
        {
          label: t("common.view"),
          icon: Eye,
          onClick: () => setSelectedCustomer(row),
        },
        {
          label: t("common.edit"),
          icon: Pencil,
          onClick: () => handleOpenEdit(row),
        },
      ];

      if (isPending) {
        actions.push({
          label: t("zone.users.resendSetupLink"),
          icon: Mail,
          onClick: () => setResendTarget(row),
        });
      }

      actions.push({
        label: isDeactivated ? t("common.activate") : t("common.deactivate"),
        icon: Power,
        variant: isDeactivated ? "default" : "destructive",
        onClick: () => setToggleTarget(row),
      });

      return actions;
    },
    [handleOpenEdit, setResendTarget, setSelectedCustomer, setToggleTarget, t],
  );

  const combinedError = zoneError ?? error;
  const loading = isZoneLoading || (Boolean(zoneId) && settledQueryKey !== queryKey);
  const hasSearch = debouncedSearch.trim().length > 0;

  const emptyStateNode =
    totalZoneConsumers === 0 && !hasSearch ? (
      <EmptyState
        icon={Users}
        title={t("zone.users.emptyZoneTitle")}
        description={t("zone.users.emptyZoneDesc")}
        action={
          <Button size="sm" onClick={handleOpenAdd}>
            <UserPlus className="mr-1.5 size-3.5" />
            {t("zone.users.addCustomer")}
          </Button>
        }
      />
    ) : (
      <EmptyState
        icon={Users}
        title={t("zone.users.emptyFilteredTitle")}
        description={t("zone.users.emptyFilteredDesc")}
        action={
          <Button variant="outline" size="sm" onClick={handleClearSearch}>
            {t("table.clearSearch")}
          </Button>
        }
      />
    );

  return (
    <div className="space-y-6">
      <PageHeader
        eyebrow={
          zone
            ? t("zone.dashboard.zoneEyebrow", { zone: zone.zoneName, pincode: zone.pincode })
            : t("roles.zone-admin.subtitle")
        }
        title={t("pages.userManagement")}
        subtitle={t("zone.users.subtitle")}
        actions={
          <div className="flex flex-wrap items-center gap-2">
            <Button
              variant="outline"
              size="sm"
              onClick={() => setImportOpen(true)}
              disabled={!zoneId}
            >
              <Upload className="mr-1.5 size-3.5" />
              {t("zone.meters.importCsv")}
            </Button>
            <Button size="sm" onClick={handleOpenAdd} disabled={!zoneId}>
              <UserPlus className="mr-1.5 size-3.5" />
              {t("zone.users.addCustomer")}
            </Button>
          </div>
        }
      />

      {combinedError && (
        <div className="panel flex flex-wrap items-center justify-between gap-4 border-destructive/30 bg-destructive-soft/40 p-4">
          <div>
            <p className="text-sm font-medium text-foreground">
              {t("zone.users.unableToLoad")}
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
            {t("common.retry")}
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
        searchPlaceholder={t("zone.users.searchPlaceholder")}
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
            ? t("zone.users.activateConfirmTitle", { name: toggleTarget.fullName })
            : t("zone.users.deactivateConfirmTitle", {
                name: toggleTarget?.fullName ?? t("zone.reports.customer").toLowerCase(),
              })
        }
        description={
          toggleTarget?.status === "Deactivated"
            ? t("zone.users.activateConfirmDesc", {
                name: toggleTarget.fullName,
                email: toggleTarget.email,
              })
            : toggleTarget
              ? t("zone.users.deactivateConfirmDesc", {
                  name: toggleTarget.fullName,
                  email: toggleTarget.email,
                  count: toggleTarget.meterCount,
                })
              : ""
        }
        confirmText={
          toggleTarget?.status === "Deactivated" ? t("common.activate") : t("common.deactivate")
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
        title={t("zone.users.resendConfirmTitle", {
          name: resendTarget?.fullName ?? t("zone.reports.customer").toLowerCase(),
        })}
        description={
          resendTarget
            ? t("zone.users.resendConfirmDesc", { email: resendTarget.email })
            : ""
        }
        confirmText={t("zone.users.resendSetupLink")}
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
