export interface Zone {
  id: string;
  zoneId: number;
  zoneName: string;
  location: string;
  pincode?: string;
  description?: string;
  status: string;
  adminUserId?: number;
  meterCount?: number;
  activeMeterCount?: number;
  customerCount?: number;
}

export interface User {
  id: string;
  userId: number;
  zoneId?: number;
  fullName: string;
  email?: string;
  phone?: string;
  role: string;
  status: string;
}

export interface Meter {
  id: string;
  meterId: number;
  ownerUserId: number;
  zoneId: number;
  meterNumber: string;
  ownerName?: string;
  address: string;
  status: string;
  installedDate?: string;
  tariffCategory?: string;
  lastReading?: number;
}

export interface Alert {
  id: string;
  zoneId: number;
  meterId?: number;
  meterNumber?: string;
  title: string;
  description?: string;
  severity: string;
  status: string;
  createdAt?: string;
}

export interface ConsumptionSeries {
  id: string;
  zoneId?: number;
  scope?: string;
  scopeId?: number;
  currentKwh?: number;
  previousKwh?: number;
  label?: string;
  timeRange?: string;
}

export interface MeterRow {
  meterNumber: string;
  ownerName: string;
  address: string;
  tariffCategory: string;
  lastReading: number;
  status: string;
}

export interface AlertRow {
  id: string;
  title: string;
  meterNumber: string;
  description: string;
  severity: string;
  status: string;
  createdAt: string;
}
