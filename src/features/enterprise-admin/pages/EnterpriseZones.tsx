import { useEffect, useMemo, useState } from "react";
import { useNavigate } from "react-router-dom";
import {
  Building2,
  Users,
  Gauge,
  Search,
  MapPin,
  Eye,
} from "lucide-react";

import {
  PageHeader,
  StatCard,
  DataTable,
  StatusBadge,
} from "../../../shared/components";

import { Button } from "../../../shared/components/ui/button";
import { Input } from "../../../shared/components/ui/input";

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
  adminName: string;
  meterCount: number;
  consumerCount: number;
  status: string;
}

export default function EnterpriseZones() {
  const navigate = useNavigate();

  const [zones, setZones] = useState<Zone[]>([]);
  const [users, setUsers] = useState<User[]>([]);
  const [meters, setMeters] = useState<Meter[]>([]);

  const [loading, setLoading] = useState(true);
  const [error, setError] = useState<string | null>(null);

  const [search, setSearch] = useState("");
  const [statusFilter, setStatusFilter] = useState("All");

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

  const zoneRows: ZoneRow[] = useMemo(() => {
    return zones.map((zone) => {
      const zoneUsers = users.filter(
        (user) => user.zoneId === zone.zoneId,
      );

      const admin = zoneUsers.find(
        (user) =>
          user.role === "ZoneAdmin" &&
          (user.userId === zone.adminUserId ||
            Number(user.id) === zone.adminUserId),
      );

      const consumers = zoneUsers.filter(
        (user) => user.role === "Consumer" || user.role === "EndUser",
      );

      const zoneMeters = meters.filter(
        (meter) => meter.zoneId === zone.zoneId,
      );

      return {
        id: zone.id,
        zoneId: zone.zoneId,
        zoneName: zone.zoneName,
        location: zone.location,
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

  const activeZones = zones.filter(
    (zone) => zone.status === "Active",
  ).length;

  const totalMeters = meters.length;

  const totalConsumers = users.filter(
    (user) => user.role === "Consumer" || user.role === "EndUser",
  ).length;

  const columns = [
    {
      key: "zoneName",
      header: "Zone",
      sortable: true,
      sortValue: (row: ZoneRow) => row.zoneName,
      cell: (row: ZoneRow) => (
        <div>
          <div className="font-medium text-foreground">{row.zoneName}</div>
          <div className="text-xs text-muted-foreground">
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
    {
      key: "actions",
      header: "Actions",
      cell: (row: ZoneRow) => (
        <Button
          variant="outline"
          size="sm"
          onClick={() => navigate(`/enterprise/zones/${row.zoneId}`)}
        >
          <Eye className="mr-1 size-4" />
          View
        </Button>
      ),
    },
  ];

  return (
    <div className="space-y-6">
      <PageHeader
        title="Zone Management"
        subtitle="Manage electricity distribution zones, administrators, and regional coverage."
      />

      {error && (
        <div className="rounded-lg border border-destructive/30 bg-destructive-soft p-4 text-sm text-destructive">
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
      <div className="space-y-3">
        <div className="flex flex-wrap items-center gap-3">
          <div className="relative w-full max-w-sm">
            <Search className="absolute left-3 top-1/2 size-4 -translate-y-1/2 text-muted-foreground" />

            <Input
              value={search}
              onChange={(event) => setSearch(event.target.value)}
              placeholder="Search zones, locations, admins..."
              className="pl-9"
            />
          </div>

          <select
            value={statusFilter}
            onChange={(event) => setStatusFilter(event.target.value)}
            className="h-9 rounded-md border border-border bg-surface px-3 text-sm text-foreground"
          >
            <option value="All">All statuses</option>
            <option value="Active">Active</option>
            <option value="Inactive">Inactive</option>
          </select>
        </div>

        <DataTable
          columns={columns}
          rows={filteredZones}
          getRowKey={(row) => row.id}
          loading={loading}
          pageSize={8}
          currentPage={1}
          showPagination={true}
          empty={
            <div className="py-8 text-center text-sm text-muted-foreground">
              No zones match your search.
            </div>
          }
        />
      </div>
    </div>
  );
}