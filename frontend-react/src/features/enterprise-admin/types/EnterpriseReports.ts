export type Zone = {
  id: string;
  zoneId: number;
  zoneName: string;
  location?: string;
  status?: string;
};

export type Meter = {
  id: string;
  meterId: number;
  zoneId: number;
  ownerUserId: number;
  status?: string;
};

export type User = {
  id: string;
  userId: number;
  zoneId?: number;
  role?: string;
  status?: string;
};

export type Consumption = {
  id: string;
  zoneId?: number;
  scope?: string;
  scopeId?: number;
  label?: string;
  currentKwh?: number;
  previousKwh?: number;
  timeRange?: string;
};
