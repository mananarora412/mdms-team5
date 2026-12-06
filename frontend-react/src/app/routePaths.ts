export const ROUTES = {
  LOGIN: "/login",

  FORGOT_PASSWORD: "/forgot-password",

  RESET_PASSWORD: "/reset-password/:token",

  // End User Routes
  USER: {
    DASHBOARD: "/user/dashboard",
    BILLS: "/user/bills",
    BILL_DETAILS: "/user/bills/:billId",
    METER_DATA: "/user/meter-data",
    ALERTS: "/user/alerts",
  },

  // Zone Admin Routes
  ZONE: {
    DASHBOARD: "/zone/dashboard",
    METERS: "/zone/meters",
    METER_DETAILS: "/zone/meters/:meterId",
    USERS: "/zone/users",
    REPORTS: "/zone/reports",
    ALERTS: "/zone/alerts",
    SETTINGS: "/zone/settings",
  },

  // Enterprise Routes
  ENTERPRISE: {
    DASHBOARD: "/enterprise/dashboard",
    ZONES: "/enterprise/zones",
    ZONE_DETAILS: "/enterprise/zones/:zoneId",
    METERS: "/enterprise/meters",
    USERS: "/enterprise/users",
    REPORTS: "/enterprise/reports",
    ALERTS: "/enterprise/alerts",
    AUDIT_LOGS: "/enterprise/audit-logs",
    SETTINGS: "/enterprise/settings",
  },

  // Common Routes
  PROFILE: "/profile",
  MAINTENANCE: "/maintenance",
  ACCESS_DENIED: "/access-denied",
  SESSION_EXPIRED: "/session-expired",
};