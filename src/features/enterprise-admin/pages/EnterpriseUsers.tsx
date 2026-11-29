import { useEffect, useMemo, useState } from "react";
import {
  Users,
  ShieldCheck,
  UserRound,
  MapPin,
} from "lucide-react";

import {
  DataTable,
  EmptyState,
  PageHeader,
  Select,
  SelectContent,
  SelectItem,
  SelectTrigger,
  SelectValue,
  StatCard,
  StatusBadge,
} from "../../../shared/components";

import { enterpriseAdminService } from "../services/enterpriseAdminService";

interface User {
  id: string;
  userId: number;
  zoneId?: number;
  fullName: string;
  email?: string;
  phone?: string;
  role: string;
  status: string;
  createdAt?: string;
}

interface Zone {
  id: string;
  zoneId: number;
  zoneName: string;
  location: string;
}

interface UserRow {
  id: string;
  userId: number;
  fullName: string;
  email: string;
  phone: string;
  role: string;
  zoneName: string;
  status: string;
  createdAt: string;
}

export default function EnterpriseUsers() {
  const [users, setUsers] = useState<User[]>([]);
  const [zones, setZones] = useState<Zone[]>([]);

  const [loading, setLoading] = useState(true);
  const [error, setError] = useState<string | null>(null);

  const [search, setSearch] = useState("");
  const [roleFilter, setRoleFilter] = useState("All");
  const [zoneFilter, setZoneFilter] = useState("All");
  const [statusFilter, setStatusFilter] = useState("All");

  useEffect(() => {
    const fetchData = async () => {
      try {
        setLoading(true);
        setError(null);

        const [usersResponse, zonesResponse] = await Promise.all([
          enterpriseAdminService.getUsers(),
          enterpriseAdminService.getZones(),
        ]);

        setUsers(usersResponse.data);
        setZones(zonesResponse.data);
      } catch (err) {
        console.error("Failed to fetch enterprise user data:", err);
        setError(
          "Unable to load user information. Please check the API server.",
        );
      } finally {
        setLoading(false);
      }
    };

    fetchData();
  }, []);

  const userRows: UserRow[] = useMemo(() => {
    return users.map((user) => {
      const zone = zones.find((z) => z.zoneId === user.zoneId);

      return {
        id: user.id,
        userId: user.userId,
        fullName: user.fullName,
        email: user.email ?? "—",
        phone: user.phone ?? "—",
        role: user.role,
        zoneName: zone?.zoneName ?? "Enterprise",
        status: user.status,
        createdAt: user.createdAt
          ? new Date(user.createdAt).toLocaleDateString()
          : "—",
      };
    });
  }, [users, zones]);

  const filteredUsers = useMemo(() => {
    return userRows.filter((user) => {
      const searchText = search.toLowerCase();

      const matchesSearch =
        user.fullName.toLowerCase().includes(searchText) ||
        user.email.toLowerCase().includes(searchText) ||
        user.phone.toLowerCase().includes(searchText);

      const matchesRole =
        roleFilter === "All" || user.role === roleFilter;

      const matchesZone =
        zoneFilter === "All" || user.zoneName === zoneFilter;

      const matchesStatus =
        statusFilter === "All" || user.status === statusFilter;

      return matchesSearch && matchesRole && matchesZone && matchesStatus;
    });
  }, [userRows, search, roleFilter, zoneFilter, statusFilter]);

  const activeUsers = users.filter(
    (user) => user.status === "Active",
  ).length;

  const zoneAdmins = users.filter(
    (user) => user.role === "ZoneAdmin",
  ).length;

  const consumers = users.filter(
    (user) => user.role === "Consumer" || user.role === "EndUser",
  ).length;

  const roles = useMemo(() => {
    return Array.from(new Set(users.map((user) => user.role)));
  }, [users]);

  const columns = [
    {
      key: "fullName",
      header: "User",
      sortable: true,
      sortValue: (row: UserRow) => row.fullName,
      cell: (row: UserRow) => (
        <div>
          <div className="font-medium text-foreground">{row.fullName}</div>
          <div className="text-xs text-muted-foreground">
            User ID: {row.userId}
          </div>
        </div>
      ),
    },
    {
      key: "email",
      header: "Email",
      sortable: true,
      sortValue: (row: UserRow) => row.email,
      cell: (row: UserRow) => row.email,
    },
    {
      key: "phone",
      header: "Phone",
      cell: (row: UserRow) => row.phone,
    },
    {
      key: "role",
      header: "Role",
      sortable: true,
      sortValue: (row: UserRow) => row.role,
      cell: (row: UserRow) => (
        <StatusBadge tone="neutral" dot={false} size="sm">
          {row.role}
        </StatusBadge>
      ),
    },
    {
      key: "zoneName",
      header: "Zone",
      sortable: true,
      sortValue: (row: UserRow) => row.zoneName,
      cell: (row: UserRow) => (
        <div className="flex items-center gap-1.5">
          <MapPin className="size-3.5 text-muted-foreground" />
          {row.zoneName}
        </div>
      ),
    },
    {
      key: "createdAt",
      header: "Joined",
      sortable: true,
      sortValue: (row: UserRow) => row.createdAt,
      cell: (row: UserRow) => row.createdAt,
    },
    {
      key: "status",
      header: "Status",
      cell: (row: UserRow) => <StatusBadge status={row.status} />,
    },
  ];

  return (
    <div className="space-y-6">
      <PageHeader
        title="User & Role Management"
        subtitle="View and monitor users, roles, and accounts across all distribution zones."
      />

      {error && (
        <div className="rounded-lg border border-destructive/30 bg-destructive-soft p-4 text-sm text-destructive">
          {error}
        </div>
      )}

      {/* Summary Cards */}
      <div className="grid gap-4 sm:grid-cols-2 xl:grid-cols-4">
        <StatCard
          label="Total Users"
          value={users.length}
          icon={Users}
          caption="All registered accounts"
        />

        <StatCard
          label="Zone Administrators"
          value={zoneAdmins}
          icon={ShieldCheck}
          caption="Zone admin accounts"
        />

        <StatCard
          label="Consumers"
          value={consumers}
          icon={UserRound}
          caption="Consumer accounts"
        />

        <StatCard
          label="Active Users"
          value={activeUsers}
          icon={Users}
          caption="Currently active accounts"
        />
      </div>

      {/* Users Table */}
      <DataTable
        columns={columns}
        rows={filteredUsers}
        getRowKey={(row) => row.id}
        loading={loading}
        pageSize={10}
        showPagination
        searchValue={search}
        onSearchChange={setSearch}
        searchPlaceholder="Search name, email, or phone..."
        filters={
          <div className="flex flex-wrap items-center gap-2">
            <Select value={roleFilter} onValueChange={setRoleFilter}>
              <SelectTrigger className="w-[150px]" aria-label="Filter by role">
                <SelectValue placeholder="All Roles" />
              </SelectTrigger>
              <SelectContent>
                <SelectItem value="All">All Roles</SelectItem>
                {roles.map((role) => (
                  <SelectItem key={role} value={role}>
                    {role}
                  </SelectItem>
                ))}
              </SelectContent>
            </Select>

            <Select value={zoneFilter} onValueChange={setZoneFilter}>
              <SelectTrigger className="w-[155px]" aria-label="Filter by zone">
                <SelectValue placeholder="All Zones" />
              </SelectTrigger>
              <SelectContent>
                <SelectItem value="All">All Zones</SelectItem>
                {zones.map((zone) => (
                  <SelectItem key={zone.id} value={zone.zoneName}>
                    {zone.zoneName}
                  </SelectItem>
                ))}
                <SelectItem value="Enterprise">Enterprise</SelectItem>
              </SelectContent>
            </Select>

            <Select value={statusFilter} onValueChange={setStatusFilter}>
              <SelectTrigger className="w-[145px]" aria-label="Filter by status">
                <SelectValue placeholder="All Statuses" />
              </SelectTrigger>
              <SelectContent>
                <SelectItem value="All">All Statuses</SelectItem>
                <SelectItem value="Active">Active</SelectItem>
                <SelectItem value="Inactive">Inactive</SelectItem>
              </SelectContent>
            </Select>
          </div>
        }
        empty={
          <EmptyState
            icon={Users}
            title="No users found"
            description="No user accounts match your current search or filter criteria."
          />
        }
      />
    </div>
  );
}