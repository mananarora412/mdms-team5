import API from "../../../services/http";

export const enterpriseAdminService = {
  getZones: () => API.get("/zones"),
  getUsers: () => API.get("/users"),
  getMeters: () => API.get("/meters"),
  getAlerts: () => API.get("/alerts"),
  getAuditLogs: () => API.get("/auditLogs"),
  getConsumptionSeries: () => API.get("/consumptionSeries"),
  getBills: () => API.get("/bills"),
  getEnterpriseSettings: () => API.get("/enterpriseSettings"),

  updateEnterpriseSettings: (id: string, data: Record<string, unknown>) =>
    API.patch(`/enterpriseSettings/${id}`, data),

  getZoneManagementData: () =>
    Promise.all([
      API.get("/zones"),
      API.get("/users"),
      API.get("/meters"),
    ]),
};