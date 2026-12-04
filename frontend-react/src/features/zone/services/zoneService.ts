import { apiClient } from "../../../services/http";
import type { Zone, ZoneUser } from "../types/zone";

export async function getZoneById(zoneId: number): Promise<Zone> {
  const response = await apiClient.get<Zone>(`/api/zones/${zoneId}`);
  return { ...response.data, pincode: response.data.pincode ?? "" };
}

export async function getZoneAdmin(zoneId: number): Promise<ZoneUser> {
  const response = await apiClient.get<{
    items: Array<{
      userId: number;
      fullName: string;
      email: string;
      phone: string | null;
      role: string;
      status: string;
      zoneId: number | null;
      createdAt: string | null;
    }>;
  }>("/api/users/paged", {
    params: { role: "ZoneAdmin", zoneId, page: 1, pageSize: 1 },
  });
  const admin = response.data.items[0];
  if (!admin) {
    throw new Error(`Zone Admin for zoneId=${zoneId} was not found.`);
  }
  return {
    userId: admin.userId,
    fullName: admin.fullName,
    email: admin.email,
    phone: admin.phone ?? "",
    role: "ZoneAdmin",
    status: admin.status,
    zoneId: admin.zoneId,
    createdAt: admin.createdAt ?? "",
  };
}
