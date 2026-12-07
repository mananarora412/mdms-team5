import { useEffect, useMemo, useState } from "react";
import { useTranslation } from "react-i18next";
import { useNavigate, useParams, useSearchParams } from "react-router-dom";
import {
  ArrowLeft,
  Building2,
  Users,
  Gauge,
  Zap,
  AlertTriangle,
} from "lucide-react";

import {
  Button,
  ChartCard,
  DataTable,
  EmptyState,
  PageHeader,
  Skeleton,
  StatCard,
  StatusBadge,
  Tabs,
  TabsContent,
  TabsList,
  TabsTrigger,
} from "../../../shared/components";

import { formatLocalizedDate, formatLocalizedNumber } from "../../../shared/i18n/format";
import {
  ENTERPRISE_ZONE_ALERTS_PAGE_SIZE,
  ENTERPRISE_ZONE_METERS_PAGE_SIZE,
  ENTERPRISE_ZONE_USERS_PAGE_SIZE,
  getEnterpriseZoneDetailsData,
} from "../services/enterpriseZoneService";
import type { Zone, User, Meter, Alert, ConsumptionSeries, MeterRow, AlertRow } from "../types/EnterpriseZoneDetails";








export default function EnterpriseZoneDetails() {
  const { t, i18n } = useTranslation();
  const navigate = useNavigate();
  const { zoneId } = useParams();
  const [searchParams, setSearchParams] = useSearchParams();

  const [zones, setZones] = useState<Zone[]>([]);
  const [users, setUsers] = useState<User[]>([]);
  const [meters, setMeters] = useState<Meter[]>([]);
  const [alerts, setAlerts] = useState<Alert[]>([]);
  const [zoneAdmin, setZoneAdmin] = useState<User | undefined>();
  const [tableTotals, setTableTotals] = useState({ users: 0, meters: 0, alerts: 0 });
  const [consumptionSeries, setConsumptionSeries] = useState<
    ConsumptionSeries[]
  >([]);

  const [loading, setLoading] = useState(true);
  const [error, setError] = useState<string | null>(null);

  const readPage = (key: string) => Math.max(1, Number(searchParams.get(key)) || 1);
  const usersPage = readPage("usersPage");
  const metersPage = readPage("metersPage");
  const alertsPage = readPage("alertsPage");
  const usersSortBy = searchParams.get("usersSortBy") === "fullName" ? "fullName" : "fullName";
  const usersSortDir = searchParams.get("usersSortDir") === "desc" ? "desc" : "asc";
  const meterSortOptions = ["meterNumber", "ownerName", "lastReading"];
  const metersSortBy = meterSortOptions.includes(searchParams.get("metersSortBy") ?? "") ? searchParams.get("metersSortBy")! : "meterNumber";
  const metersSortDir = searchParams.get("metersSortDir") === "desc" ? "desc" : "asc";
  const alertSortOptions = ["title", "severity", "status", "createdAt"];
  const alertsSortBy = alertSortOptions.includes(searchParams.get("alertsSortBy") ?? "") ? searchParams.get("alertsSortBy")! : "createdAt";
  const alertsSortDir = searchParams.get("alertsSortDir") === "asc" ? "asc" : "desc";
  const updateQuery = (updates: Record<string, string | null>) => {
    const next = new URLSearchParams(searchParams);
    for (const [key, value] of Object.entries(updates)) {
      if (value) next.set(key, value);
      else next.delete(key);
    }
    setSearchParams(next);
  };

  useEffect(() => {
    const fetchData = async () => {
      try {
        setLoading(true);
        setError(null);

        const numericZoneId = Number(zoneId);
        if (!Number.isInteger(numericZoneId) || numericZoneId <= 0) {
          throw new Error(t("enterprise.zoneDetails.invalidZoneId"));
        }
        const result = await getEnterpriseZoneDetailsData(numericZoneId, {
          usersPage,
          metersPage,
          alertsPage,
          usersSortBy,
          usersSortDir,
          metersSortBy,
          metersSortDir,
          alertsSortBy,
          alertsSortDir,
        });

        setZones(result.zones);
        setUsers(result.users.items);
        setMeters(result.meters.items);
        setAlerts(result.alerts.items);
        setZoneAdmin(result.zoneAdmin);
        setTableTotals({
          users: result.users.totalCount,
          meters: result.meters.totalCount,
          alerts: result.alerts.totalCount,
        });
        setConsumptionSeries(result.consumptionSeries);
      } catch (err) {
        console.error("Failed to fetch zone details:", err);
        setError(t("enterprise.zoneDetails.loadError"));
      } finally {
        setLoading(false);
      }
    };

    fetchData();
  }, [zoneId, usersPage, metersPage, alertsPage, usersSortBy, usersSortDir, metersSortBy, metersSortDir, alertsSortBy, alertsSortDir, t]);

  const selectedZone = useMemo(() => {
    return zones.find((zone) => zone.zoneId === Number(zoneId));
  }, [zones, zoneId]);

  const zoneUsers = users;
  const zoneMeters = meters;
  const zoneAlerts = alerts;
  const activeMeters = selectedZone?.activeMeterCount ?? 0;

  const zoneConsumption = useMemo(() => {
    if (!selectedZone) return [];

    return consumptionSeries.filter(
      (series) =>
        (series.zoneId === selectedZone.zoneId ||
          series.scopeId === selectedZone.zoneId) &&
        (series.scope === "zone" || !series.scope),
    );
  }, [consumptionSeries, selectedZone]);

  const currentConsumption = zoneConsumption.reduce(
    (total, item) => total + (item.currentKwh ?? 0),
    0,
  );

  const previousConsumption = zoneConsumption.reduce(
    (total, item) => total + (item.previousKwh ?? 0),
    0,
  );

  const consumptionChange =
    previousConsumption > 0
      ? ((currentConsumption - previousConsumption) / previousConsumption) * 100
      : 0;

  const meterRows: MeterRow[] = useMemo(() => {
    return zoneMeters.map((meter) => {
      return {
        meterNumber: meter.meterNumber,
        ownerName: meter.ownerName ?? t("enterprise.meters.unknownConsumer"),
        address: meter.address,
        tariffCategory: meter.tariffCategory ?? "—",
        lastReading: meter.lastReading ?? 0,
        status: meter.status,
      };
    });
  }, [zoneMeters, t]);

  const alertRows: AlertRow[] = useMemo(() => {
    return zoneAlerts.map((alert) => ({
      id: alert.id,
      title: alert.title,
      meterNumber: alert.meterNumber ?? "—",
      description: alert.description ?? "—",
      severity: alert.severity,
      status: alert.status,
      createdAt: alert.createdAt
        ? formatLocalizedDate(alert.createdAt, undefined, i18n.language)
        : "—",
    }));
  }, [zoneAlerts, i18n.language]);

  const meterColumns = [
    {
      key: "meterNumber",
      header: t("enterprise.meters.meterNumber"),
      sortable: true,
      cell: (row: MeterRow) => (
        <span className="font-medium">{row.meterNumber}</span>
      ),
    },
    {
      key: "ownerName",
      header: t("enterprise.zoneDetails.consumer"),
      sortable: true,
      cell: (row: MeterRow) => row.ownerName,
    },
    {
      key: "address",
      header: t("enterprise.meters.address"),
      cell: (row: MeterRow) => row.address,
    },
    {
      key: "tariffCategory",
      header: t("zone.reports.tariff"),
      cell: (row: MeterRow) => row.tariffCategory,
    },
    {
      key: "lastReading",
      header: t("meters.lastReading"),
      align: "right" as const,
      sortable: true,
      cell: (row: MeterRow) => (
        <span className="num">{formatLocalizedNumber(row.lastReading, undefined, i18n.language)} {t("meters.unitKwh")}</span>
      ),
    },
    {
      key: "status",
      header: t("common.status"),
      cell: (row: MeterRow) => <StatusBadge status={row.status} />,
    },
  ];

  const alertColumns = [
    {
      key: "title",
      header: t("zone.alerts.alert"),
      sortable: true,
      cell: (row: AlertRow) => (
        <div>
          <div className="font-medium">{row.title}</div>
          <div className="text-xs text-muted-foreground">
            {t("enterprise.zoneDetails.meterPrefix", { meter: row.meterNumber })}
          </div>
        </div>
      ),
    },
    {
      key: "description",
      header: t("enterprise.zones.description"),
      cell: (row: AlertRow) => row.description,
    },
    {
      key: "severity",
      header: t("zone.alerts.severity"),
      sortable: true,
      cell: (row: AlertRow) => <StatusBadge status={row.severity} />,
    },
    {
      key: "status",
      header: t("common.status"),
      sortable: true,
      cell: (row: AlertRow) => <StatusBadge status={row.status} />,
    },
    {
      key: "createdAt",
      header: t("endUser.billDetails.date"),
      sortable: true,
      cell: (row: AlertRow) => row.createdAt,
    },
  ];

  const userColumns = [
    {
      key: "fullName",
      header: t("zone.users.name"),
      sortable: true,
      sortValue: (row: User) => row.fullName,
      cell: (row: User) => (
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
      cell: (row: User) => row.email ?? "—",
    },
    {
      key: "phone",
      header: t("common.phone"),
      cell: (row: User) => (
        <span className="num text-muted-foreground">{row.phone ?? "—"}</span>
      ),
    },
    {
      key: "role",
      header: t("common.role"),
      cell: (row: User) => (
        <StatusBadge tone="neutral" dot={false} size="sm">
          {row.role}
        </StatusBadge>
      ),
    },
    {
      key: "status",
      header: t("common.status"),
      cell: (row: User) => <StatusBadge status={row.status} />,
    },
  ];

  if (loading) {
    return (
      <div className="space-y-6">
        <Skeleton className="h-8 w-32 rounded-full" />
        <div className="space-y-2">
          <Skeleton className="h-8 w-56" />
          <Skeleton className="h-4 w-72" />
        </div>
        <div className="grid gap-4 md:grid-cols-2">
          <div className="panel space-y-3 p-5">
            <Skeleton className="h-5 w-36" />
            <Skeleton className="h-4 w-full" />
            <Skeleton className="h-4 w-3/4" />
            <Skeleton className="h-4 w-2/3" />
          </div>
          <div className="panel space-y-3 p-5">
            <Skeleton className="h-5 w-36" />
            <Skeleton className="h-4 w-full" />
            <Skeleton className="h-4 w-3/4" />
            <Skeleton className="h-4 w-2/3" />
          </div>
        </div>
        <div className="grid gap-4 sm:grid-cols-2 xl:grid-cols-4">
          {Array.from({ length: 4 }).map((_, index) => (
            <div key={index} className="panel space-y-4 p-4">
              <Skeleton className="h-4 w-24" />
              <Skeleton className="h-7 w-16" />
              <Skeleton className="h-3 w-28" />
            </div>
          ))}
        </div>
      </div>
    );
  }

  if (error) {
    return (
      <div className="space-y-6">
        <Button
          variant="outline"
          size="sm"
          onClick={() => navigate("/enterprise/zones")}
        >
          <ArrowLeft className="mr-1.5 size-3.5" />
          {t("enterprise.zoneDetails.backToZones")}
        </Button>

        <div className="panel">
          <EmptyState
            icon={AlertTriangle}
            title={t("enterprise.zoneDetails.unableToLoad")}
            description={error}
          />
        </div>
      </div>
    );
  }

  if (!selectedZone) {
    return (
      <div className="space-y-6">
        <Button
          variant="outline"
          size="sm"
          onClick={() => navigate("/enterprise/zones")}
        >
          <ArrowLeft className="mr-1.5 size-3.5" />
          {t("enterprise.zoneDetails.backToZones")}
        </Button>

        <div className="panel">
          <EmptyState
            icon={Building2}
            title={t("enterprise.zoneDetails.notFoundTitle")}
            description={t("enterprise.zoneDetails.notFoundDesc")}
          />
        </div>
      </div>
    );
  }

  return (
    <div className="space-y-6">
      {/* Back Button */}
      <Button
        variant="outline"
        size="sm"
        onClick={() => navigate("/enterprise/zones")}
      >
        <ArrowLeft className="mr-1.5 size-3.5" />
        {t("enterprise.zoneDetails.backToZones")}
      </Button>

      {/* Header */}
      <PageHeader
        eyebrow={`${t("enterprise.zones.zoneIdPrefix", { id: selectedZone.zoneId })} · ${selectedZone.location}`}
        title={selectedZone.zoneName}
        subtitle={selectedZone.description}
        actions={<StatusBadge status={selectedZone.status} size="md" />}
      />

      {/* Zone Information */}
      <div className="grid gap-4 md:grid-cols-2">
        <div className="panel p-5">
          <div className="mb-4 flex items-center gap-2">
            <span className="grid size-7 place-items-center rounded-md border border-border bg-surface text-primary">
              <Building2 className="size-4" strokeWidth={1.75} />
            </span>
            <h3 className="text-[14px] font-semibold tracking-[-0.01em] text-foreground">
              {t("enterprise.zoneDetails.zoneInfoTitle")}
            </h3>
          </div>

          <div className="space-y-3 text-[13px]">
            <div className="flex justify-between gap-4">
              <span className="text-muted-foreground">{t("enterprise.zones.zoneName")}</span>
              <span className="font-medium text-foreground">
                {selectedZone.zoneName}
              </span>
            </div>

            <div className="flex justify-between gap-4">
              <span className="text-muted-foreground">{t("enterprise.zones.location")}</span>
              <span className="font-medium text-foreground">
                {selectedZone.location}
              </span>
            </div>

            <div className="flex justify-between gap-4">
              <span className="text-muted-foreground">{t("enterprise.zones.pinCode")}</span>
              <span className="num font-medium text-foreground">
                {selectedZone.pincode ?? "—"}
              </span>
            </div>

            <div className="flex justify-between gap-4">
              <span className="text-muted-foreground">{t("common.status")}</span>
              <StatusBadge status={selectedZone.status} />
            </div>
          </div>
        </div>

        <div className="panel p-5">
          <div className="mb-4 flex items-center gap-2">
            <span className="grid size-7 place-items-center rounded-md border border-border bg-surface text-primary">
              <Users className="size-4" strokeWidth={1.75} />
            </span>
            <h3 className="text-[14px] font-semibold tracking-[-0.01em] text-foreground">
              {t("enterprise.zoneDetails.zoneAdminTitle")}
            </h3>
          </div>

          {zoneAdmin ? (
            <div className="space-y-3 text-[13px]">
              <div className="flex justify-between gap-4">
                <span className="text-muted-foreground">{t("zone.users.name")}</span>
                <span className="font-medium text-foreground">
                  {zoneAdmin.fullName}
                </span>
              </div>

              <div className="flex justify-between gap-4">
                <span className="text-muted-foreground">{t("common.email")}</span>
                <span className="font-medium text-foreground">
                  {zoneAdmin.email ?? "—"}
                </span>
              </div>

              <div className="flex justify-between gap-4">
                <span className="text-muted-foreground">{t("common.phone")}</span>
                <span className="num font-medium text-foreground">
                  {zoneAdmin.phone ?? "—"}
                </span>
              </div>

              <div className="flex justify-between gap-4">
                <span className="text-muted-foreground">{t("enterprise.zoneDetails.accountStatus")}</span>
                <StatusBadge status={zoneAdmin.status} />
              </div>
            </div>
          ) : (
            <p className="text-[13px] text-muted-foreground">
              {t("enterprise.zoneDetails.noAdminAssigned")}
            </p>
          )}
        </div>
      </div>

      {/* Statistics */}
      <div className="grid gap-4 sm:grid-cols-2 xl:grid-cols-4">
        <StatCard
          label={t("enterprise.dashboard.totalMeters")}
          value={formatLocalizedNumber(selectedZone.meterCount ?? tableTotals.meters, undefined, i18n.language)}
          icon={Gauge}
          caption={t("enterprise.zoneDetails.registeredInZone")}
        />

        <StatCard
          label={t("zone.dashboard.activeMeters")}
          value={formatLocalizedNumber(activeMeters, undefined, i18n.language)}
          icon={Zap}
          caption={t("enterprise.zones.activeZonesCaption")}
        />

        <StatCard
          label={t("enterprise.users.consumers")}
          value={formatLocalizedNumber(selectedZone.customerCount ?? 0, undefined, i18n.language)}
          icon={Users}
          caption={t("enterprise.zones.totalConsumersCaption")}
        />

        <StatCard
          label={t("enterprise.zoneDetails.zoneAlerts")}
          value={formatLocalizedNumber(tableTotals.alerts, undefined, i18n.language)}
          icon={AlertTriangle}
          caption={t("enterprise.zoneDetails.zoneAlertsCaption")}
        />
      </div>

      {/* Consumption */}
      <ChartCard
        title={t("endUser.dashboard.consumptionOverview")}
        description={t("enterprise.zoneDetails.consumptionDesc")}
      >
        <div className="grid gap-6 md:grid-cols-3">
          <div>
            <p className="eyebrow">{t("enterprise.reports.currentConsumption")}</p>
            <p className="num mt-1.5 text-[24px] font-semibold tracking-[-0.02em] text-foreground">
              {formatLocalizedNumber(currentConsumption, undefined, i18n.language)}{" "}
              <span className="text-[13px] font-medium text-subtle-foreground">
                {t("meters.unitKwh")}
              </span>
            </p>
          </div>

          <div>
            <p className="eyebrow">{t("enterprise.reports.previousConsumption")}</p>
            <p className="num mt-1.5 text-[24px] font-semibold tracking-[-0.02em] text-foreground">
              {formatLocalizedNumber(previousConsumption, undefined, i18n.language)}{" "}
              <span className="text-[13px] font-medium text-subtle-foreground">
                {t("meters.unitKwh")}
              </span>
            </p>
          </div>

          <div>
            <p className="eyebrow">{t("enterprise.reports.consumptionChange")}</p>
            <p
              className={`num mt-1.5 text-[24px] font-semibold tracking-[-0.02em] ${
                consumptionChange > 0
                  ? "text-destructive"
                  : consumptionChange < 0
                    ? "text-success"
                    : "text-foreground"
              }`}
            >
              {consumptionChange > 0 ? "+" : ""}
              {formatLocalizedNumber(consumptionChange, { minimumFractionDigits: 1, maximumFractionDigits: 1 }, i18n.language)}%
            </p>
          </div>
        </div>
      </ChartCard>

      {/* Zone Records Tabs: Meters & Users (§3.8) */}
      <Tabs defaultValue="meters" className="space-y-4">
        <TabsList>
          <TabsTrigger value="meters">
            {t("enterprise.zoneDetails.metersTab", { count: tableTotals.meters })}
          </TabsTrigger>
          <TabsTrigger value="users">
            {t("enterprise.zoneDetails.usersTab", { count: tableTotals.users })}
          </TabsTrigger>
          <TabsTrigger value="alerts">
            {t("enterprise.zoneDetails.alertsTab", { count: tableTotals.alerts })}
          </TabsTrigger>
        </TabsList>

        <TabsContent value="meters">
          <ChartCard
            title={t("enterprise.zoneDetails.zoneMetersTitle")}
            description={t("enterprise.zoneDetails.zoneMetersDesc", { count: tableTotals.meters, zone: selectedZone.zoneName })}
          >
            <DataTable
              columns={meterColumns}
              rows={meterRows}
              getRowKey={(row) => row.meterNumber}
              currentPage={metersPage}
              pageSize={ENTERPRISE_ZONE_METERS_PAGE_SIZE}
              totalRecords={tableTotals.meters}
              onPageChange={(page) => updateQuery({ metersPage: page > 1 ? String(page) : null })}
              sortColumn={metersSortBy}
              sortDirection={metersSortDir}
              onSortChange={(column, direction) => updateQuery({ metersSortBy: direction ? column : null, metersSortDir: direction, metersPage: null })}
              showPagination
              empty={
                <EmptyState
                  icon={Gauge}
                  title={t("enterprise.meters.emptyTitle")}
                  description={t("enterprise.zoneDetails.noMetersDesc")}
                />
              }
            />
          </ChartCard>
        </TabsContent>

        <TabsContent value="users">
          <ChartCard
            title={t("enterprise.zoneDetails.zoneUsersTitle")}
            description={t("enterprise.zoneDetails.zoneUsersDesc", { count: tableTotals.users, zone: selectedZone.zoneName })}
          >
            <DataTable
              columns={userColumns}
              rows={zoneUsers}
              getRowKey={(row) => row.id}
              currentPage={usersPage}
              pageSize={ENTERPRISE_ZONE_USERS_PAGE_SIZE}
              totalRecords={tableTotals.users}
              onPageChange={(page) => updateQuery({ usersPage: page > 1 ? String(page) : null })}
              sortColumn={usersSortBy}
              sortDirection={usersSortDir}
              onSortChange={(column, direction) => updateQuery({ usersSortBy: direction ? column : null, usersSortDir: direction, usersPage: null })}
              showPagination
              empty={
                <EmptyState
                  icon={Users}
                  title={t("enterprise.users.emptyTitle")}
                  description={t("enterprise.zoneDetails.noUsersDesc")}
                />
              }
            />
          </ChartCard>
        </TabsContent>

        <TabsContent value="alerts">
          <ChartCard
            title={t("enterprise.zoneDetails.zoneAlerts")}
            description={t("enterprise.zoneDetails.zoneAlertsDesc")}
          >
            <DataTable
              columns={alertColumns}
              rows={alertRows}
              getRowKey={(row) => row.id}
              currentPage={alertsPage}
              pageSize={ENTERPRISE_ZONE_ALERTS_PAGE_SIZE}
              totalRecords={tableTotals.alerts}
              onPageChange={(page) => updateQuery({ alertsPage: page > 1 ? String(page) : null })}
              sortColumn={alertsSortBy}
              sortDirection={alertsSortDir}
              onSortChange={(column, direction) => updateQuery({ alertsSortBy: direction ? column : null, alertsSortDir: direction, alertsPage: null })}
              showPagination
              empty={
                <EmptyState
                  icon={AlertTriangle}
                  title={t("enterprise.alerts.emptyTitle")}
                  description={t("enterprise.zoneDetails.noAlertsDesc")}
                />
              }
            />
          </ChartCard>
        </TabsContent>
      </Tabs>
    </div>
  );
}
