import type { Alert, Zone } from "../types/EnterpriseAlerts";
import { getAlerts, getZones } from "./enterpriseAdminService";

export async function getEnterpriseAlertsData() {
  const [alerts, zones] = await Promise.all([
    getAlerts<Alert>(),
    getZones<Zone>(),
  ]);

  return { alerts, zones };
}
