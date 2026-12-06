export interface CsvRowError {
  rowNumber: number;
  field: string;
  message: string;
}

export interface Zone {
  zoneId: number;
  zoneName: string;
  location: string;
  pincode: string;
  description: string;
  status: string;
  createdAt: string;
  adminUserId: number | null;
}

export type ZoneUserRole = "ZoneAdmin" | "Consumer" | "EnterpriseAdmin";

export interface ZoneUser {
  userId: number;
  zoneId: number | null;
  fullName: string;
  email: string;
  phone: string;
  role: ZoneUserRole;
  status: string;
  createdAt: string;
}

export interface ZoneMeter {
  meterId: number;
  ownerUserId: number;
  zoneId: number;
  meterNumber: string;
  address: string;
  status: string;
  installedDate: string;
  tariffCategory: string;
  lastReading: number;
  lastSynced?: string;
  dataSource?: string;
}

export interface MeterReading {
  readingId: number;
  meterId: number;
  readingTime: string;
  readingValue: number;
  consumption: number;
}

export interface ZoneAlert {
  id?: string;
  alertId: number;
  zoneId: number;
  meterId: number;
  meterNumber?: string;
  userId?: number;
  title: string;
  description: string;
  severity: "Critical" | "High" | "Medium" | "Low" | string;
  status: "Open" | "Acknowledged" | "Resolved" | string;
  createdAt: string;
}

export interface ZoneSettings {
  id?: string;
  settingId: number;
  zoneId: number;
  highConsumptionThreshold: number;
  lowConsumptionThreshold: number;
  abnormalReadingFrequency: number;
  inactiveMeterDuration: number;
  emailNotifications: boolean;
  smsNotifications: boolean;
  updatedAt?: string;
}

/**
 * Envelope returned by json-server v1 when querying with `_page` and `_per_page`.
 */
export interface PaginatedResponse<T> {
  first: number;
  prev: number | null;
  next: number | null;
  last: number;
  pages: number;
  items: number;
  data: T[];
}
