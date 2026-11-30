import { useEffect, useMemo, useState, type FormEvent } from "react";
import { useNavigate } from "react-router-dom";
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

import { enterpriseAdminService } from "../services/enterpriseAdminService";

interface Zone {
  id: string;
  zoneId: number;
  zoneName: string;
  location: string;
  pincode?: string;
  description?: string;
  status: string;
  adminUserId?: number;
}

interface User {
  id: string;
  userId: number;
  zoneId?: number;
  fullName: string;
  email?: string;
  role: string;
  status: string;
}

interface Meter {
  id: string;
  meterId: number;
  zoneId: number;
  status: string;
}

interface ZoneRow {
  id: string;
  zoneId: number;
  zoneName: string;
  location: string;
  pincode: string;
  description: string;
  adminUserId: string;
  adminName: string;
  meterCount: number;
  consumerCount: number;
  status: string;
}

interface ZoneFormValues {
  zoneName: string;
  adminUserId: string;
  location: string;
  pincode: string;
  description: string;
}

type ZoneFormErrors = Partial<Record<keyof ZoneFormValues, string>>;

const EMPTY_FORM: ZoneFormValues = {
  zoneName: "",
  adminUserId: "",
  location: "",
  pincode: "",
  description: "",
};

export default function EnterpriseZones() {
  const navigate = useNavigate();

  const [zones, setZones] = useState<Zone[]>([]);
  const [users, setUsers] = useState<User[]>([]);
  const [meters, setMeters] = useState<Meter[]>([]);

  const [loading, setLoading] = useState(true);
  const [error, setError] = useState<string | null>(null);

  const [search, setSearch] = useState("");
  const [statusFilter, setStatusFilter] = useState("All");

  // Modal state (Add / Edit Zone — validation only in Phase 1)
  const [modalOpen, setModalOpen] = useState(false);
  const [editingZone, setEditingZone] = useState<ZoneRow | null>(null);
  const [formValues, setFormValues] = useState<ZoneFormValues>(EMPTY_FORM);
  const [formErrors, setFormErrors] = useState<ZoneFormErrors>({});

  // ConfirmDialog state (Activate / Deactivate — Phase 1 read-only preview)
  const [toggleTarget, setToggleTarget] = useState<ZoneRow | null>(null);

  useEffect(() => {
    const fetchData = async () => {
      try {
        setLoading(true);
        setError(null);

        const [zonesResponse, usersResponse, metersResponse] =
          await enterpriseAdminService.getZoneManagementData();

        setZones(zonesResponse.data);
        setUsers(usersResponse.data);
        setMeters(metersResponse.data);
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
  }, []);

  const zoneAdmins = useMemo(
    () => users.filter((u) => u.role === "ZoneAdmin"),
    [users],
  );

  const zoneRows: ZoneRow[] = useMemo(() => {
    return zones.map((zone) => {
      const zoneUsers = users.filter((user) => user.zoneId === zone.zoneId);

      const admin = zoneUsers.find(
        (user) =>
          user.role === "ZoneAdmin" &&
          (user.userId === zone.adminUserId ||
            Number(user.id) === zone.adminUserId),
      );

      const consumers = zoneUsers.filter(
        (user) => user.role === "Consumer" || user.role === "EndUser",
      );

      const zoneMeters = meters.filter((meter) => meter.zoneId === zone.zoneId);

      return {
        id: zone.id,
        zoneId: zone.zoneId,
        zoneName: zone.zoneName,
        location: zone.location,
        pincode: zone.pincode ?? "",
        description: zone.description ?? "",
        adminUserId: zone.adminUserId ? String(zone.adminUserId) : "",
        adminName: admin?.fullName ?? "Not assigned",
        meterCount: zoneMeters.length,
        consumerCount: consumers.length,
        status: zone.status,
      };
    });
  }, [zones, users, meters]);

  const filteredZones = useMemo(() => {
    return zoneRows.filter((zone) => {
      const matchesSearch =
        zone.zoneName.toLowerCase().includes(search.toLowerCase()) ||
        zone.location.toLowerCase().includes(search.toLowerCase()) ||
        zone.adminName.toLowerCase().includes(search.toLowerCase());

      const matchesStatus =
        statusFilter === "All" || zone.status === statusFilter;

      return matchesSearch && matchesStatus;
    });
  }, [zoneRows, search, statusFilter]);

  const activeZones = zones.filter((zone) => zone.status === "Active").length;
  const totalMeters = meters.length;
  const totalConsumers = users.filter(
    (user) => user.role === "Consumer" || user.role === "EndUser",
  ).length;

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

  const handleFormSubmit = (event: FormEvent) => {
    event.preventDefault();
    const errors: ZoneFormErrors = {};

    if (!formValues.zoneName.trim()) {
      errors.zoneName = "Zone name is required.";
    }
    if (!formValues.adminUserId) {
      errors.adminUserId = "Please assign a Zone Admin.";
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

    setModalOpen(false);
    toast.success(
      editingZone
        ? `Zone "${formValues.zoneName}" validated (read-only in Phase 1).`
        : `New zone "${formValues.zoneName}" validated (read-only in Phase 1).`,
    );
  };

  const handleConfirmToggle = () => {
    if (!toggleTarget) return;
    const nextAction =
      toggleTarget.status === "Active" ? "deactivation" : "activation";
    toast.info(
      `Zone ${nextAction} for "${toggleTarget.zoneName}" is read-only in Phase 1.`,
    );
    setToggleTarget(null);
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
      sortable: true,
      sortValue: (row: ZoneRow) => row.adminName,
      cell: (row: ZoneRow) => row.adminName,
    },
    {
      key: "meters",
      header: "Meters",
      align: "right" as const,
      sortable: true,
      sortValue: (row: ZoneRow) => row.meterCount,
      cell: (row: ZoneRow) => (
        <span className="num font-medium">{row.meterCount}</span>
      ),
    },
    {
      key: "consumers",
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
      onClick: () => setToggleTarget(row),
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
          value={zones.length}
          icon={Building2}
          caption="Distribution zones"
        />

        <StatCard
          label="Active Zones"
          value={activeZones}
          icon={Building2}
          caption="Currently operational"
        />

        <StatCard
          label="Total Meters"
          value={totalMeters}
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
        rows={filteredZones}
        getRowKey={(row) => row.id}
        loading={loading}
        pageSize={8}
        showPagination
        searchValue={search}
        onSearchChange={setSearch}
        searchPlaceholder="Search zones, locations, admins..."
        onRowClick={(row) => navigate(`/enterprise/zones/${row.zoneId}`)}
        rowActions={getRowActions}
        filters={
          <Select value={statusFilter} onValueChange={setStatusFilter}>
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
              value={formValues.adminUserId}
              onValueChange={(value) => handleFieldChange("adminUserId", value)}
            >
              <SelectTrigger id="zone-admin" error={formErrors.adminUserId}>
                <SelectValue placeholder="Select a Zone Admin" />
              </SelectTrigger>
              <SelectContent>
                {zoneAdmins.map((admin) => (
                  <SelectItem key={admin.id} value={String(admin.userId)}>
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
            <Button type="submit">
              {editingZone ? "Validate changes" : "Validate & create"}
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
        description="This action previews the status confirmation workflow. Changes are not persisted in Phase 1."
        confirmText={
          toggleTarget?.status === "Active" ? "Deactivate" : "Activate"
        }
        variant={toggleTarget?.status === "Active" ? "destructive" : "default"}
        onConfirm={handleConfirmToggle}
      />
    </div>
  );
}
