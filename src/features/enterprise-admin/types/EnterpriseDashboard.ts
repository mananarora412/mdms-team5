export interface Zone {
  id: string;
  zoneId: number;
  zoneName: string;
  location: string;
  status: string;
  adminUserId?: number;
}

export interface Meter {
  id: string;
  meterId: number;
  zoneId: number;
  status: string;
  lastReading?: number;
}

export interface Alert {
  id: string;
  alertId: number;
  zoneId: number;
  meterNumber?: string;
  title?: string;
  description?: string;
  severity: string;
  status: string;
  createdAt?: string;
}

export interface ConsumptionSeries {
  id: string;
  scope: string;
  scopeId: number;
  zoneId?: number;
  timeRange: string;
  label: string;
  currentKwh: number;
  previousKwh?: number;
}
