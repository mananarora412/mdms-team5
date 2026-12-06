import { apiClient } from "../../../services/http";
import { isApiError } from "../../../shared/types/api";
import type { ZoneSettings } from "../types/zone";

interface ZoneSettingDetailDto {
  settingId: number;
  zoneId: number;
  zoneName: string;
  zoneStatus: string;
  highConsumptionThreshold: number | null;
  lowConsumptionThreshold: number | null;
  abnormalReadingFrequency: number | null;
  inactiveMeterDuration: number | null;
  emailNotifications: boolean | null;
  smsNotifications: boolean | null;
}

interface ZoneSettingDto {
  settingId: number;
  zoneId: number;
  highConsumptionThreshold: number | null;
  lowConsumptionThreshold: number | null;
  abnormalReadingFrequency: number | null;
  inactiveMeterDuration: number | null;
  emailNotifications: boolean | null;
  smsNotifications: boolean | null;
  updatedAt?: string | null;
}

export interface ZoneSettingsUpdatePayload {
  highConsumptionThreshold: number;
  lowConsumptionThreshold: number;
  abnormalReadingFrequency: number;
  inactiveMeterDuration: number;
  emailNotifications: boolean;
  smsNotifications: boolean;
}

/** Loads the authenticated Zone Admin's own settings; the API enforces zone scope. */
export async function getZoneSettings(zoneId: number): Promise<ZoneSettings | null> {
  try {
    const { data } = await apiClient.get<ZoneSettingDetailDto>(
      `/api/zonesettings/zone/${zoneId}/details`,
    );
    return {
      id: String(data.settingId),
      settingId: data.settingId,
      zoneId: data.zoneId,
      highConsumptionThreshold: data.highConsumptionThreshold ?? 0,
      lowConsumptionThreshold: data.lowConsumptionThreshold ?? 0,
      abnormalReadingFrequency: data.abnormalReadingFrequency ?? 0,
      inactiveMeterDuration: data.inactiveMeterDuration ?? 0,
      emailNotifications: data.emailNotifications ?? false,
      smsNotifications: data.smsNotifications ?? false,
    };
  } catch (error) {
    if (isApiError(error) && error.status === 404) return null;
    throw error;
  }
}

/** Saves alert thresholds and notification defaults for the assigned zone. */
export async function updateZoneSettings(
  zoneId: number,
  payload: ZoneSettingsUpdatePayload,
): Promise<ZoneSettings> {
  const { data } = await apiClient.put<ZoneSettingDto>(
    `/api/zonesettings/zone/${zoneId}`,
    payload,
  );
  return {
    id: String(data.settingId),
    settingId: data.settingId,
    zoneId: data.zoneId,
    highConsumptionThreshold: data.highConsumptionThreshold ?? payload.highConsumptionThreshold,
    lowConsumptionThreshold: data.lowConsumptionThreshold ?? payload.lowConsumptionThreshold,
    abnormalReadingFrequency: data.abnormalReadingFrequency ?? payload.abnormalReadingFrequency,
    inactiveMeterDuration: data.inactiveMeterDuration ?? payload.inactiveMeterDuration,
    emailNotifications: data.emailNotifications ?? payload.emailNotifications,
    smsNotifications: data.smsNotifications ?? payload.smsNotifications,
    updatedAt: data.updatedAt ?? undefined,
  };
}
