import type {
  ConsumptionSeries,
  Meter,
  User,
  Zone,
} from "../types/EnterpriseMeters";
import {
  getConsumptionSeries,
  getMeters,
  getUsers,
  getZones,
} from "./enterpriseAdminService";

export async function getEnterpriseMetersData() {
  const [meters, zones, users, consumption] = await Promise.all([
    getMeters<Meter>(),
    getZones<Zone>(),
    getUsers<User>(),
    getConsumptionSeries<ConsumptionSeries>(),
  ]);

  return { meters, zones, users, consumption };
}
