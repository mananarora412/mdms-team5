export interface Zone {
  id: string;
  zoneId: number;
  zoneName: string;
  location: string;
  pincode?: string;
  description?: string;
  status: string;
  adminUserId?: number;
  latitude?: number | null;
  longitude?: number | null;
}

export interface User {
  id: string;
  userId: number;
  zoneId?: number;
  fullName: string;
  email?: string;
  role: string;
  status: string;
}

export interface Meter {
  id: string;
  meterId: number;
  zoneId: number;
  status: string;
}

export interface ZoneRow {
  id: string;
  zoneId: number;
  zoneName: string;
  location: string;
  pincode: string;
  description: string;
  adminUserId: string;
  adminName: string;
  meterCount: number;
  consumerCount: number;
  status: string;
  latitude?: number | null;
  longitude?: number | null;
}

export interface ZoneFormValues {
  zoneName: string;
  adminUserId: string;
  location: string;
  pincode: string;
  description: string;
  adminMode: "existing" | "new";
  newAdminFullName: string;
  newAdminEmail: string;
  newAdminPhone: string;
  latitude: string;
  longitude: string;
}

export type ZoneFormErrors = Partial<Record<keyof ZoneFormValues, string>>;
