import { useEffect, useMemo, useState } from "react";
import { useNavigate, useParams } from "react-router-dom";
import {
  ArrowLeft,
  Building2,
  Users,
  Gauge,
  Zap,
  MapPin,
  AlertTriangle,
  Activity,
} from "lucide-react";

import {
  PageHeader,
  StatCard,
  ChartCard,
  DataTable,
  StatusBadge,
} from "../../../shared/components";

import { Button } from "../../../shared/components/ui/button";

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

  if (loading) {
    return (
      <div className="space-y-4">
        <div className="h-8 w-48 animate-pulse rounded bg-muted" />
        <div className="grid gap-4 sm:grid-cols-2 xl:grid-cols-4">
          {[1, 2, 3, 4].map((item) => (
            <div
              key={item}
              className="h-32 animate-pulse rounded-xl bg-muted"
            />
          ))}
        </div>
      </div>
    );
  }

  if (error) {
    return (
      <div className="space-y-4">
        <Button variant="outline" onClick={() => navigate(-1)}>
          <ArrowLeft className="mr-2 size-4" />
          Back to Zones
        </Button>

        <div className="rounded-lg border border-destructive/30 bg-destructive-soft p-4 text-sm text-destructive">
          {error}
        </div>
      </div>
    );
  }

  if (!selectedZone) {
    return (
      <div className="space-y-4">
        <Button variant="outline" onClick={() => navigate("/enterprise/zones")}>
          <ArrowLeft className="mr-2 size-4" />
          Back to Zones
        </Button>

        <div className="rounded-lg border border-border p-8 text-center">
          <h2 className="text-lg font-semibold">Zone Not Found</h2>
          <p className="mt-2 text-sm text-muted-foreground">
            The requested zone could not be found.
          </p>
        </div>
      </div>
    );
  }

  return (
    <div className="space-y-6">
      {/* Back Button */}
      <Button
        variant="outline"
        onClick={() => navigate("/enterprise/zones")}
      >
        <ArrowLeft className="mr-2 size-4" />
        Back to Zones
      </Button>

      {/* Header */}
      <PageHeader
        title={selectedZone.zoneName}
        subtitle={`${selectedZone.location} • Zone ID: ${selectedZone.zoneId}`}
        description={selectedZone.description}
        actions={<StatusBadge status={selectedZone.status} />}
      />

      {/* Zone Information */}
      <div className="grid gap-4 md:grid-cols-2">
        <div className="rounded-xl border border-border bg-card p-5">
          <div className="mb-4 flex items-center gap-2">
            <Building2 className="size-5 text-primary" />
            <h3 className="font-semibold">Zone Information</h3>
          </div>

          <div className="space-y-3 text-sm">
            <div className="flex justify-between gap-4">
              <span className="text-muted-foreground">Zone Name</span>
              <span className="font-medium">{selectedZone.zoneName}</span>
            </div>

            <div className="flex justify-between gap-4">
              <span className="text-muted-foreground">Location</span>
              <span className="font-medium">{selectedZone.location}</span>
            </div>

            <div className="flex justify-between gap-4">
              <span className="text-muted-foreground">PIN Code</span>
              <span className="font-medium">
                {selectedZone.pincode ?? "—"}
              </span>
            </div>

            <div className="flex justify-between gap-4">
              <span className="text-muted-foreground">Status</span>
              <StatusBadge status={selectedZone.status} />
            </div>
          </div>
        </div>

        <div className="rounded-xl border border-border bg-card p-5">
          <div className="mb-4 flex items-center gap-2">
            <Users className="size-5 text-primary" />
            <h3 className="font-semibold">Zone Administrator</h3>
          </div>

          {zoneAdmin ? (
            <div className="space-y-3 text-sm">
              <div className="flex justify-between gap-4">
                <span className="text-muted-foreground">Name</span>
                <span className="font-medium">{zoneAdmin.fullName}</span>
              </div>

              <div className="flex justify-between gap-4">
                <span className="text-muted-foreground">Email</span>
                <span className="font-medium">{zoneAdmin.email ?? "—"}</span>
              </div>

              <div className="flex justify-between gap-4">
                <span className="text-muted-foreground">Phone</span>
                <span className="font-medium">{zoneAdmin.phone ?? "—"}</span>
              </div>

              <div className="flex justify-between gap-4">
                <span className="text-muted-foreground">Account Status</span>
                <StatusBadge status={zoneAdmin.status} />
              </div>
            </div>
          ) : (
            <p className="text-sm text-muted-foreground">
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
            <p className="text-sm text-muted-foreground">Current Consumption</p>
            <p className="mt-1 text-2xl font-semibold num">
              {currentConsumption.toLocaleString()} kWh
            </p>
          </div>

          <div>
            <p className="text-sm text-muted-foreground">Previous Consumption</p>
            <p className="mt-1 text-2xl font-semibold num">
              {previousConsumption.toLocaleString()} kWh
            </p>
          </div>

          <div>
            <p className="text-sm text-muted-foreground">Consumption Change</p>
            <p
              className={`mt-1 text-2xl font-semibold num ${
                consumptionChange > 0
                  ? "text-destructive"
                  : consumptionChange < 0
                    ? "text-success"
                    : ""
              }`}
            >
              {consumptionChange > 0 ? "+" : ""}
              {consumptionChange.toFixed(1)}%
            </p>
          </div>
        </div>
      </ChartCard>

      {/* Meters */}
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
            <div className="py-8 text-center text-sm text-muted-foreground">
              No meters found for this zone.
            </div>
          }
        />
      </ChartCard>

      {/* Alerts */}
      <ChartCard
        title="Zone Alerts"
        description="Alerts and events associated with this distribution zone"
      >
        <DataTable
          columns={alertColumns}
          rows={alertRows}
          getRowKey={(row) => `${row.title}-${row.meterNumber}-${row.createdAt}`}
          pageSize={5}
          showPagination
          empty={
            <div className="py-8 text-center text-sm text-muted-foreground">
              No alerts found for this zone.
            </div>
          }
        />
      </ChartCard>
    </div>
  );
}