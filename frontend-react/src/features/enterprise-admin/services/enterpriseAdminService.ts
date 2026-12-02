import API from "../../../services/http";

export async function getZones<T = unknown>() {
  const { data } = await API.get<T[]>("/zones");
  return data;
}

export async function getUsers<T = unknown>() {
  const { data } = await API.get<T[]>("/users");
  return data;
}

export async function getMeters<T = unknown>() {
  const { data } = await API.get<T[]>("/meters");
  return data;
}

export async function getAlerts<T = unknown>() {
  const { data } = await API.get<T[]>("/alerts");
  return data;
}

export async function getAuditLogs<T = unknown>() {
  const { data } = await API.get<T[]>("/auditLogs");
  return data;
}

export async function getConsumptionSeries<T = unknown>(
  params?: Record<string, string>,
) {
  const { data } = await API.get<T[]>("/consumptionSeries", { params });
  return data;
}

export async function getBills<T = unknown>() {
  const { data } = await API.get<T[]>("/bills");
  return data;
}
