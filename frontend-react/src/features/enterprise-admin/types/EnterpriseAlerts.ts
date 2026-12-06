export type Alert = {
  id: string;
  alertId: number;
  zoneId: number;
  zoneName: string;
  meterId?: number;
  meterNumber?: string;
  title?: string;
  description?: string;
  severity: string;
  status: string;
  createdAt?: string;
};

export type Zone = {
  id: string;
  zoneId: number;
  zoneName: string;
};
