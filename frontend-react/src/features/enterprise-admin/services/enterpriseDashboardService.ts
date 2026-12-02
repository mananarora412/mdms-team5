import type {
  Alert,
  ConsumptionSeries,
  Meter,
  Zone,
} from "../types/EnterpriseDashboard";
import {
  getAlerts,
  getConsumptionSeries,
  getMeters,
  getZones,
} from "./enterpriseAdminService";

export async function getEnterpriseDashboardData() {
  const [zones, meters, alerts, consumption] = await Promise.all([
    getZones<Zone>(),
    getMeters<Meter>(),
    getAlerts<Alert>(),
    getConsumptionSeries<ConsumptionSeries>({
      scope: "zone",
      timeRange: "Month",
    }),
  ]);

  return { zones, meters, alerts, consumption };
}
