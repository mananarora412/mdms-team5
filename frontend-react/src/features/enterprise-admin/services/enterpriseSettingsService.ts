import { apiClient } from "../../../services/http";
import type { PagedResult } from "../../../shared/types/api";
import type { EnterpriseSettingsData } from "../types/EnterpriseSettings";

interface EnterpriseSettingDto {
  settingId: number;
  dataRetentionPeriod: number | null;
  autoLogoutTimer: number | null;
  auditLogRetention: number | null;
  timeZone: string | null;
  defaultLanguage: string | null;
  currency: string | null;
  emailNotifications: boolean | null;
  smsnotifications: boolean | null;
}

/** Reads enterprise configuration through the authenticated Enterprise Admin API. */
export async function getEnterpriseSettings(): Promise<EnterpriseSettingsData | null> {
  const { data } = await apiClient.get<PagedResult<EnterpriseSettingDto>>(
    "/api/enterprisesettings/paged",
    { params: { page: 1, pageSize: 1 } },
  );
  const setting = data.items[0];
  if (!setting) return null;

  return {
    id: String(setting.settingId),
    settingId: setting.settingId,
    dataRetentionPeriod: setting.dataRetentionPeriod ?? 365,
    autoLogoutTimer: setting.autoLogoutTimer ?? 15,
    auditLogRetention: setting.auditLogRetention ?? 180,
    timeZone: setting.timeZone ?? "Asia/Kolkata",
    defaultLanguage: setting.defaultLanguage ?? "English",
    currency: setting.currency ?? "INR",
    emailNotifications: setting.emailNotifications ?? false,
    smsNotifications: setting.smsnotifications ?? false,
    updatedAt: "",
  };
}
