export interface Meter {
  id: string;
  meterId: number;
  ownerUserId: number;
  ownerName?: string;
  zoneId: number;
  zoneName?: string;
  meterNumber: string;
  address: string;
  status: string;
  installedDate?: string;
  tariffCategory?: string;
  lastReading?: number;
  lastSynced?: string;
}

export interface Zone {
  id: string;
  zoneId: number;
  zoneName: string;
  location: string;
}

export interface User {
  id: string;
  userId: number;
  fullName: string;
  zoneId?: number;
  role: string;
}

export interface ConsumptionSeries {
  id: string;
  scope?: string;
  scopeId?: number;
  zoneId?: number;
  timeRange?: string;
  currentKwh?: number;
}
