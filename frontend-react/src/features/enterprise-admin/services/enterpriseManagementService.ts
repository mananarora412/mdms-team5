import { apiClient } from "../../../services/http";

export interface ZoneMutationResponse {
  zone: { zoneId: number; zoneName: string; status: string };
  adminEmailDeliveryStatus?: string | null;
  adminEmailDeliveryMessage?: string | null;
  affectedMeterCount: number;
}

export interface ZoneDeactivationImpact {
  zoneId: number;
  zoneName: string;
  currentStatus: string;
  totalMeters: number;
  activeMeters: number;
  pendingMeters: number;
  deactivatedMeters: number;
  activeConsumers: number;
}

export interface ZoneWriteRequest {
  zoneName: string;
  location?: string;
  pincode?: string;
  description?: string;
  latitude?: number;
  longitude?: number;
  adminUserId?: number;
  newAdmin?: { fullName: string; email: string; phone?: string; clientApp: "react" };
}

export interface UserMutationResponse {
  user: { userId: number; fullName: string; role: string; status: string };
  affectedMeterCount: number;
  emailDeliveryStatus?: string | null;
  emailDeliveryMessage?: string | null;
}

export interface MeterMutationResponse {
  meter: { meterId: number; meterNumber: string; status: string };
}

export const createZone = (body: ZoneWriteRequest) =>
  apiClient.post<ZoneMutationResponse>("/api/zones", body);
export const updateZone = (id: number, body: ZoneWriteRequest) =>
  apiClient.put<ZoneMutationResponse>(`/api/zones/${id}`, body);
export const getZoneDeactivationImpact = (id: number) =>
  apiClient.get<ZoneDeactivationImpact>(`/api/zones/${id}/deactivation-impact`);
export const updateZoneStatus = (id: number, status: "Active" | "Deactivated", reason?: string) =>
  apiClient.patch<ZoneMutationResponse>(`/api/zones/${id}/status`, { status, reason });

export const updateUser = (id: number, body: { fullName: string; phone?: string; role?: string; zoneId?: number }) =>
  apiClient.put<UserMutationResponse>(`/api/users/${id}`, body);
export const updateUserStatus = (id: number, status: "Active" | "Deactivated", reason?: string) =>
  apiClient.patch<UserMutationResponse>(`/api/users/${id}/status`, { status, reason });

export const updateMeter = (id: number, body: {
  meterNumber: string; ownerUserId: number; zoneId: number; address?: string;
  installedDate?: string; tariffCategory?: string; lastReading?: number;
}) => apiClient.put<MeterMutationResponse>(`/api/meters/${id}`, body);
export const updateMeterStatus = (id: number, status: "Active" | "Deactivated", reason?: string) =>
  apiClient.patch<MeterMutationResponse>(`/api/meters/${id}/status`, { status, reason });

export const getZoneConsumers = (zoneId: number) =>
  apiClient.get<{ items: Array<{ userId: number; fullName: string; status: string }> }>("/api/users/paged", {
    params: { zoneId, role: "Consumer", status: "Active", page: 1, pageSize: 100, sortBy: "fullName", sortDir: "asc" },
  });
