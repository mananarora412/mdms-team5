export interface EnterpriseSettingsData {
  id: string;
  settingId: number;
  dataRetentionPeriod: number;
  autoLogoutTimer: number;
  auditLogRetention: number;
  timeZone: string;
  defaultLanguage: string;
  currency: string;
  emailNotifications: boolean;
  smsNotifications: boolean;
  tariffMode: "Slab" | "Fixed";
  fixedTariffRate: number;
  dateFormat: string;
  lastRetentionRunAtUtc: string | null;
  lastRetentionSummary: string | null;
  updatedAt: string;
}

export type NumericSettingField =
  | "dataRetentionPeriod"
  | "autoLogoutTimer"
  | "auditLogRetention";

export type SettingsErrors = Partial<Record<NumericSettingField, string>>;
