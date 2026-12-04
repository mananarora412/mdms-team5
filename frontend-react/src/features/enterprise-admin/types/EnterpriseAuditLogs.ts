export type AuditLog = {
  id: string;
  logId: number;
  userId: number | null;
  userName: string | null;
  userRole: string | null;
  action: string;
  resource: string | null;
  status: string | null;
  timestamp: string | null;
};
