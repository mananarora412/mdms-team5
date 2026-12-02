export type AuditLog = {
  id: string;
  logId: number;
  userId: number;
  userName: string;
  userRole: string;
  zoneId: number | null;
  action: string;
  resource: string;
  status: string;
  timestamp: string;
};

export type Zone = {
  id: string;
  zoneId: number;
  zoneName: string;
};
