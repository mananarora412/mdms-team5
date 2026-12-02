import type {
  Consumption,
  Meter,
  User,
  Zone,
} from "../types/EnterpriseReports";
import {
  getConsumptionSeries,
  getMeters,
  getUsers,
  getZones,
} from "./enterpriseAdminService";

export async function getEnterpriseReportsData() {
  const [zones, meters, users, consumption] = await Promise.all([
    getZones<Zone>(),
    getMeters<Meter>(),
    getUsers<User>(),
    getConsumptionSeries<Consumption>(),
  ]);

  return { zones, meters, users, consumption };
}
