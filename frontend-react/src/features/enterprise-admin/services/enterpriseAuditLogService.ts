import type { AuditLog, Zone } from "../types/EnterpriseAuditLogs";
import { getAuditLogs, getZones } from "./enterpriseAdminService";

export async function getEnterpriseAuditLogsData() {
  const [auditLogs, zones] = await Promise.all([
    getAuditLogs<AuditLog>(),
    getZones<Zone>(),
  ]);

  return { auditLogs, zones };
}
