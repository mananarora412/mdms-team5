import { apiClient } from "../../../services/http";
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
  smsnotifications?: boolean | null;
  smsNotifications?: boolean | null;
  tariffMode?: "Slab" | "Fixed";
  fixedTariffRate?: number;
  dateFormat?: string;
  lastRetentionRunAtUtc?: string | null;
  lastRetentionSummary?: string | null;
}

export interface RetentionRunResult {
  dryRun: boolean;
  readingsAffected: number;
  auditLogsAffected: number;
  readingsPreservedForBilling: number;
  executedAtUtc: string;
  summary: string;
  dataRetentionCutoffUtc: string | null;
  auditLogRetentionCutoffUtc: string | null;
  dataRetentionDays: number | null;
  auditLogRetentionDays: number | null;
  actorUserId: number | null;
}

export interface UpdateEnterpriseSettingsRequest {
  dataRetentionPeriod: number;
  autoLogoutTimer: number;
  auditLogRetention: number;
  timeZone: string;
  defaultLanguage: string;
  currency: string;
  emailNotifications: boolean;
  smsNotifications: boolean;
  tariffMode?: "Slab" | "Fixed";
  fixedTariffRate?: number;
  dateFormat?: string;
}

function toSettings(setting: EnterpriseSettingDto): EnterpriseSettingsData {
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
    smsNotifications: setting.smsNotifications ?? setting.smsnotifications ?? false,
    updatedAt: "",
    tariffMode: setting.tariffMode ?? "Slab",
    fixedTariffRate: setting.fixedTariffRate ?? 5,
    dateFormat: setting.dateFormat ?? "dd/MM/yyyy",
    lastRetentionRunAtUtc: setting.lastRetentionRunAtUtc ?? null,
    lastRetentionSummary: setting.lastRetentionSummary ?? null,
  };
}

/** Loads the single organization-wide settings record for the authenticated Enterprise Admin. */
export async function getEnterpriseSettings(): Promise<EnterpriseSettingsData> {
  const { data } = await apiClient.get<EnterpriseSettingDto>("/api/enterprisesettings/current");
  return toSettings(data);
}

/** Persists organization-wide settings through the Enterprise Admin-only endpoint. */
export async function updateEnterpriseSettings(
  request: UpdateEnterpriseSettingsRequest,
): Promise<EnterpriseSettingsData> {
  const { data } = await apiClient.put<EnterpriseSettingDto>("/api/enterprisesettings", request);
  return toSettings(data);
}

export async function updateEnterpriseTariff(request: { tariffMode: "Slab" | "Fixed"; fixedTariffRate: number }): Promise<EnterpriseSettingsData> {
  const { data } = await apiClient.put<EnterpriseSettingDto>("/api/enterprisesettings", request);
  return toSettings(data);
}

/** Previews eligible retention records or executes the explicitly requested cleanup. */
export async function runEnterpriseRetention(dryRun: boolean): Promise<RetentionRunResult> {
  const { data } = await apiClient.post<RetentionRunResult>("/api/enterprisesettings/retention/run", { dryRun });
  return data;
}
