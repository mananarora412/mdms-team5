import { useCallback, useEffect, useState } from "react";
import { useSearchParams } from "react-router-dom";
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

import { getEnterpriseUsersData, type EnterpriseUserRole } from "../services/enterpriseUserService";
import type { Zone, UserRow } from "../types/EnterpriseUsers";




export default function EnterpriseUsers() {
  const [searchParams, setSearchParams] = useSearchParams();
  const [userRows, setUserRows] = useState<UserRow[]>([]);
  const [zones, setZones] = useState<Zone[]>([]);
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState<string | null>(null);
  const [totalCount, setTotalCount] = useState(0);
  const [roleCounts, setRoleCounts] = useState({ EnterpriseAdmin: 0, ZoneAdmin: 0, Consumer: 0 });
  const [analytics, setAnalytics] = useState<{
    totalUsers: number; activeUsers: number; deactivatedUsers: number; pendingUsers: number;
    availableYears: number[]; breakdown: Array<{ status: string; count: number; percentage: number }>;
  } | null>(null);
  const [viewingUser, setViewingUser] = useState<UserRow | null>(null);

  const roleValues: EnterpriseUserRole[] = ["EnterpriseAdmin", "ZoneAdmin", "Consumer"];
  const roleParam = searchParams.get("role");
  const activeTab = roleValues.includes(roleParam as EnterpriseUserRole) ? roleParam as EnterpriseUserRole : "ZoneAdmin";
  const search = searchParams.get("search") ?? "";
  const zoneFilter = searchParams.get("zoneId") ?? "all";
  const statusFilter = searchParams.get("status") ?? "all";
  const selectedYear = searchParams.get("year") ?? String(new Date().getFullYear());
  const parsedPage = Number(searchParams.get("page"));
  const currentPage = Number.isInteger(parsedPage) && parsedPage > 0 ? parsedPage : 1;
  const sortColumn = searchParams.get("sortBy") ?? "fullName";
  const sortDirection = searchParams.get("sortDir") === "desc" ? "desc" : "asc";
  const updateParams = useCallback((updates: Record<string, string | null>, replace = false) => {
    const next = new URLSearchParams(searchParams);
    for (const [key, value] of Object.entries(updates)) {
      if (value) next.set(key, value);
      else next.delete(key);
    }
    if (next.toString() !== searchParams.toString()) setSearchParams(next, { replace });
  }, [searchParams, setSearchParams]);

  useEffect(() => {
    const fetchData = async () => {
      try {
        setLoading(true);
        setError(null);

        const result = await getEnterpriseUsersData({
          role: activeTab,
          page: currentPage,
          pageSize: 10,
          search,
          zoneId: zoneFilter === "all" ? undefined : Number(zoneFilter),
          status: statusFilter === "all" ? undefined : statusFilter,
          year: Number(selectedYear),
          sortBy: sortColumn,
          sortDir: sortDirection,
        });
        setUserRows(result.rows);
        setZones(result.zones);
        setTotalCount(result.page.totalCount);
        setRoleCounts(result.roleCounts);
        setAnalytics(result.analytics);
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
  }, [activeTab, currentPage, search, zoneFilter, statusFilter, selectedYear, sortColumn, sortDirection]);

  const availableYears = analytics?.availableYears ?? [];
  const donutData = (analytics?.breakdown ?? [])
    .filter((entry) => entry.status === "Active" || entry.status === "Deactivated")
    .map((entry) => ({
      name: entry.status,
      value: entry.count,
      color: entry.status === "Active" ? "var(--chart-2)" : "var(--chart-5)",
    }));
  const activeUsers = analytics?.activeUsers ?? 0;
  const adminCount = roleCounts.EnterpriseAdmin + roleCounts.ZoneAdmin;
  const consumerCount = roleCounts.Consumer;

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
      <Select value={zoneFilter} onValueChange={(value) => updateParams({ zoneId: value === "all" ? null : value, page: null })}>
        <SelectTrigger className="w-[155px]" aria-label="Filter by zone">
          <SelectValue placeholder="All Zones" />
        </SelectTrigger>
        <SelectContent>
          <SelectItem value="all">All Zones</SelectItem>
          {zones.map((zone) => (
            <SelectItem key={zone.id} value={String(zone.zoneId)}>
              {zone.zoneName}
            </SelectItem>
          ))}
        </SelectContent>
      </Select>

      <Select value={statusFilter} onValueChange={(value) => updateParams({ status: value === "all" ? null : value, page: null })}>
        <SelectTrigger className="w-[145px]" aria-label="Filter by status">
          <SelectValue placeholder="All Statuses" />
        </SelectTrigger>
        <SelectContent>
          <SelectItem value="all">All Statuses</SelectItem>
          <SelectItem value="Active">Active</SelectItem>
          <SelectItem value="Deactivated">Deactivated</SelectItem>
          <SelectItem value="Pending">Pending</SelectItem>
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
          value={roleCounts.EnterpriseAdmin + roleCounts.ZoneAdmin + roleCounts.Consumer}
          icon={Users}
          caption="All registered accounts"
        />

        <StatCard
          label="Administrators"
          value={adminCount}
          icon={ShieldCheck}
          caption="Enterprise & zone admins"
        />

        <StatCard
          label="Consumers"
          value={consumerCount}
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
          <Select value={selectedYear} onValueChange={(value) => updateParams({ year: value === "All" ? null : value, page: null })}>
            <SelectTrigger className="w-[130px]" aria-label="Select year">
              <SelectValue placeholder="All years" />
            </SelectTrigger>
            <SelectContent>
              {availableYears.map((year) => (
                <SelectItem key={year} value={String(year)}>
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

      {/* Separate role tabs map directly to the backend's role filter. */}
      <Tabs
        value={activeTab}
        onValueChange={(value) => updateParams({ role: value, page: null })}
        className="space-y-4"
      >
        <TabsList>
          <TabsTrigger value="EnterpriseAdmin">
            Enterprise Admins ({roleCounts.EnterpriseAdmin})
          </TabsTrigger>
          <TabsTrigger value="ZoneAdmin">
            Zone Admins ({roleCounts.ZoneAdmin})
          </TabsTrigger>
          <TabsTrigger value="Consumer">
            Consumers ({roleCounts.Consumer})
          </TabsTrigger>
        </TabsList>

        {roleValues.map((role) => (
        <TabsContent key={role} value={role}>
          <DataTable
            columns={columns}
            rows={userRows}
            getRowKey={(row) => row.id}
            loading={loading}
            currentPage={currentPage}
            pageSize={10}
            totalRecords={totalCount}
            onPageChange={(nextPage) => updateParams({ page: nextPage > 1 ? String(nextPage) : null })}
            sortColumn={sortColumn}
            sortDirection={sortDirection}
            onSortChange={(column, direction) => updateParams({ sortBy: direction ? column : null, sortDir: direction, page: null })}
            showPagination
            searchValue={search}
            onSearchChange={(value) => updateParams({ search: value || null, page: null }, true)}
            searchPlaceholder={`Search ${role === "Consumer" ? "consumer" : "administrator"} name, email, or phone...`}
            filters={sharedFilters}
            rowActions={getRowActions}
            empty={
              <EmptyState
                icon={role === "Consumer" ? UserRound : ShieldCheck}
                title="No users found"
                description="No accounts match the current search and filters."
              />
            }
          />
        </TabsContent>
        ))}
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
