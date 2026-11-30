import { useCallback, useEffect, useMemo, useState } from "react";
import {
  Eye,
  MapPin,
  ShieldCheck,
  UserRound,
  Users,
} from "lucide-react";
import {
  Cell,
  Pie,
  PieChart,
  ResponsiveContainer,
  Tooltip,
} from "recharts";

import {
  ChartCard,
  ChartTooltipCard,
  DataTable,
  EmptyState,
  Modal,
  PageHeader,
  Select,
  SelectContent,
  SelectItem,
  SelectTrigger,
  SelectValue,
  StatCard,
  StatusBadge,
  Tabs,
  TabsContent,
  TabsList,
  TabsTrigger,
  type RowActionItem,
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
  joinedYear: string;
}

export default function EnterpriseUsers() {
  const [users, setUsers] = useState<User[]>([]);
  const [zones, setZones] = useState<Zone[]>([]);

  const [loading, setLoading] = useState(true);
  const [error, setError] = useState<string | null>(null);

  const [activeTab, setActiveTab] = useState("admins");
  const [search, setSearch] = useState("");
  const [zoneFilter, setZoneFilter] = useState("All");
  const [statusFilter, setStatusFilter] = useState("All");
  const [selectedYear, setSelectedYear] = useState("All");
  const [viewingUser, setViewingUser] = useState<UserRow | null>(null);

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
      const parsedYear = user.createdAt
        ? String(new Date(user.createdAt).getFullYear())
        : "—";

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
          ? new Date(user.createdAt).toLocaleDateString("en-IN")
          : "—",
        joinedYear: parsedYear,
      };
    });
  }, [users, zones]);

  const availableYears = useMemo(() => {
    const years = Array.from(
      new Set(
        userRows
          .map((u) => u.joinedYear)
          .filter((y) => y !== "—" && y !== "NaN"),
      ),
    ).sort((a, b) => b.localeCompare(a));
    return years;
  }, [userRows]);

  const donutData = useMemo(() => {
    const scoped =
      selectedYear === "All"
        ? userRows
        : userRows.filter((u) => u.joinedYear === selectedYear);

    const active = scoped.filter((u) => u.status === "Active").length;
    const deactivated = scoped.filter((u) => u.status !== "Active").length;

    return [
      { name: "Active", value: active, color: "var(--chart-2)" },
      { name: "Deactivated", value: deactivated, color: "var(--chart-5)" },
    ];
  }, [userRows, selectedYear]);

  const adminRows = useMemo(
    () =>
      userRows.filter(
        (u) => u.role === "EnterpriseAdmin" || u.role === "ZoneAdmin",
      ),
    [userRows],
  );

  const consumerRows = useMemo(
    () =>
      userRows.filter(
        (u) => u.role === "Consumer" || u.role === "EndUser",
      ),
    [userRows],
  );

  const filterRows = useCallback(
    (rows: UserRow[]) => {
      const searchText = search.toLowerCase();
      return rows.filter((user) => {
        const matchesSearch =
          !searchText ||
          user.fullName.toLowerCase().includes(searchText) ||
          user.email.toLowerCase().includes(searchText) ||
          user.phone.toLowerCase().includes(searchText);

        const matchesZone =
          zoneFilter === "All" || user.zoneName === zoneFilter;

        const matchesStatus =
          statusFilter === "All" || user.status === statusFilter;

        return matchesSearch && matchesZone && matchesStatus;
      });
    },
    [search, zoneFilter, statusFilter],
  );

  const filteredAdmins = useMemo(
    () => filterRows(adminRows),
    [adminRows, filterRows],
  );

  const filteredConsumers = useMemo(
    () => filterRows(consumerRows),
    [consumerRows, filterRows],
  );

  const activeUsers = users.filter((user) => user.status === "Active").length;

  const columns = [
    {
      key: "fullName",
      header: "User",
      sortable: true,
      sortValue: (row: UserRow) => row.fullName,
      cell: (row: UserRow) => (
        <div>
          <div className="font-medium text-foreground">{row.fullName}</div>
          <div className="num text-xs text-muted-foreground">
            ID: {row.userId}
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
      key: "status",
      header: "Status",
      cell: (row: UserRow) => <StatusBadge status={row.status} />,
    },
  ];

  const getRowActions = (row: UserRow): RowActionItem[] => [
    {
      label: "View user",
      icon: Eye,
      onClick: () => setViewingUser(row),
    },
  ];

  const sharedFilters = (
    <div className="flex flex-wrap items-center gap-2">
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
          <SelectItem value="Deactivated">Deactivated</SelectItem>
        </SelectContent>
      </Select>
    </div>
  );

  return (
    <div className="space-y-6">
      <PageHeader
        eyebrow="Enterprise"
        title="User & Role Management"
        subtitle="View administrators and consumers across all distribution zones."
      />

      {error && (
        <div className="rounded-xl border border-destructive/25 bg-destructive-soft p-4 text-[13px] text-destructive">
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
          label="Administrators"
          value={adminRows.length}
          icon={ShieldCheck}
          caption="Enterprise & zone admins"
        />

        <StatCard
          label="Consumers"
          value={consumerRows.length}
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

      {/* Donut Chart: Active vs Deactivated Users with Year Selector (§3.8) */}
      <ChartCard
        title="User Status Distribution"
        description="Active and deactivated accounts across the selected year"
        actions={
          <Select value={selectedYear} onValueChange={setSelectedYear}>
            <SelectTrigger className="w-[130px]" aria-label="Select year">
              <SelectValue placeholder="All years" />
            </SelectTrigger>
            <SelectContent>
              <SelectItem value="All">All years</SelectItem>
              {availableYears.map((year) => (
                <SelectItem key={year} value={year}>
                  {year}
                </SelectItem>
              ))}
            </SelectContent>
          </Select>
        }
      >
        <div className="flex flex-col items-center justify-center gap-8 py-2 sm:flex-row">
          <div className="h-[220px] w-[220px] shrink-0">
            <ResponsiveContainer width="100%" height="100%">
              <PieChart>
                <Pie
                  data={donutData}
                  dataKey="value"
                  nameKey="name"
                  innerRadius={58}
                  outerRadius={86}
                  paddingAngle={2}
                  stroke="none"
                >
                  {donutData.map((entry) => (
                    <Cell key={entry.name} fill={entry.color} />
                  ))}
                </Pie>
                <Tooltip
                  content={({ active, payload }) => {
                    if (!active || !payload?.length) return null;
                    const item = payload[0];
                    return (
                      <ChartTooltipCard
                        title={String(item.name)}
                        rows={[
                          {
                            label: "Accounts",
                            value: String(item.value ?? 0),
                            color:
                              item.name === "Active"
                                ? "var(--chart-2)"
                                : "var(--chart-5)",
                          },
                        ]}
                      />
                    );
                  }}
                />
              </PieChart>
            </ResponsiveContainer>
          </div>

          <div className="grid w-full max-w-sm grid-cols-2 gap-4">
            {donutData.map((entry) => (
              <div
                key={entry.name}
                className="rounded-xl border border-border bg-surface/50 p-4"
              >
                <div className="flex items-center gap-2 text-xs text-muted-foreground">
                  <span
                    className="size-2.5 rounded-full"
                    style={{ background: entry.color }}
                  />
                  {entry.name}
                </div>
                <div className="num mt-1.5 text-2xl font-semibold text-foreground">
                  {entry.value}
                </div>
              </div>
            ))}
          </div>
        </div>
      </ChartCard>

      {/* Tabs for Admins and Consumers (§3.8) */}
      <Tabs
        value={activeTab}
        onValueChange={setActiveTab}
        className="space-y-4"
      >
        <TabsList>
          <TabsTrigger value="admins">
            Admins ({adminRows.length})
          </TabsTrigger>
          <TabsTrigger value="consumers">
            Consumers ({consumerRows.length})
          </TabsTrigger>
        </TabsList>

        <TabsContent value="admins">
          <DataTable
            columns={columns}
            rows={filteredAdmins}
            getRowKey={(row) => row.id}
            loading={loading}
            pageSize={10}
            showPagination
            searchValue={search}
            onSearchChange={setSearch}
            searchPlaceholder="Search admin name, email, or phone..."
            filters={sharedFilters}
            rowActions={getRowActions}
            empty={
              <EmptyState
                icon={ShieldCheck}
                title="No administrators found"
                description="No administrator accounts match your current filters."
              />
            }
          />
        </TabsContent>

        <TabsContent value="consumers">
          <DataTable
            columns={columns}
            rows={filteredConsumers}
            getRowKey={(row) => row.id}
            loading={loading}
            pageSize={10}
            showPagination
            searchValue={search}
            onSearchChange={setSearch}
            searchPlaceholder="Search consumer name, email, or phone..."
            filters={sharedFilters}
            rowActions={getRowActions}
            empty={
              <EmptyState
                icon={UserRound}
                title="No consumers found"
                description="No consumer accounts match your current filters."
              />
            }
          />
        </TabsContent>
      </Tabs>

      {/* Read-only User Details Modal */}
      <Modal
        open={Boolean(viewingUser)}
        onOpenChange={(open) => {
          if (!open) setViewingUser(null);
        }}
        title={viewingUser?.fullName ?? "User details"}
        description={
          viewingUser ? `${viewingUser.role} · ID ${viewingUser.userId}` : ""
        }
        size="sm"
      >
        {viewingUser && (
          <div className="space-y-3 text-[13px]">
            <div className="flex justify-between gap-4">
              <span className="text-muted-foreground">Email</span>
              <span className="font-medium text-foreground">
                {viewingUser.email}
              </span>
            </div>
            <div className="flex justify-between gap-4">
              <span className="text-muted-foreground">Phone</span>
              <span className="num font-medium text-foreground">
                {viewingUser.phone}
              </span>
            </div>
            <div className="flex justify-between gap-4">
              <span className="text-muted-foreground">Zone</span>
              <span className="font-medium text-foreground">
                {viewingUser.zoneName}
              </span>
            </div>
            <div className="flex justify-between gap-4">
              <span className="text-muted-foreground">Joined</span>
              <span className="num font-medium text-foreground">
                {viewingUser.createdAt}
              </span>
            </div>
            <div className="flex justify-between gap-4">
              <span className="text-muted-foreground">Status</span>
              <StatusBadge status={viewingUser.status} />
            </div>
          </div>
        )}
      </Modal>
    </div>
  );
}
