import { useCallback, useEffect, useMemo, useState, type FormEvent } from "react";
import { useTranslation } from "react-i18next";
import { useNavigate, useSearchParams } from "react-router-dom";
import {
  Building2,
  Eye,
  Gauge,
  MapPin,
  Pencil,
  Plus,
  Power,
  PowerOff,
  Users,
} from "lucide-react";

import {
  Button,
  ConfirmDialog,
  DataTable,
  EmptyState,
  Input,
  Label,
  LocationPickerMap,
  Modal,
  PageHeader,
  Select,
  SelectContent,
  SelectItem,
  SelectTrigger,
  SelectValue,
  StatCard,
  StatusBadge,
  toast,
  type RowActionItem,
} from "../../../shared/components";

import { getZoneManagementData, type EnterpriseZoneAdminDto, type EnterpriseZoneListItemDto, type EnterpriseOverviewCounts } from "../services/enterpriseZoneService";
import type { ZoneRow, ZoneFormValues, ZoneFormErrors } from "../types/EnterpriseZones";
import { createZone, getZoneDeactivationImpact, updateZone, updateZoneStatus, type ZoneDeactivationImpact } from "../services/enterpriseManagementService";
import { formatLocalizedNumber } from "../../../shared/i18n/format";
import { isApiError } from "../../../shared/types/api";







const EMPTY_FORM: ZoneFormValues = {
  zoneName: "",
  adminUserId: "",
  location: "",
  pincode: "",
  description: "",
  adminMode: "new",
  newAdminFullName: "",
  newAdminEmail: "",
  newAdminPhone: "",
  latitude: "",
  longitude: "",
};

export default function EnterpriseZones() {
  const { t, i18n } = useTranslation();
  const navigate = useNavigate();
  const [searchParams, setSearchParams] = useSearchParams();

  const [zones, setZones] = useState<EnterpriseZoneListItemDto[]>([]);
  const [zoneAdmins, setZoneAdmins] = useState<EnterpriseZoneAdminDto[]>([]);
  const [overview, setOverview] = useState<EnterpriseOverviewCounts | null>(null);
  const [totalConsumers, setTotalConsumers] = useState(0);
  const [totalZones, setTotalZones] = useState(0);

  const [loading, setLoading] = useState(true);
  const [error, setError] = useState<string | null>(null);

  const search = searchParams.get("search") ?? "";
  const statusValue = searchParams.get("status");
  const statusFilter =
    statusValue === "Active" || statusValue === "Deactivated" ? statusValue : "All";
  const parsedPage = Number(searchParams.get("page"));
  const currentPage = Number.isInteger(parsedPage) && parsedPage > 0 ? parsedPage : 1;
  const sortByParam = searchParams.get("sortBy");
  const sortColumn = sortByParam && ["zoneId", "zoneName", "location", "status", "meterCount", "customerCount", "createdAt"].includes(sortByParam) ? sortByParam : null;
  const sortDirection = searchParams.get("sortDir") === "desc" ? "desc" : searchParams.get("sortDir") === "asc" ? "asc" : null;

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

  // Modal state (Add / Edit Zone — validation only until M09 write APIs are available)
  const [modalOpen, setModalOpen] = useState(false);
  const [editingZone, setEditingZone] = useState<ZoneRow | null>(null);
  const [formValues, setFormValues] = useState<ZoneFormValues>(EMPTY_FORM);
  const [formErrors, setFormErrors] = useState<ZoneFormErrors>({});

  // ConfirmDialog state (Activate / Deactivate — preview until M09 status APIs are available)
  const [toggleTarget, setToggleTarget] = useState<ZoneRow | null>(null);
  const [deactivationImpact, setDeactivationImpact] = useState<ZoneDeactivationImpact | null>(null);
  const [saving, setSaving] = useState(false);
  const [statusSaving, setStatusSaving] = useState(false);

  useEffect(() => {
    const fetchData = async () => {
      try {
        setLoading(true);
        setError(null);

        const { zones, zoneAdmins, overview, totalConsumers } = await getZoneManagementData({
          page: currentPage,
          pageSize: 8,
          search,
          status: statusFilter === "All" ? undefined : statusFilter,
          sortBy: sortColumn ?? undefined,
          sortDir: sortDirection ?? undefined,
        });

        setZones(zones.items);
        setTotalZones(zones.totalCount);
        setZoneAdmins(zoneAdmins);
        setOverview(overview);
        setTotalConsumers(totalConsumers);
      } catch (err) {
        console.error("Failed to fetch zone management data:", err);
        setError(
          t("enterprise.zones.loadError"),
        );
      } finally {
        setLoading(false);
      }
    };

    fetchData();
  }, [currentPage, search, statusFilter, sortColumn, sortDirection, t]);

  const zoneRows: ZoneRow[] = useMemo(() => {
    return zones.map((zone) => {
      return {
        id: String(zone.zoneId),
        zoneId: zone.zoneId,
        zoneName: zone.zoneName,
        location: zone.location ?? "",
        pincode: zone.pincode ?? "",
        description: zone.description ?? "",
        adminUserId: zone.adminUserId ? String(zone.adminUserId) : "",
        adminName: zone.adminName ?? t("enterprise.zones.notAssigned"),
        meterCount: zone.meterCount,
        consumerCount: zone.customerCount,
        status: zone.status,
        latitude: zone.latitude,
        longitude: zone.longitude,
      };
    });
  }, [zones, t]);

  const openAddModal = () => {
    setEditingZone(null);
    setFormValues(EMPTY_FORM);
    setFormErrors({});
    setModalOpen(true);
  };

  const openEditModal = (zone: ZoneRow) => {
    setEditingZone(zone);
    setFormValues({
      zoneName: zone.zoneName,
      adminUserId: zone.adminUserId,
      location: zone.location,
      pincode: zone.pincode,
      description: zone.description,
      adminMode: "existing", newAdminFullName: "", newAdminEmail: "", newAdminPhone: "", latitude: zone.latitude == null ? "" : String(zone.latitude), longitude: zone.longitude == null ? "" : String(zone.longitude),
    });
    setFormErrors({});
    setModalOpen(true);
  };

  const handleFieldChange = (field: keyof ZoneFormValues, value: string) => {
    setFormValues((prev) => ({ ...prev, [field]: value }));
    if (formErrors[field]) {
      setFormErrors((prev) => ({ ...prev, [field]: undefined }));
    }
  };

  const handleFormSubmit = async (event: FormEvent) => {
    event.preventDefault();
    const errors: ZoneFormErrors = {};

    if (!formValues.zoneName.trim()) {
      errors.zoneName = t("enterprise.zones.validation.zoneNameRequired");
    }
    if (formValues.adminMode === "existing" && !formValues.adminUserId) {
      errors.adminUserId = t("enterprise.zones.validation.adminRequired");
    }
    if (!editingZone && formValues.adminMode === "new") {
      if (formValues.newAdminFullName.trim().length < 2) errors.newAdminFullName = t("enterprise.zones.validation.newAdminNameRequired");
      if (!/^[^\s@]+@[^\s@]+\.[^\s@]+$/.test(formValues.newAdminEmail.trim())) errors.newAdminEmail = t("enterprise.zones.validation.newAdminEmailInvalid");
    }
    if (!formValues.location.trim()) {
      errors.location = t("enterprise.zones.validation.locationRequired");
    }
    if (!/^\d{6}$/.test(formValues.pincode.trim())) {
      errors.pincode = t("enterprise.zones.validation.pincodeInvalid");
    }
    if (!formValues.description.trim()) {
      errors.description = t("enterprise.zones.validation.descriptionRequired");
    }

    setFormErrors(errors);
    if (Object.keys(errors).length > 0) return;

    setSaving(true);
    try {
      const body = {
        zoneName: formValues.zoneName.trim(),
        location: formValues.location.trim(),
        pincode: formValues.pincode.trim(),
        description: formValues.description.trim(),
        latitude: formValues.latitude === "" ? undefined : Number(formValues.latitude),
        longitude: formValues.longitude === "" ? undefined : Number(formValues.longitude),
        ...(formValues.adminMode === "new" && !editingZone
          ? { newAdmin: { fullName: formValues.newAdminFullName.trim(), email: formValues.newAdminEmail.trim(), phone: formValues.newAdminPhone.trim() || undefined, clientApp: "react" as const } }
          : { adminUserId: Number(formValues.adminUserId) }),
      };
      const response = editingZone
        ? await updateZone(editingZone.zoneId, body)
        : await createZone(body);
      setModalOpen(false);
      toast.success(
        editingZone
          ? t("enterprise.zones.updatedToast", { name: body.zoneName })
          : t("enterprise.zones.createdToast", { name: body.zoneName }),
      );
      if (response.data.adminEmailDeliveryStatus) toast.info(response.data.adminEmailDeliveryMessage ?? t("enterprise.zones.adminEmailStatus", { status: response.data.adminEmailDeliveryStatus }));
      const refreshed = await getZoneManagementData({ page: currentPage, pageSize: 8, search, status: statusFilter === "All" ? undefined : statusFilter, sortBy: sortColumn ?? undefined, sortDir: sortDirection ?? undefined });
      setZones(refreshed.zones.items); setTotalZones(refreshed.zones.totalCount); setZoneAdmins(refreshed.zoneAdmins); setOverview(refreshed.overview); setTotalConsumers(refreshed.totalConsumers);
    } catch (err) {
      if (isApiError(err)) {
        const fieldErrors = Object.fromEntries(Object.entries(err.fieldErrors).map(([key, messages]) => {
          const field = key.split(".").at(-1) ?? key;
          return [field.charAt(0).toLowerCase() + field.slice(1), messages[0] ?? t("common.checkValue")];
        })) as ZoneFormErrors;
        setFormErrors((current) => ({ ...current, ...fieldErrors }));
      }
      toast.error(err instanceof Error ? err.message : t("enterprise.zones.saveError"));
    } finally { setSaving(false); }
  };

  const openToggleDialog = async (zone: ZoneRow) => {
    setToggleTarget(zone); setDeactivationImpact(null);
    if (zone.status === "Active") {
      try { setDeactivationImpact((await getZoneDeactivationImpact(zone.zoneId)).data); }
      catch (err) { toast.error(err instanceof Error ? err.message : t("enterprise.zones.impactLoadError")); }
    }
  };

  const handleConfirmToggle = async () => {
    if (!toggleTarget) return;
    if (toggleTarget.status === "Active" && !deactivationImpact) { toast.error(t("enterprise.zones.impactNotReady")); return; }
    setStatusSaving(true);
    try {
      const response = await updateZoneStatus(toggleTarget.zoneId, toggleTarget.status === "Active" ? "Deactivated" : "Active", "Changed by Enterprise Admin");
      toast.success(t("enterprise.zones.statusUpdatedToast", { count: response.data.affectedMeterCount }));
      setToggleTarget(null); setDeactivationImpact(null);
      const refreshed = await getZoneManagementData({ page: currentPage, pageSize: 8, search, status: statusFilter === "All" ? undefined : statusFilter, sortBy: sortColumn ?? undefined, sortDir: sortDirection ?? undefined });
      setZones(refreshed.zones.items); setTotalZones(refreshed.zones.totalCount); setZoneAdmins(refreshed.zoneAdmins); setOverview(refreshed.overview); setTotalConsumers(refreshed.totalConsumers);
    } catch (err) { toast.error(err instanceof Error ? err.message : t("enterprise.zones.statusUpdateError")); }
    finally { setStatusSaving(false); }
  };

  const columns = [
    {
      key: "zoneName",
      header: t("common.zone"),
      sortable: true,
      sortValue: (row: ZoneRow) => row.zoneName,
      cell: (row: ZoneRow) => (
        <div>
          <div className="font-medium text-foreground">{row.zoneName}</div>
          <div className="num text-xs text-muted-foreground">
            {t("enterprise.zones.zoneIdPrefix", { id: row.zoneId })}
          </div>
        </div>
      ),
    },
    {
      key: "location",
      header: t("enterprise.zones.location"),
      sortable: true,
      sortValue: (row: ZoneRow) => row.location,
      cell: (row: ZoneRow) => (
        <div className="flex items-center gap-1.5 text-muted-foreground">
          <MapPin className="size-3.5" />
          {row.location}
        </div>
      ),
    },
    {
      key: "adminName",
      header: t("roles.zone-admin.label"),
      cell: (row: ZoneRow) => row.adminName,
    },
    {
      key: "meterCount",
      header: t("endUser.billDetails.meters"),
      align: "right" as const,
      sortable: true,
      sortValue: (row: ZoneRow) => row.meterCount,
      cell: (row: ZoneRow) => (
        <span className="num font-medium">{formatLocalizedNumber(row.meterCount, undefined, i18n.language)}</span>
      ),
    },
    {
      key: "customerCount",
      header: t("enterprise.users.consumers"),
      align: "right" as const,
      sortable: true,
      sortValue: (row: ZoneRow) => row.consumerCount,
      cell: (row: ZoneRow) => (
        <span className="num font-medium">{formatLocalizedNumber(row.consumerCount, undefined, i18n.language)}</span>
      ),
    },
    {
      key: "status",
      header: t("common.status"),
      cell: (row: ZoneRow) => <StatusBadge status={row.status} />,
    },
  ];

  const getRowActions = (row: ZoneRow): RowActionItem[] => [
    {
      label: t("meters.viewDetails"),
      icon: Eye,
      onClick: () => navigate(`/enterprise/zones/${row.zoneId}`),
    },
    {
      label: t("enterprise.zones.editZone"),
      icon: Pencil,
      onClick: () => openEditModal(row),
    },
    {
      label: row.status === "Active" ? t("common.deactivate") : t("common.activate"),
      icon: row.status === "Active" ? PowerOff : Power,
      variant: row.status === "Active" ? "destructive" : "default",
      separator: true,
      onClick: () => void openToggleDialog(row),
    },
  ];

  return (
    <div className="space-y-6">
      <PageHeader
        eyebrow={t("roles.enterprise.label")}
        title={t("pages.zoneManagement")}
        subtitle={t("enterprise.zones.subtitle")}
        actions={
          <Button size="sm" onClick={openAddModal}>
            <Plus className="mr-1.5 size-3.5" />
            {t("enterprise.zones.addZone")}
          </Button>
        }
      />

      {error && (
        <div className="rounded-xl border border-destructive/25 bg-destructive-soft p-4 text-[13px] text-destructive">
          {error}
        </div>
      )}

      {/* Summary Cards */}
      <div className="grid gap-4 sm:grid-cols-2 xl:grid-cols-4">
        <StatCard
          label={t("enterprise.dashboard.totalZones")}
          value={formatLocalizedNumber(totalZones, undefined, i18n.language)}
          icon={Building2}
          caption={t("enterprise.zones.totalZonesCaption")}
        />

        <StatCard
          label={t("enterprise.zones.activeZones")}
          value={formatLocalizedNumber(overview?.activeZones ?? 0, undefined, i18n.language)}
          icon={Building2}
          caption={t("enterprise.zones.activeZonesCaption")}
        />

        <StatCard
          label={t("enterprise.dashboard.totalMeters")}
          value={formatLocalizedNumber(overview?.totalMeters ?? 0, undefined, i18n.language)}
          icon={Gauge}
          caption={t("enterprise.meters.totalMetersCaption")}
        />

        <StatCard
          label={t("enterprise.reports.totalConsumers")}
          value={formatLocalizedNumber(totalConsumers, undefined, i18n.language)}
          icon={Users}
          caption={t("enterprise.zones.totalConsumersCaption")}
        />
      </div>

      {/* Zone Table */}
      <DataTable
        columns={columns}
        rows={zoneRows}
        getRowKey={(row) => row.id}
        loading={loading}
        pageSize={8}
        currentPage={currentPage}
        totalRecords={totalZones}
        onPageChange={(page) => updateTableParams({ page: page > 1 ? String(page) : null })}
        sortColumn={sortColumn}
        sortDirection={sortDirection}
        onSortChange={(column, direction) => updateTableParams({ sortBy: direction ? column : null, sortDir: direction, page: null })}
        searchValue={search}
        onSearchChange={(value) => updateTableParams({ search: value || null, page: null }, true)}
        searchPlaceholder={t("enterprise.zones.searchPlaceholder")}
        onRowClick={(row) => navigate(`/enterprise/zones/${row.zoneId}`)}
        rowActions={getRowActions}
        filters={
            <Select value={statusFilter} onValueChange={(value) => updateTableParams({ status: value === "All" ? null : value, page: null })}>
            <SelectTrigger className="w-[150px]" aria-label={t("zone.alerts.filterByStatusAria")}>
              <SelectValue placeholder={t("meters.allStatuses")} />
            </SelectTrigger>
            <SelectContent>
              <SelectItem value="All">{t("meters.allStatuses")}</SelectItem>
              <SelectItem value="Active">{t("status.active")}</SelectItem>
              <SelectItem value="Deactivated">{t("status.deactivated")}</SelectItem>
            </SelectContent>
          </Select>
        }
        empty={
          <EmptyState
            icon={Building2}
            title={t("enterprise.zones.emptyTitle")}
            description={t("enterprise.zones.emptyDesc")}
          />
        }
      />

      {/* Add / Edit Zone Modal */}
      <Modal
        open={modalOpen}
        onOpenChange={setModalOpen}
        title={editingZone ? t("enterprise.zones.editZoneTitle", { name: editingZone.zoneName }) : t("enterprise.zones.addZoneTitle")}
        description={t("enterprise.zones.modalDesc")}
        size="md"
      >
        <form onSubmit={handleFormSubmit} noValidate className="space-y-4">
          <div className="space-y-1.5">
            <Label htmlFor="zone-name">{t("enterprise.zones.zoneName")}</Label>
            <Input
              id="zone-name"
              placeholder={t("enterprise.zones.zoneNamePlaceholder")}
              value={formValues.zoneName}
              error={formErrors.zoneName}
              onChange={(e) => handleFieldChange("zoneName", e.target.value)}
            />
            {formErrors.zoneName && (
              <p className="text-xs text-destructive">{formErrors.zoneName}</p>
            )}
          </div>

          {editingZone ? (
            <div className="space-y-1.5">
              <Label htmlFor="zone-admin">{t("enterprise.zones.assignedZoneAdmin")}</Label>
              <Select
                value={formValues.adminUserId}
                onValueChange={(value) => setFormValues((prev) => ({ ...prev, adminMode: "existing", adminUserId: value }))}
              >
                <SelectTrigger id="zone-admin" error={formErrors.adminUserId}>
                  <SelectValue placeholder={t("enterprise.zones.selectZoneAdmin")} />
                </SelectTrigger>
                <SelectContent>
                  {zoneAdmins.filter((admin) => admin.status === "Active" && (admin.zoneId === null || admin.zoneId === undefined || admin.zoneId === editingZone?.zoneId)).map((admin) => (
                    <SelectItem key={admin.userId} value={String(admin.userId)}>
                      {admin.fullName}
                    </SelectItem>
                  ))}
                </SelectContent>
              </Select>
              {formErrors.adminUserId && (
                <p className="text-xs text-destructive">
                  {formErrors.adminUserId}
                </p>
              )}
            </div>
          ) : (
            <div className="space-y-3 rounded-lg border border-border p-3">
              <div className="text-xs font-semibold uppercase tracking-wide text-muted-foreground">{t("enterprise.zones.createNewAdmin")}</div>
              <div className="space-y-1.5"><Label htmlFor="new-admin-name">{t("enterprise.zones.newAdminName")}</Label><Input id="new-admin-name" required value={formValues.newAdminFullName} onChange={(e) => handleFieldChange("newAdminFullName", e.target.value)} />{formErrors.newAdminFullName && <p className="text-xs text-destructive">{formErrors.newAdminFullName}</p>}</div>
              <div className="space-y-1.5"><Label htmlFor="new-admin-email">{t("enterprise.zones.newAdminEmail")}</Label><Input id="new-admin-email" type="email" required value={formValues.newAdminEmail} onChange={(e) => handleFieldChange("newAdminEmail", e.target.value)} />{formErrors.newAdminEmail && <p className="text-xs text-destructive">{formErrors.newAdminEmail}</p>}</div>
              <div className="space-y-1.5"><Label htmlFor="new-admin-phone">{t("zone.modals.phoneOptional")}</Label><Input id="new-admin-phone" value={formValues.newAdminPhone} onChange={(e) => handleFieldChange("newAdminPhone", e.target.value)} /></div>
              <p className="text-xs text-muted-foreground">{t("enterprise.zones.newAdminEmailHint")}</p>
            </div>
          )}

          <LocationPickerMap
            latitude={formValues.latitude}
            longitude={formValues.longitude}
            onSelectLocation={({ latitude, longitude, location, pincode }) => {
              setFormValues((prev) => ({
                ...prev,
                latitude,
                longitude,
                location: location ?? prev.location,
                pincode: pincode ?? prev.pincode,
              }));
              setFormErrors((prev) => ({
                ...prev,
                ...(location ? { location: undefined } : {}),
                ...(pincode ? { pincode: undefined } : {}),
              }));
            }}
          />

          <div className="grid gap-4 sm:grid-cols-2"><div className="space-y-1.5"><Label htmlFor="zone-latitude">{t("enterprise.zones.latitudeOptional")}</Label><Input id="zone-latitude" type="number" min="-90" max="90" step="any" value={formValues.latitude} onChange={(e) => handleFieldChange("latitude", e.target.value)} /></div><div className="space-y-1.5"><Label htmlFor="zone-longitude">{t("enterprise.zones.longitudeOptional")}</Label><Input id="zone-longitude" type="number" min="-180" max="180" step="any" value={formValues.longitude} onChange={(e) => handleFieldChange("longitude", e.target.value)} /></div></div>

          <div className="grid gap-4 sm:grid-cols-2">
            <div className="space-y-1.5">
              <Label htmlFor="zone-location">{t("enterprise.zones.location")}</Label>
              <Input
                id="zone-location"
                placeholder={t("enterprise.zones.locationPlaceholder")}
                value={formValues.location}
                error={formErrors.location}
                onChange={(e) => handleFieldChange("location", e.target.value)}
              />
              {formErrors.location && (
                <p className="text-xs text-destructive">
                  {formErrors.location}
                </p>
              )}
            </div>

            <div className="space-y-1.5">
              <Label htmlFor="zone-pincode">{t("enterprise.zones.pinCode")}</Label>
              <Input
                id="zone-pincode"
                placeholder={t("enterprise.zones.pinCodePlaceholder")}
                value={formValues.pincode}
                error={formErrors.pincode}
                onChange={(e) => handleFieldChange("pincode", e.target.value)}
              />
              {formErrors.pincode && (
                <p className="text-xs text-destructive">{formErrors.pincode}</p>
              )}
            </div>
          </div>

          <div className="space-y-1.5">
            <Label htmlFor="zone-description">{t("enterprise.zones.description")}</Label>
            <Input
              id="zone-description"
              placeholder={t("enterprise.zones.descriptionPlaceholder")}
              value={formValues.description}
              error={formErrors.description}
              onChange={(e) =>
                handleFieldChange("description", e.target.value)
              }
            />
            {formErrors.description && (
              <p className="text-xs text-destructive">
                {formErrors.description}
              </p>
            )}
          </div>

          <div className="flex justify-end gap-2 border-t border-border pt-4">
            <Button
              type="button"
              variant="outline"
              onClick={() => setModalOpen(false)}
            >
              {t("common.cancel")}
            </Button>
            <Button type="submit" disabled={saving}>
              {saving ? t("common.saving") : editingZone ? t("common.saveChanges") : t("enterprise.zones.createZone")}
            </Button>
          </div>
        </form>
      </Modal>

      {/* Activate / Deactivate ConfirmDialog */}
      <ConfirmDialog
        open={Boolean(toggleTarget)}
        onOpenChange={(open) => {
          if (!open) setToggleTarget(null);
        }}
        title={
          toggleTarget?.status === "Active"
            ? t("zone.users.deactivateConfirmTitle", { name: toggleTarget.zoneName })
            : t("zone.users.activateConfirmTitle", { name: toggleTarget?.zoneName ?? "" })
        }
        description={toggleTarget?.status === "Active" ? (deactivationImpact ? t("enterprise.zones.deactivateImpactDesc", { meters: deactivationImpact.activeMeters, consumers: deactivationImpact.activeConsumers }) : t("enterprise.zones.loadingImpact")) : t("enterprise.zones.reactivateConfirmDesc")}
        confirmText={
          toggleTarget?.status === "Active" ? t("common.deactivate") : t("common.activate")
        }
        variant={toggleTarget?.status === "Active" ? "destructive" : "default"}
        loading={statusSaving}
        onConfirm={() => void handleConfirmToggle()}
      />
    </div>
  );
}
