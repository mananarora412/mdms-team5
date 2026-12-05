import { useCallback, useEffect, useMemo, useState, type FormEvent } from "react";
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
import { isApiError } from "../../../shared/types/api";







const EMPTY_FORM: ZoneFormValues = {
  zoneName: "",
  adminUserId: "",
  location: "",
  pincode: "",
  description: "",
  adminMode: "existing",
  newAdminFullName: "",
  newAdminEmail: "",
  newAdminPhone: "",
  latitude: "",
  longitude: "",
};

export default function EnterpriseZones() {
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
          "Unable to load zone information. Please check the API server.",
        );
      } finally {
        setLoading(false);
      }
    };

    fetchData();
  }, [currentPage, search, statusFilter, sortColumn, sortDirection]);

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
        adminName: zone.adminName ?? "Not assigned",
        meterCount: zone.meterCount,
        consumerCount: zone.customerCount,
        status: zone.status,
        latitude: zone.latitude,
        longitude: zone.longitude,
      };
    });
  }, [zones]);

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
      errors.zoneName = "Zone name is required.";
    }
    if (formValues.adminMode === "existing" && !formValues.adminUserId) {
      errors.adminUserId = "Please assign a Zone Admin.";
    }
    if (!editingZone && formValues.adminMode === "new") {
      if (formValues.newAdminFullName.trim().length < 2) errors.newAdminFullName = "Enter the administrator’s full name.";
      if (!/^[^\s@]+@[^\s@]+\.[^\s@]+$/.test(formValues.newAdminEmail.trim())) errors.newAdminEmail = "Enter a valid administrator email.";
    }
    if (!formValues.location.trim()) {
      errors.location = "Location is required.";
    }
    if (!/^\d{6}$/.test(formValues.pincode.trim())) {
      errors.pincode = "Enter a valid 6-digit PIN code.";
    }
    if (!formValues.description.trim()) {
      errors.description = "Description is required.";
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
      toast.success(editingZone ? "Zone updated." : "Zone created.");
      if (response.data.adminEmailDeliveryStatus) toast.info(response.data.adminEmailDeliveryMessage ?? `Administrator setup email: ${response.data.adminEmailDeliveryStatus}.`);
      const refreshed = await getZoneManagementData({ page: currentPage, pageSize: 8, search, status: statusFilter === "All" ? undefined : statusFilter, sortBy: sortColumn ?? undefined, sortDir: sortDirection ?? undefined });
      setZones(refreshed.zones.items); setTotalZones(refreshed.zones.totalCount); setZoneAdmins(refreshed.zoneAdmins); setOverview(refreshed.overview); setTotalConsumers(refreshed.totalConsumers);
    } catch (err) {
      if (isApiError(err)) {
        const fieldErrors = Object.fromEntries(Object.entries(err.fieldErrors).map(([key, messages]) => {
          const field = key.split(".").at(-1) ?? key;
          return [field.charAt(0).toLowerCase() + field.slice(1), messages[0] ?? "Check this value."];
        })) as ZoneFormErrors;
        setFormErrors((current) => ({ ...current, ...fieldErrors }));
      }
      toast.error(err instanceof Error ? err.message : "Unable to save zone. Check the entered values and try again.");
    } finally { setSaving(false); }
  };

  const openToggleDialog = async (zone: ZoneRow) => {
    setToggleTarget(zone); setDeactivationImpact(null);
    if (zone.status === "Active") {
      try { setDeactivationImpact((await getZoneDeactivationImpact(zone.zoneId)).data); }
      catch (err) { toast.error(err instanceof Error ? err.message : "Could not load deactivation impact."); }
    }
  };

  const handleConfirmToggle = async () => {
    if (!toggleTarget) return;
    if (toggleTarget.status === "Active" && !deactivationImpact) { toast.error("Zone impact is not available yet. Wait for it to load before confirming."); return; }
    setStatusSaving(true);
    try {
      const response = await updateZoneStatus(toggleTarget.zoneId, toggleTarget.status === "Active" ? "Deactivated" : "Active", "Changed by Enterprise Admin");
      toast.success(`Zone status updated. ${response.data.affectedMeterCount} meter(s) affected.`);
      setToggleTarget(null); setDeactivationImpact(null);
      const refreshed = await getZoneManagementData({ page: currentPage, pageSize: 8, search, status: statusFilter === "All" ? undefined : statusFilter, sortBy: sortColumn ?? undefined, sortDir: sortDirection ?? undefined });
      setZones(refreshed.zones.items); setTotalZones(refreshed.zones.totalCount); setZoneAdmins(refreshed.zoneAdmins); setOverview(refreshed.overview); setTotalConsumers(refreshed.totalConsumers);
    } catch (err) { toast.error(err instanceof Error ? err.message : "Unable to update zone status."); }
    finally { setStatusSaving(false); }
  };

  const columns = [
    {
      key: "zoneName",
      header: "Zone",
      sortable: true,
      sortValue: (row: ZoneRow) => row.zoneName,
      cell: (row: ZoneRow) => (
        <div>
          <div className="font-medium text-foreground">{row.zoneName}</div>
          <div className="num text-xs text-muted-foreground">
            Zone ID: {row.zoneId}
          </div>
        </div>
      ),
    },
    {
      key: "location",
      header: "Location",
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
      header: "Zone Admin",
      cell: (row: ZoneRow) => row.adminName,
    },
    {
      key: "meterCount",
      header: "Meters",
      align: "right" as const,
      sortable: true,
      sortValue: (row: ZoneRow) => row.meterCount,
      cell: (row: ZoneRow) => (
        <span className="num font-medium">{row.meterCount}</span>
      ),
    },
    {
      key: "customerCount",
      header: "Consumers",
      align: "right" as const,
      sortable: true,
      sortValue: (row: ZoneRow) => row.consumerCount,
      cell: (row: ZoneRow) => (
        <span className="num font-medium">{row.consumerCount}</span>
      ),
    },
    {
      key: "status",
      header: "Status",
      cell: (row: ZoneRow) => <StatusBadge status={row.status} />,
    },
  ];

  const getRowActions = (row: ZoneRow): RowActionItem[] => [
    {
      label: "View details",
      icon: Eye,
      onClick: () => navigate(`/enterprise/zones/${row.zoneId}`),
    },
    {
      label: "Edit zone",
      icon: Pencil,
      onClick: () => openEditModal(row),
    },
    {
      label: row.status === "Active" ? "Deactivate" : "Activate",
      icon: row.status === "Active" ? PowerOff : Power,
      variant: row.status === "Active" ? "destructive" : "default",
      separator: true,
      onClick: () => void openToggleDialog(row),
    },
  ];

  return (
    <div className="space-y-6">
      <PageHeader
        eyebrow="Enterprise"
        title="Zone Management"
        subtitle="Manage electricity distribution zones, administrators, and regional coverage."
        actions={
          <Button size="sm" onClick={openAddModal}>
            <Plus className="mr-1.5 size-3.5" />
            Add zone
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
          label="Total Zones"
          value={totalZones}
          icon={Building2}
          caption="Distribution zones"
        />

        <StatCard
          label="Active Zones"
          value={overview?.activeZones ?? 0}
          icon={Building2}
          caption="Currently operational"
        />

        <StatCard
          label="Total Meters"
          value={overview?.totalMeters ?? 0}
          icon={Gauge}
          caption="Across all zones"
        />

        <StatCard
          label="Total Consumers"
          value={totalConsumers}
          icon={Users}
          caption="Registered consumer accounts"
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
        searchPlaceholder="Search zones, locations, admins..."
        onRowClick={(row) => navigate(`/enterprise/zones/${row.zoneId}`)}
        rowActions={getRowActions}
        filters={
            <Select value={statusFilter} onValueChange={(value) => updateTableParams({ status: value === "All" ? null : value, page: null })}>
            <SelectTrigger className="w-[150px]" aria-label="Filter by status">
              <SelectValue placeholder="All statuses" />
            </SelectTrigger>
            <SelectContent>
              <SelectItem value="All">All statuses</SelectItem>
              <SelectItem value="Active">Active</SelectItem>
              <SelectItem value="Deactivated">Deactivated</SelectItem>
            </SelectContent>
          </Select>
        }
        empty={
          <EmptyState
            icon={Building2}
            title="No zones found"
            description="No distribution zones match your current search or status filter."
          />
        }
      />

      {/* Add / Edit Zone Modal */}
      <Modal
        open={modalOpen}
        onOpenChange={setModalOpen}
        title={editingZone ? `Edit ${editingZone.zoneName}` : "Add new zone"}
        description="Configure distribution zone details and assign a Zone Administrator."
        size="md"
      >
        <form onSubmit={handleFormSubmit} noValidate className="space-y-4">
          <div className="space-y-1.5">
            <Label htmlFor="zone-name">Zone name</Label>
            <Input
              id="zone-name"
              placeholder="e.g. Mangalore North"
              value={formValues.zoneName}
              error={formErrors.zoneName}
              onChange={(e) => handleFieldChange("zoneName", e.target.value)}
            />
            {formErrors.zoneName && (
              <p className="text-xs text-destructive">{formErrors.zoneName}</p>
            )}
          </div>

          <div className="space-y-1.5">
            <Label htmlFor="zone-admin">Assigned Zone Admin</Label>
            <Select
              value={formValues.adminMode === "new" ? "__new__" : formValues.adminUserId}
              onValueChange={(value) => value === "__new__" && !editingZone ? setFormValues((prev) => ({ ...prev, adminMode: "new", adminUserId: "" })) : setFormValues((prev) => ({ ...prev, adminMode: "existing", adminUserId: value }))}
            >
              <SelectTrigger id="zone-admin" error={formErrors.adminUserId}>
                <SelectValue placeholder="Select a Zone Admin" />
              </SelectTrigger>
              <SelectContent>
                {!editingZone && <SelectItem value="__new__">Create a new Zone Admin…</SelectItem>}
                {zoneAdmins.filter((admin) => admin.status === "Active" && (admin.zoneId === null || admin.zoneId === undefined || admin.zoneId === editingZone?.zoneId)).map((admin) => (
                  <SelectItem key={admin.userId} value={String(admin.userId)}>
                    {admin.fullName}
                  </SelectItem>
                ))}
              </SelectContent>
            </Select>
            {formValues.adminMode === "new" && !editingZone && <div className="mt-3 space-y-3 rounded-lg border border-border p-3">
              <div className="space-y-1.5"><Label htmlFor="new-admin-name">New admin full name</Label><Input id="new-admin-name" required value={formValues.newAdminFullName} onChange={(e) => handleFieldChange("newAdminFullName", e.target.value)} />{formErrors.newAdminFullName && <p className="text-xs text-destructive">{formErrors.newAdminFullName}</p>}</div>
              <div className="space-y-1.5"><Label htmlFor="new-admin-email">New admin email</Label><Input id="new-admin-email" type="email" required value={formValues.newAdminEmail} onChange={(e) => handleFieldChange("newAdminEmail", e.target.value)} />{formErrors.newAdminEmail && <p className="text-xs text-destructive">{formErrors.newAdminEmail}</p>}</div>
              <div className="space-y-1.5"><Label htmlFor="new-admin-phone">Phone (optional)</Label><Input id="new-admin-phone" value={formValues.newAdminPhone} onChange={(e) => handleFieldChange("newAdminPhone", e.target.value)} /></div>
              <p className="text-xs text-muted-foreground">The backend provisions the account and reports whether the setup email was delivered.</p>
            </div>}
            {formErrors.adminUserId && (
              <p className="text-xs text-destructive">
                {formErrors.adminUserId}
              </p>
            )}
          </div>

          <div className="grid gap-4 sm:grid-cols-2"><div className="space-y-1.5"><Label htmlFor="zone-latitude">Latitude (optional)</Label><Input id="zone-latitude" type="number" min="-90" max="90" step="any" value={formValues.latitude} onChange={(e) => handleFieldChange("latitude", e.target.value)} /></div><div className="space-y-1.5"><Label htmlFor="zone-longitude">Longitude (optional)</Label><Input id="zone-longitude" type="number" min="-180" max="180" step="any" value={formValues.longitude} onChange={(e) => handleFieldChange("longitude", e.target.value)} /></div></div>

          <div className="grid gap-4 sm:grid-cols-2">
            <div className="space-y-1.5">
              <Label htmlFor="zone-location">Location</Label>
              <Input
                id="zone-location"
                placeholder="e.g. Mangalore, KA"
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
              <Label htmlFor="zone-pincode">PIN code</Label>
              <Input
                id="zone-pincode"
                placeholder="e.g. 575001"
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
            <Label htmlFor="zone-description">Description</Label>
            <Input
              id="zone-description"
              placeholder="Brief coverage description"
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
              Cancel
            </Button>
            <Button type="submit" disabled={saving}>
              {saving ? "Saving…" : editingZone ? "Save changes" : "Create zone"}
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
            ? `Deactivate ${toggleTarget.zoneName}?`
            : `Activate ${toggleTarget?.zoneName}?`
        }
        description={toggleTarget?.status === "Active" ? (deactivationImpact ? `Deactivating this zone will deactivate ${deactivationImpact.activeMeters} active meter(s). ${deactivationImpact.activeConsumers} active consumer(s) are in this zone.` : "Loading the zone impact…") : "Reactivate this zone?"}
        confirmText={
          toggleTarget?.status === "Active" ? "Deactivate" : "Activate"
        }
        variant={toggleTarget?.status === "Active" ? "destructive" : "default"}
        loading={statusSaving}
        onConfirm={() => void handleConfirmToggle()}
      />
    </div>
  );
}
