import { useCallback, useEffect, useState, type FormEvent } from "react";
import { useTranslation } from "react-i18next";
import { useSearchParams } from "react-router-dom";
import {
  Eye,
  MapPin,
  Pencil,
  Power,
  PowerOff,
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
  Tabs,
  TabsContent,
  TabsList,
  TabsTrigger,
  toast,
  type RowActionItem,
} from "../../../shared/components";

import { formatLocalizedNumber, translateStatusLabel } from "../../../shared/i18n/format";
import { getEnterpriseUsersData, type EnterpriseUserRole } from "../services/enterpriseUserService";
import type { Zone, UserRow } from "../types/EnterpriseUsers";
import { updateUser, updateUserStatus } from "../services/enterpriseManagementService";
import { isApiError } from "../../../shared/types/api";




export default function EnterpriseUsers() {
  const { t, i18n } = useTranslation();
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
  const [editingUser, setEditingUser] = useState<UserRow | null>(null);
  const [statusTarget, setStatusTarget] = useState<UserRow | null>(null);
  const [userForm, setUserForm] = useState({ fullName: "", phone: "", role: "", zoneId: "" });
  const [saving, setSaving] = useState(false);
  const [writeErrors, setWriteErrors] = useState<Record<string, string>>({});
  const [statusSaving, setStatusSaving] = useState(false);
  const [refreshKey, setRefreshKey] = useState(0);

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
          t("enterprise.users.loadError"),
        );
      } finally {
        setLoading(false);
      }
    };

    fetchData();
  }, [activeTab, currentPage, search, zoneFilter, statusFilter, selectedYear, sortColumn, sortDirection, refreshKey, t]);

  const openUserEdit = (row: UserRow) => { setEditingUser(row); setWriteErrors({}); setUserForm({ fullName: row.fullName, phone: row.phone === "—" ? "" : row.phone, role: row.role, zoneId: zones.find((zone) => zone.zoneName === row.zoneName)?.zoneId.toString() ?? "" }); };
  const saveUser = async (event: FormEvent<HTMLFormElement>) => {
    event.preventDefault(); if (!editingUser) return;
    setSaving(true);
    try {
      await updateUser(editingUser.userId, { fullName: userForm.fullName.trim(), phone: userForm.phone.trim() || undefined, ...(editingUser.role !== "Consumer" ? { role: userForm.role, zoneId: userForm.role === "ZoneAdmin" && userForm.zoneId ? Number(userForm.zoneId) : undefined } : {}) });
      toast.success(t("enterprise.users.updatedToast")); setEditingUser(null); setRefreshKey((key) => key + 1);
    } catch (err) { if (isApiError(err)) setWriteErrors(Object.fromEntries(Object.entries(err.fieldErrors).map(([key, messages]) => [(key.split(".").at(-1) ?? key).toLowerCase(), messages[0] ?? t("common.checkValue")]))); toast.error(err instanceof Error ? err.message : t("enterprise.users.updateError")); }
    finally { setSaving(false); }
  };

  const availableYears = analytics?.availableYears ?? [];
  const donutData = (analytics?.breakdown ?? [])
    .filter((entry) => entry.status === "Active" || entry.status === "Deactivated")
    .map((entry) => ({
      name: entry.status,
      label: translateStatusLabel(entry.status, t),
      value: entry.count,
      color: entry.status === "Active" ? "var(--chart-2)" : "var(--chart-5)",
    }));
  const activeUsers = analytics?.activeUsers ?? 0;
  const adminCount = roleCounts.EnterpriseAdmin + roleCounts.ZoneAdmin;
  const consumerCount = roleCounts.Consumer;

  const translateRoleLabel = (role: string) => {
    if (role === "EnterpriseAdmin") return t("roles.enterprise.label");
    if (role === "ZoneAdmin") return t("roles.zone-admin.label");
    if (role === "Consumer") return t("roles.end-user.label");
    return role;
  };

  const columns = [
    {
      key: "fullName",
      header: t("enterprise.users.user"),
      sortable: true,
      sortValue: (row: UserRow) => row.fullName,
      cell: (row: UserRow) => (
        <div>
          <div className="font-medium text-foreground">{row.fullName}</div>
          <div className="num text-xs text-muted-foreground">
            {t("enterprise.users.idPrefix", { id: row.userId })}
          </div>
        </div>
      ),
    },
    {
      key: "email",
      header: t("common.email"),
      sortable: true,
      sortValue: (row: UserRow) => row.email,
      cell: (row: UserRow) => row.email,
    },
    {
      key: "role",
      header: t("common.role"),
      sortable: true,
      sortValue: (row: UserRow) => row.role,
      cell: (row: UserRow) => (
        <StatusBadge tone="neutral" dot={false} size="sm">
          {translateRoleLabel(row.role)}
        </StatusBadge>
      ),
    },
    {
      key: "zoneName",
      header: t("common.zone"),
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
      header: t("common.status"),
      cell: (row: UserRow) => <StatusBadge status={row.status} />,
    },
  ];

  const getRowActions = (row: UserRow): RowActionItem[] => [
    {
      label: t("enterprise.users.viewUser"),
      icon: Eye,
      onClick: () => setViewingUser(row),
    },
    { label: t("enterprise.users.editUser"), icon: Pencil, onClick: () => openUserEdit(row) },
    { label: row.status === "Active" ? t("common.deactivate") : t("common.activate"), icon: row.status === "Active" ? PowerOff : Power, variant: row.status === "Active" ? "destructive" : "default", separator: true, onClick: () => setStatusTarget(row) },
  ];

  const sharedFilters = (
    <div className="flex flex-wrap items-center gap-2">
      <Select value={zoneFilter} onValueChange={(value) => updateParams({ zoneId: value === "all" ? null : value, page: null })}>
        <SelectTrigger className="w-[155px]" aria-label={t("meters.filterByZoneAria")}>
          <SelectValue placeholder={t("meters.allZones")} />
        </SelectTrigger>
        <SelectContent>
          <SelectItem value="all">{t("meters.allZones")}</SelectItem>
          {zones.map((zone) => (
            <SelectItem key={zone.id} value={String(zone.zoneId)}>
              {zone.zoneName}
            </SelectItem>
          ))}
        </SelectContent>
      </Select>

      <Select value={statusFilter} onValueChange={(value) => updateParams({ status: value === "all" ? null : value, page: null })}>
        <SelectTrigger className="w-[145px]" aria-label={t("zone.alerts.filterByStatusAria")}>
          <SelectValue placeholder={t("meters.allStatuses")} />
        </SelectTrigger>
        <SelectContent>
          <SelectItem value="all">{t("meters.allStatuses")}</SelectItem>
          <SelectItem value="Active">{t("status.active")}</SelectItem>
          <SelectItem value="Deactivated">{t("status.deactivated")}</SelectItem>
          <SelectItem value="Pending">{t("status.pending")}</SelectItem>
        </SelectContent>
      </Select>
    </div>
  );

  return (
    <div className="space-y-6">
      <PageHeader
        eyebrow={t("roles.enterprise.label")}
        title={t("pages.userRoleManagement")}
        subtitle={t("enterprise.users.subtitle")}
      />

      {error && (
        <div className="rounded-xl border border-destructive/25 bg-destructive-soft p-4 text-[13px] text-destructive">
          {error}
        </div>
      )}

      {/* Summary Cards */}
      <div className="grid gap-4 sm:grid-cols-2 xl:grid-cols-4">
        <StatCard
          label={t("enterprise.users.totalUsers")}
          value={formatLocalizedNumber(roleCounts.EnterpriseAdmin + roleCounts.ZoneAdmin + roleCounts.Consumer, undefined, i18n.language)}
          icon={Users}
          caption={t("enterprise.users.totalUsersCaption")}
        />

        <StatCard
          label={t("enterprise.users.administrators")}
          value={formatLocalizedNumber(adminCount, undefined, i18n.language)}
          icon={ShieldCheck}
          caption={t("enterprise.users.administratorsCaption")}
        />

        <StatCard
          label={t("enterprise.users.consumers")}
          value={formatLocalizedNumber(consumerCount, undefined, i18n.language)}
          icon={UserRound}
          caption={t("enterprise.users.consumersCaption")}
        />

        <StatCard
          label={t("enterprise.users.activeUsers")}
          value={formatLocalizedNumber(activeUsers, undefined, i18n.language)}
          icon={Users}
          caption={t("enterprise.users.activeUsersCaption")}
        />
      </div>

      {/* Donut Chart: Active vs Deactivated Users with Year Selector (§3.8) */}
      <ChartCard
        title={t("enterprise.users.statusDistTitle")}
        description={t("enterprise.users.statusDistDesc")}
        actions={
          <Select value={selectedYear} onValueChange={(value) => updateParams({ year: value === "All" ? null : value, page: null })}>
            <SelectTrigger className="w-[130px]" aria-label={t("enterprise.users.selectYearAria")}>
              <SelectValue placeholder={t("enterprise.users.allYears")} />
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
                        title={translateStatusLabel(String(item.name), t)}
                        rows={[
                          {
                            label: t("enterprise.users.accounts"),
                            value: formatLocalizedNumber(Number(item.value ?? 0), undefined, i18n.language),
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
                  {entry.label}
                </div>
                <div className="num mt-1.5 text-2xl font-semibold text-foreground">
                  {formatLocalizedNumber(entry.value, undefined, i18n.language)}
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
            {t("enterprise.users.enterpriseAdminsTab", { count: roleCounts.EnterpriseAdmin })}
          </TabsTrigger>
          <TabsTrigger value="ZoneAdmin">
            {t("enterprise.users.zoneAdminsTab", { count: roleCounts.ZoneAdmin })}
          </TabsTrigger>
          <TabsTrigger value="Consumer">
            {t("enterprise.users.consumersTab", { count: roleCounts.Consumer })}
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
            searchPlaceholder={
              role === "Consumer"
                ? t("enterprise.users.searchConsumerPlaceholder")
                : t("enterprise.users.searchAdminPlaceholder")
            }
            filters={sharedFilters}
            rowActions={getRowActions}
            empty={
              <EmptyState
                icon={role === "Consumer" ? UserRound : ShieldCheck}
                title={t("enterprise.users.emptyTitle")}
                description={t("enterprise.users.emptyDesc")}
              />
            }
          />
        </TabsContent>
        ))}
      </Tabs>

      {/* Read-only User Details Modal */}
      <Modal open={Boolean(editingUser)} onOpenChange={(open) => { if (!open) setEditingUser(null); }} title={t("enterprise.users.editUser")} description={t("enterprise.users.editModalDesc")} size="md">
        {editingUser && <form className="space-y-4" onSubmit={(event) => void saveUser(event)}>
          <div className="space-y-1.5"><Label htmlFor="user-full-name">{t("common.fullName")}</Label><Input id="user-full-name" required maxLength={150} value={userForm.fullName} onChange={(e) => setUserForm({ ...userForm, fullName: e.target.value })} />{writeErrors.fullname && <p className="text-xs text-destructive">{writeErrors.fullname}</p>}</div>
          <div className="space-y-1.5"><Label htmlFor="user-phone">{t("common.phone")}</Label><Input id="user-phone" maxLength={15} value={userForm.phone} onChange={(e) => setUserForm({ ...userForm, phone: e.target.value })} />{writeErrors.phone && <p className="text-xs text-destructive">{writeErrors.phone}</p>}</div>
          {editingUser.role !== "Consumer" && <>
            <div className="space-y-1.5"><Label htmlFor="user-role">{t("enterprise.users.adminRoleLabel")}</Label><select id="user-role" className="w-full rounded-lg border border-border bg-background px-3 py-2 text-sm" value={userForm.role} onChange={(e) => setUserForm({ ...userForm, role: e.target.value, zoneId: e.target.value === "ZoneAdmin" ? userForm.zoneId : "" })}><option value="ZoneAdmin">{t("roles.zone-admin.label")}</option><option value="EnterpriseAdmin">{t("roles.enterprise.label")}</option></select></div>
            {userForm.role === "ZoneAdmin" && <div className="space-y-1.5"><Label htmlFor="user-zone">{t("enterprise.users.assignedZoneLabel")}</Label><select id="user-zone" className="w-full rounded-lg border border-border bg-background px-3 py-2 text-sm" required value={userForm.zoneId} onChange={(e) => setUserForm({ ...userForm, zoneId: e.target.value })}><option value="">{t("enterprise.users.selectZone")}</option>{zones.map((zone) => <option key={zone.zoneId} value={zone.zoneId}>{zone.zoneName}</option>)}</select></div>}
          </>}
          <p className="text-xs text-muted-foreground">{t("enterprise.users.emailRoleImmutableHint")}</p>
          <div className="flex justify-end gap-2"><Button type="button" variant="outline" onClick={() => setEditingUser(null)}>{t("common.cancel")}</Button><Button type="submit" disabled={saving}>{saving ? t("common.saving") : t("common.saveChanges")}</Button></div>
        </form>}
      </Modal>
      <ConfirmDialog open={Boolean(statusTarget)} onOpenChange={(open) => { if (!open) setStatusTarget(null); }} title={statusTarget?.status === "Active" ? t("zone.users.deactivateConfirmTitle", { name: statusTarget.fullName }) : t("zone.users.activateConfirmTitle", { name: statusTarget?.fullName ?? "" })} description={t("enterprise.users.toggleStatusConfirmDesc")} confirmText={statusTarget?.status === "Active" ? t("common.deactivate") : t("common.activate")} variant={statusTarget?.status === "Active" ? "destructive" : "default"} loading={statusSaving} onConfirm={() => { if (!statusTarget) return; setStatusSaving(true); void updateUserStatus(statusTarget.userId, statusTarget.status === "Active" ? "Deactivated" : "Active", "Changed by Enterprise Admin").then((response) => { toast.success(t("enterprise.users.statusUpdatedToast", { count: response.data.affectedMeterCount })); setRefreshKey((key) => key + 1); }).catch((err: unknown) => toast.error(err instanceof Error ? err.message : t("enterprise.users.statusUpdateError"))).finally(() => { setStatusSaving(false); setStatusTarget(null); }); }} />

      <Modal
        open={Boolean(viewingUser)}
        onOpenChange={(open) => {
          if (!open) setViewingUser(null);
        }}
        title={viewingUser?.fullName ?? t("enterprise.users.userDetailsTitle")}
        description={
          viewingUser ? `${translateRoleLabel(viewingUser.role)} · ${t("enterprise.users.idPrefix", { id: viewingUser.userId })}` : ""
        }
        size="sm"
      >
        {viewingUser && (
          <div className="space-y-3 text-[13px]">
            <div className="flex justify-between gap-4">
              <span className="text-muted-foreground">{t("common.email")}</span>
              <span className="font-medium text-foreground">
                {viewingUser.email}
              </span>
            </div>
            <div className="flex justify-between gap-4">
              <span className="text-muted-foreground">{t("common.phone")}</span>
              <span className="num font-medium text-foreground">
                {viewingUser.phone}
              </span>
            </div>
            <div className="flex justify-between gap-4">
              <span className="text-muted-foreground">{t("common.zone")}</span>
              <span className="font-medium text-foreground">
                {viewingUser.zoneName}
              </span>
            </div>
            <div className="flex justify-between gap-4">
              <span className="text-muted-foreground">{t("enterprise.users.joined")}</span>
              <span className="num font-medium text-foreground">
                {viewingUser.createdAt}
              </span>
            </div>
            <div className="flex justify-between gap-4">
              <span className="text-muted-foreground">{t("common.status")}</span>
              <StatusBadge status={viewingUser.status} />
            </div>
          </div>
        )}
      </Modal>
    </div>
  );
}
