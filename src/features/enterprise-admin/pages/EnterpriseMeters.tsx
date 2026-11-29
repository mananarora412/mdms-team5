import { useEffect, useMemo, useState } from "react";
import { Gauge, Zap, AlertTriangle, MapPin } from "lucide-react";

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
  lastSynced?: string;
}

interface Zone {
  id: string;
  zoneId: number;
  zoneName: string;
  location: string;
}

interface User {
  id: string;
  userId: number;
  fullName: string;
  zoneId?: number;
  role: string;
}

interface MeterRow {
  id: string;
  meterNumber: string;
  zoneName: string;
  consumerName: string;
  address: string;
  tariffCategory: string;
  installedDate: string;
  lastReading: number;
  status: string;
}

export default function EnterpriseMeters() {
  const [meters, setMeters] = useState<Meter[]>([]);
  const [zones, setZones] = useState<Zone[]>([]);
  const [users, setUsers] = useState<User[]>([]);

  const [loading, setLoading] = useState(true);
  const [error, setError] = useState<string | null>(null);

  const [search, setSearch] = useState("");
  const [zoneFilter, setZoneFilter] = useState("All");
  const [statusFilter, setStatusFilter] = useState("All");
  const [tariffFilter, setTariffFilter] = useState("All");

  useEffect(() => {
    const fetchData = async () => {
      try {
        setLoading(true);
        setError(null);

        const [metersResponse, zonesResponse, usersResponse] =
          await Promise.all([
            enterpriseAdminService.getMeters(),
            enterpriseAdminService.getZones(),
            enterpriseAdminService.getUsers(),
          ]);

        setMeters(metersResponse.data);
        setZones(zonesResponse.data);
        setUsers(usersResponse.data);
      } catch (err) {
        console.error("Failed to fetch enterprise meter data:", err);
        setError(
          "Unable to load meter information. Please check the API server.",
        );
      } finally {
        setLoading(false);
      }
    };

    fetchData();
  }, []);

  const meterRows: MeterRow[] = useMemo(() => {
    return meters.map((meter) => {
      const zone = zones.find((z) => z.zoneId === meter.zoneId);

      const consumer = users.find(
        (user) =>
          user.userId === meter.ownerUserId ||
          Number(user.id) === meter.ownerUserId,
      );

      return {
        id: meter.id,
        meterNumber: meter.meterNumber,
        zoneName: zone?.zoneName ?? "Unknown Zone",
        consumerName: consumer?.fullName ?? "Unknown Consumer",
        address: meter.address,
        tariffCategory: meter.tariffCategory ?? "Unknown",
        installedDate: meter.installedDate ?? "—",
        lastReading: meter.lastReading ?? 0,
        status: meter.status,
      };
    });
  }, [meters, zones, users]);

  const filteredMeters = useMemo(() => {
    return meterRows.filter((meter) => {
      const searchText = search.toLowerCase();

      const matchesSearch =
        meter.meterNumber.toLowerCase().includes(searchText) ||
        meter.consumerName.toLowerCase().includes(searchText) ||
        meter.address.toLowerCase().includes(searchText) ||
        meter.zoneName.toLowerCase().includes(searchText);

      const matchesZone = zoneFilter === "All" || meter.zoneName === zoneFilter;

      const matchesStatus =
        statusFilter === "All" || meter.status === statusFilter;

      const matchesTariff =
        tariffFilter === "All" || meter.tariffCategory === tariffFilter;

      return matchesSearch && matchesZone && matchesStatus && matchesTariff;
    });
  }, [meterRows, search, zoneFilter, statusFilter, tariffFilter]);

  const activeMeters = meters.filter(
    (meter) => meter.status === "Active",
  ).length;

  const inactiveMeters = meters.filter(
    (meter) => meter.status !== "Active",
  ).length;

  const tariffCategories = useMemo(() => {
    return Array.from(
      new Set(meters.map((meter) => meter.tariffCategory).filter(Boolean)),
    );
  }, [meters]);

  const columns = [
    {
      key: "meterNumber",
      header: "Meter Number",
      sortable: true,
      sortValue: (row: MeterRow) => row.meterNumber,
      cell: (row: MeterRow) => (
        <span className="font-medium">{row.meterNumber}</span>
      ),
    },
    {
      key: "consumerName",
      header: "Consumer",
      sortable: true,
      sortValue: (row: MeterRow) => row.consumerName,
      cell: (row: MeterRow) => row.consumerName,
    },
    {
      key: "zoneName",
      header: "Zone",
      sortable: true,
      sortValue: (row: MeterRow) => row.zoneName,
      cell: (row: MeterRow) => (
        <div className="flex items-center gap-1.5">
          <MapPin className="size-3.5 text-muted-foreground" />
          {row.zoneName}
        </div>
      ),
    },
    {
      key: "address",
      header: "Address",
      cell: (row: MeterRow) => row.address,
    },
    {
      key: "tariffCategory",
      header: "Tariff",
      sortable: true,
      sortValue: (row: MeterRow) => row.tariffCategory,
      cell: (row: MeterRow) => row.tariffCategory,
    },
    {
      key: "lastReading",
      header: "Last Reading",
      align: "right" as const,
      sortable: true,
      sortValue: (row: MeterRow) => row.lastReading,
      cell: (row: MeterRow) => (
        <span className="num">{row.lastReading.toLocaleString()} kWh</span>
      ),
    },
    {
      key: "installedDate",
      header: "Installed",
      sortable: true,
      sortValue: (row: MeterRow) => row.installedDate,
      cell: (row: MeterRow) => row.installedDate,
    },
    {
      key: "status",
      header: "Status",
      cell: (row: MeterRow) => <StatusBadge status={row.status} />,
    },
  ];

  return (
    <div className="space-y-6">
      <PageHeader
        title="Meter Management"
        subtitle="Monitor and manage smart meters across all distribution zones."
      />

      {error && (
        <div className="rounded-lg border border-destructive/30 bg-destructive-soft p-4 text-sm text-destructive">
          {error}
        </div>
      )}

      {/* Summary Cards */}
      <div className="grid gap-4 sm:grid-cols-2 xl:grid-cols-3">
        <StatCard
          label="Total Meters"
          value={meters.length}
          icon={Gauge}
          caption="Across all distribution zones"
        />

        <StatCard
          label="Active Meters"
          value={activeMeters}
          icon={Zap}
          caption="Operational meters"
        />

        <StatCard
          label="Inactive Meters"
          value={inactiveMeters}
          icon={AlertTriangle}
          caption="Meters requiring attention"
        />
      </div>

      {/* Meter Table */}
      <DataTable
        columns={columns}
        rows={filteredMeters}
        getRowKey={(row) => row.id}
        loading={loading}
        pageSize={10}
        showPagination
        searchValue={search}
        onSearchChange={setSearch}
        searchPlaceholder="Search meter, consumer, address..."
        filters={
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

            <Select value={tariffFilter} onValueChange={setTariffFilter}>
              <SelectTrigger className="w-[145px]" aria-label="Filter by tariff">
                <SelectValue placeholder="All Tariffs" />
              </SelectTrigger>
              <SelectContent>
                <SelectItem value="All">All Tariffs</SelectItem>
                {tariffCategories.map((tariff) => (
                  <SelectItem key={tariff} value={tariff!}>
                    {tariff}
                  </SelectItem>
                ))}
              </SelectContent>
            </Select>
          </div>
        }
        empty={
          <EmptyState
            icon={Gauge}
            title="No meters found"
            description="No smart meters match your current search or filter criteria."
          />
        }
      />
    </div>
  );
}
