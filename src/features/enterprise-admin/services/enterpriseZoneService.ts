import type { Meter, User, Zone } from "../types/EnterpriseZones";
import type {
  Alert as ZoneDetailAlert,
  ConsumptionSeries as ZoneDetailConsumptionSeries,
  Meter as ZoneDetailMeter,
  User as ZoneDetailUser,
  Zone as ZoneDetailZone,
} from "../types/EnterpriseZoneDetails";
import {
  getAlerts,
  getConsumptionSeries,
  getMeters,
  getUsers,
  getZones,
} from "./enterpriseAdminService";

export async function getZoneManagementData() {
  const [zones, users, meters] = await Promise.all([
    getZones<Zone>(),
    getUsers<User>(),
    getMeters<Meter>(),
  ]);

  return { zones, users, meters };
}

export async function getEnterpriseZoneDetailsData() {
  const [zones, users, meters, alerts, consumptionSeries] = await Promise.all([
    getZones<ZoneDetailZone>(),
    getUsers<ZoneDetailUser>(),
    getMeters<ZoneDetailMeter>(),
    getAlerts<ZoneDetailAlert>(),
    getConsumptionSeries<ZoneDetailConsumptionSeries>(),
  ]);

  return { zones, users, meters, alerts, consumptionSeries };
}
