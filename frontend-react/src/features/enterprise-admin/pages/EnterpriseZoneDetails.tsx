import { useEffect, useMemo, useState } from "react";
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

import {
  ENTERPRISE_ZONE_ALERTS_PAGE_SIZE,
  ENTERPRISE_ZONE_METERS_PAGE_SIZE,
  ENTERPRISE_ZONE_USERS_PAGE_SIZE,
  getEnterpriseZoneDetailsData,
} from "../services/enterpriseZoneService";
import type { Zone, User, Meter, Alert, ConsumptionSeries, MeterRow, AlertRow } from "../types/EnterpriseZoneDetails";








export default function EnterpriseZoneDetails() {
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
          throw new Error("The zone ID in this address is invalid.");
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
        setError("Unable to load zone details. Please check the API server.");
      } finally {
        setLoading(false);
      }
    };

    fetchData();
  }, [zoneId, usersPage, metersPage, alertsPage, usersSortBy, usersSortDir, metersSortBy, metersSortDir, alertsSortBy, alertsSortDir]);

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
        ownerName: meter.ownerName ?? "Unknown Consumer",
        address: meter.address,
        tariffCategory: meter.tariffCategory ?? "—",
        lastReading: meter.lastReading ?? 0,
        status: meter.status,
      };
    });
  }, [zoneMeters]);

  const alertRows: AlertRow[] = useMemo(() => {
    return zoneAlerts.map((alert) => ({
      id: alert.id,
      title: alert.title,
      meterNumber: alert.meterNumber ?? "—",
      description: alert.description ?? "—",
      severity: alert.severity,
      status: alert.status,
      createdAt: alert.createdAt
        ? new Date(alert.createdAt).toLocaleDateString()
        : "—",
    }));
  }, [zoneAlerts]);

  const meterColumns = [
    {
      key: "meterNumber",
      header: "Meter Number",
      sortable: true,
      cell: (row: MeterRow) => (
        <span className="font-medium">{row.meterNumber}</span>
      ),
    },
    {
      key: "ownerName",
      header: "Consumer",
      sortable: true,
      cell: (row: MeterRow) => row.ownerName,
    },
    {
      key: "address",
      header: "Address",
      cell: (row: MeterRow) => row.address,
    },
    {
      key: "tariffCategory",
      header: "Tariff",
      cell: (row: MeterRow) => row.tariffCategory,
    },
    {
      key: "lastReading",
      header: "Last Reading",
      align: "right" as const,
      sortable: true,
      cell: (row: MeterRow) => (
        <span className="num">{row.lastReading.toLocaleString()} kWh</span>
      ),
    },
    {
      key: "status",
      header: "Status",
      cell: (row: MeterRow) => <StatusBadge status={row.status} />,
    },
  ];

  const alertColumns = [
    {
      key: "title",
      header: "Alert",
      sortable: true,
      cell: (row: AlertRow) => (
        <div>
          <div className="font-medium">{row.title}</div>
          <div className="text-xs text-muted-foreground">
            Meter: {row.meterNumber}
          </div>
        </div>
      ),
    },
    {
      key: "description",
      header: "Description",
      cell: (row: AlertRow) => row.description,
    },
    {
      key: "severity",
      header: "Severity",
      sortable: true,
      cell: (row: AlertRow) => <StatusBadge status={row.severity} />,
    },
    {
      key: "status",
      header: "Status",
      sortable: true,
      cell: (row: AlertRow) => <StatusBadge status={row.status} />,
    },
    {
      key: "createdAt",
      header: "Date",
      sortable: true,
      cell: (row: AlertRow) => row.createdAt,
    },
  ];

  const userColumns = [
    {
      key: "fullName",
      header: "Name",
      sortable: true,
      sortValue: (row: User) => row.fullName,
      cell: (row: User) => (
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
      cell: (row: User) => row.email ?? "—",
    },
    {
      key: "phone",
      header: "Phone",
      cell: (row: User) => (
        <span className="num text-muted-foreground">{row.phone ?? "—"}</span>
      ),
    },
    {
      key: "role",
      header: "Role",
      cell: (row: User) => (
        <StatusBadge tone="neutral" dot={false} size="sm">
          {row.role}
        </StatusBadge>
      ),
    },
    {
      key: "status",
      header: "Status",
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
          Back to Zones
        </Button>

        <div className="panel">
          <EmptyState
            icon={AlertTriangle}
            title="Unable to load zone details"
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
          Back to Zones
        </Button>

        <div className="panel">
          <EmptyState
            icon={Building2}
            title="Zone Not Found"
            description="The requested distribution zone could not be found."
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
        Back to Zones
      </Button>

      {/* Header */}
      <PageHeader
        eyebrow={`Zone ID: ${selectedZone.zoneId} · ${selectedZone.location}`}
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
              Zone Information
            </h3>
          </div>

          <div className="space-y-3 text-[13px]">
            <div className="flex justify-between gap-4">
              <span className="text-muted-foreground">Zone Name</span>
              <span className="font-medium text-foreground">
                {selectedZone.zoneName}
              </span>
            </div>

            <div className="flex justify-between gap-4">
              <span className="text-muted-foreground">Location</span>
              <span className="font-medium text-foreground">
                {selectedZone.location}
              </span>
            </div>

            <div className="flex justify-between gap-4">
              <span className="text-muted-foreground">PIN Code</span>
              <span className="num font-medium text-foreground">
                {selectedZone.pincode ?? "—"}
              </span>
            </div>

            <div className="flex justify-between gap-4">
              <span className="text-muted-foreground">Status</span>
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
              Zone Administrator
            </h3>
          </div>

          {zoneAdmin ? (
            <div className="space-y-3 text-[13px]">
              <div className="flex justify-between gap-4">
                <span className="text-muted-foreground">Name</span>
                <span className="font-medium text-foreground">
                  {zoneAdmin.fullName}
                </span>
              </div>

              <div className="flex justify-between gap-4">
                <span className="text-muted-foreground">Email</span>
                <span className="font-medium text-foreground">
                  {zoneAdmin.email ?? "—"}
                </span>
              </div>

              <div className="flex justify-between gap-4">
                <span className="text-muted-foreground">Phone</span>
                <span className="num font-medium text-foreground">
                  {zoneAdmin.phone ?? "—"}
                </span>
              </div>

              <div className="flex justify-between gap-4">
                <span className="text-muted-foreground">Account Status</span>
                <StatusBadge status={zoneAdmin.status} />
              </div>
            </div>
          ) : (
            <p className="text-[13px] text-muted-foreground">
              No Zone Administrator is currently assigned.
            </p>
          )}
        </div>
      </div>

      {/* Statistics */}
      <div className="grid gap-4 sm:grid-cols-2 xl:grid-cols-4">
        <StatCard
          label="Total Meters"
          value={selectedZone.meterCount ?? tableTotals.meters}
          icon={Gauge}
          caption="Registered in this zone"
        />

        <StatCard
          label="Active Meters"
          value={activeMeters}
          icon={Zap}
          caption="Currently operational"
        />

        <StatCard
          label="Consumers"
          value={selectedZone.customerCount ?? 0}
          icon={Users}
          caption="Registered consumer accounts"
        />

        <StatCard
          label="Zone Alerts"
          value={tableTotals.alerts}
          icon={AlertTriangle}
          caption="Alerts associated with this zone"
        />
      </div>

      {/* Consumption */}
      <ChartCard
        title="Consumption Overview"
        description="Consumption data available for this zone"
      >
        <div className="grid gap-6 md:grid-cols-3">
          <div>
            <p className="eyebrow">Current Consumption</p>
            <p className="num mt-1.5 text-[24px] font-semibold tracking-[-0.02em] text-foreground">
              {currentConsumption.toLocaleString()}{" "}
              <span className="text-[13px] font-medium text-subtle-foreground">
                kWh
              </span>
            </p>
          </div>

          <div>
            <p className="eyebrow">Previous Consumption</p>
            <p className="num mt-1.5 text-[24px] font-semibold tracking-[-0.02em] text-foreground">
              {previousConsumption.toLocaleString()}{" "}
              <span className="text-[13px] font-medium text-subtle-foreground">
                kWh
              </span>
            </p>
          </div>

          <div>
            <p className="eyebrow">Consumption Change</p>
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
              {consumptionChange.toFixed(1)}%
            </p>
          </div>
        </div>
      </ChartCard>

      {/* Zone Records Tabs: Meters & Users (§3.8) */}
      <Tabs defaultValue="meters" className="space-y-4">
        <TabsList>
          <TabsTrigger value="meters">
            Meters ({tableTotals.meters})
          </TabsTrigger>
          <TabsTrigger value="users">
            Users ({tableTotals.users})
          </TabsTrigger>
          <TabsTrigger value="alerts">
            Alerts ({tableTotals.alerts})
          </TabsTrigger>
        </TabsList>

        <TabsContent value="meters">
          <ChartCard
            title="Zone Meters"
            description={`${tableTotals.meters} meters registered in ${selectedZone.zoneName}`}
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
                  title="No meters found"
                  description="No smart meters are currently registered in this zone."
                />
              }
            />
          </ChartCard>
        </TabsContent>

        <TabsContent value="users">
          <ChartCard
            title="Zone Users"
            description={`${tableTotals.users} users assigned to ${selectedZone.zoneName}`}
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
                  title="No users found"
                  description="No users are currently assigned to this zone."
                />
              }
            />
          </ChartCard>
        </TabsContent>

        <TabsContent value="alerts">
          <ChartCard
            title="Zone Alerts"
            description="Alerts and events associated with this distribution zone"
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
                  title="No alerts found"
                  description="No alerts or events have been recorded for this zone."
                />
              }
            />
          </ChartCard>
        </TabsContent>
      </Tabs>
    </div>
  );
}
