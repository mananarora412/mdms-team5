import { useEffect, useMemo, useState } from "react";
import { useNavigate, useParams } from "react-router-dom";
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
  phone?: string;
  role: string;
  status: string;
}

interface Meter {
  id: string;
  meterId: number;
  ownerUserId: number;
  zoneId: number;
  meterNumber: string;
  address: string;
  status: string;
  installedDate?: string;
  tariffCategory?: string;
  lastReading?: number;
}

interface Alert {
  id: string;
  zoneId: number;
  meterId?: number;
  meterNumber?: string;
  title: string;
  description?: string;
  severity: string;
  status: string;
  createdAt?: string;
}

interface ConsumptionSeries {
  id: string;
  zoneId?: number;
  scope?: string;
  scopeId?: number;
  currentKwh?: number;
  previousKwh?: number;
  label?: string;
  timeRange?: string;
}

interface MeterRow {
  meterNumber: string;
  ownerName: string;
  address: string;
  tariffCategory: string;
  lastReading: number;
  status: string;
}

interface AlertRow {
  title: string;
  meterNumber: string;
  description: string;
  severity: string;
  status: string;
  createdAt: string;
}

export default function EnterpriseZoneDetails() {
  const navigate = useNavigate();
  const { zoneId } = useParams();

  const [zones, setZones] = useState<Zone[]>([]);
  const [users, setUsers] = useState<User[]>([]);
  const [meters, setMeters] = useState<Meter[]>([]);
  const [alerts, setAlerts] = useState<Alert[]>([]);
  const [consumptionSeries, setConsumptionSeries] = useState<
    ConsumptionSeries[]
  >([]);

  const [loading, setLoading] = useState(true);
  const [error, setError] = useState<string | null>(null);

  useEffect(() => {
    const fetchData = async () => {
      try {
        setLoading(true);
        setError(null);

        const [
          zonesResponse,
          usersResponse,
          metersResponse,
          alertsResponse,
          consumptionResponse,
        ] = await Promise.all([
          enterpriseAdminService.getZones(),
          enterpriseAdminService.getUsers(),
          enterpriseAdminService.getMeters(),
          enterpriseAdminService.getAlerts(),
          enterpriseAdminService.getConsumptionSeries(),
        ]);

        setZones(zonesResponse.data);
        setUsers(usersResponse.data);
        setMeters(metersResponse.data);
        setAlerts(alertsResponse.data);
        setConsumptionSeries(consumptionResponse.data);
      } catch (err) {
        console.error("Failed to fetch zone details:", err);
        setError("Unable to load zone details. Please check the API server.");
      } finally {
        setLoading(false);
      }
    };

    fetchData();
  }, []);

  const selectedZone = useMemo(() => {
    return zones.find((zone) => zone.zoneId === Number(zoneId));
  }, [zones, zoneId]);

  const zoneUsers = useMemo(() => {
    if (!selectedZone) return [];

    return users.filter((user) => user.zoneId === selectedZone.zoneId);
  }, [users, selectedZone]);

  const zoneMeters = useMemo(() => {
    if (!selectedZone) return [];

    return meters.filter((meter) => meter.zoneId === selectedZone.zoneId);
  }, [meters, selectedZone]);

  const zoneAlerts = useMemo(() => {
    if (!selectedZone) return [];

    return alerts.filter((alert) => alert.zoneId === selectedZone.zoneId);
  }, [alerts, selectedZone]);

  const zoneAdmin = useMemo(() => {
    if (!selectedZone) return undefined;

    return zoneUsers.find(
      (user) =>
        user.role === "ZoneAdmin" &&
        (user.userId === selectedZone.adminUserId ||
          Number(user.id) === selectedZone.adminUserId),
    );
  }, [zoneUsers, selectedZone]);

  const consumers = useMemo(() => {
    return zoneUsers.filter(
      (user) => user.role === "Consumer" || user.role === "EndUser",
    );
  }, [zoneUsers]);

  const activeMeters = zoneMeters.filter(
    (meter) => meter.status === "Active",
  ).length;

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
      const owner = users.find(
        (user) =>
          user.userId === meter.ownerUserId ||
          Number(user.id) === meter.ownerUserId,
      );

      return {
        meterNumber: meter.meterNumber,
        ownerName: owner?.fullName ?? "Unknown Consumer",
        address: meter.address,
        tariffCategory: meter.tariffCategory ?? "—",
        lastReading: meter.lastReading ?? 0,
        status: meter.status,
      };
    });
  }, [zoneMeters, users]);

  const alertRows: AlertRow[] = useMemo(() => {
    return zoneAlerts.map((alert) => ({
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
      cell: (row: AlertRow) => <StatusBadge status={row.severity} />,
    },
    {
      key: "status",
      header: "Status",
      cell: (row: AlertRow) => <StatusBadge status={row.status} />,
    },
    {
      key: "createdAt",
      header: "Date",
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
          value={zoneMeters.length}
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
          value={consumers.length}
          icon={Users}
          caption="Registered consumer accounts"
        />

        <StatCard
          label="Zone Alerts"
          value={zoneAlerts.length}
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
            Meters ({zoneMeters.length})
          </TabsTrigger>
          <TabsTrigger value="users">
            Users ({zoneUsers.length})
          </TabsTrigger>
          <TabsTrigger value="alerts">
            Alerts ({zoneAlerts.length})
          </TabsTrigger>
        </TabsList>

        <TabsContent value="meters">
          <ChartCard
            title="Zone Meters"
            description={`${zoneMeters.length} meters registered in ${selectedZone.zoneName}`}
          >
            <DataTable
              columns={meterColumns}
              rows={meterRows}
              getRowKey={(row) => row.meterNumber}
              pageSize={8}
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
            description={`${zoneUsers.length} users assigned to ${selectedZone.zoneName}`}
          >
            <DataTable
              columns={userColumns}
              rows={zoneUsers}
              getRowKey={(row) => row.id}
              pageSize={8}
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
              getRowKey={(row) =>
                `${row.title}-${row.meterNumber}-${row.createdAt}`
              }
              pageSize={5}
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