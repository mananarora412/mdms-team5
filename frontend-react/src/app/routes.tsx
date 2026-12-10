import { lazy } from "react";
import { createBrowserRouter, Navigate } from "react-router-dom";

import { RoleLayout } from "./RoleLayout";
import { ZoneLayout } from "../features/zone/ZoneLayout";
import { PublicOnlyRoute, RequireAuth } from "../features/auth/components/RouteGuards";
import { RouteErrorElement } from "./RouteErrorElement";
import {
  NotFoundPage,
  MaintenancePage,
  AccessDeniedPage,
  SessionExpiredPage,
} from "./UtilityPages";
import { ROUTES } from "./routePaths";

// Auth Pages
const LoginPage = lazy(() => import("../features/auth/pages/LoginPage"));
const ForgotPasswordPage = lazy(
  () => import("../features/auth/pages/ForgotPasswordPage"),
);
const ResetPasswordPage = lazy(
  () => import("../features/auth/pages/ResetPasswordPage"),
);

// Lazy-loaded pages where available
const Dashboard = lazy(() => import("../features/end-user/pages/Dashboard"));
const BillsPage = lazy(() => import("../features/end-user/pages/BillsPage"));
const BillDetailsPage = lazy(
  () => import("../features/end-user/pages/BillDetailsPage"),
);
const MeterDataPage = lazy(
  () => import("../features/end-user/pages/MeterDataPage"),
);
const AlertsPage = lazy(() => import("../features/end-user/pages/AlertsPage"));
const ProfilePage = lazy(
  () => import("../features/end-user/pages/ProfilePage"),
);
// eslint-disable-next-line react-refresh/only-export-components
const ZoneDashboardPage = lazy(
  () => import("../features/zone/pages/ZoneDashboardPage"),
);
// eslint-disable-next-line react-refresh/only-export-components
const ZoneMetersPage = lazy(
  () => import("../features/zone/pages/ZoneMetersPage"),
);
// eslint-disable-next-line react-refresh/only-export-components
const ZoneMeterDetailsPage = lazy(
  () => import("../features/zone/pages/ZoneMeterDetailsPage"),
);
// eslint-disable-next-line react-refresh/only-export-components
const ZoneUsersPage = lazy(
  () => import("../features/zone/pages/ZoneUsersPage"),
);
// eslint-disable-next-line react-refresh/only-export-components
const ZoneReportsPage = lazy(
  () => import("../features/zone/pages/ZoneReportsPage"),
);
// eslint-disable-next-line react-refresh/only-export-components
const ZoneAlertsPage = lazy(
  () => import("../features/zone/pages/ZoneAlertsPage"),
);
// eslint-disable-next-line react-refresh/only-export-components
const ZoneSettingsPage = lazy(
  () => import("../features/zone/pages/ZoneSettingsPage"),
);
const EnterpriseDashboard = lazy(
  () => import("../features/enterprise-admin/pages/EnterpriseDashboard"),
);
const EnterpriseZones = lazy(
  () => import("../features/enterprise-admin/pages/EnterpriseZones"),
);
const EnterpriseZoneDetails = lazy(
  () => import("../features/enterprise-admin/pages/EnterpriseZoneDetails"),
);
const EnterpriseMeters = lazy(
  () => import("../features/enterprise-admin/pages/EnterpriseMeters"),
);
const EnterpriseBilling = lazy(
  () => import("../features/enterprise-admin/pages/EnterpriseBilling"),
);
const EnterpriseUsers = lazy(
  () => import("../features/enterprise-admin/pages/EnterpriseUsers"),
);
const EnterpriseReports = lazy(
  () => import("../features/enterprise-admin/pages/EnterpriseReports"),
);
const EnterpriseAlerts = lazy(
  () => import("../features/enterprise-admin/pages/EnterpriseAlerts"),
);
const EnterpriseAuditLogs = lazy(
  () =>
    import("../features/enterprise-admin/pages/EnterpriseAuditLogs")
);
const EnterpriseSettings = lazy(
  () => import("../features/enterprise-admin/pages/EnterpriseSettings")
);
const router = createBrowserRouter([
  {
    path: "/",
    errorElement: <RouteErrorElement />,
    children: [
      {
        index: true,
        element: <Navigate to={ROUTES.LOGIN} replace />,
      },

      // Authentication Screens (Stand-alone layout, redirect away if already signed in)
      {
        element: <PublicOnlyRoute />,
        children: [
          {
            path: ROUTES.LOGIN,
            element: <LoginPage />,
          },
          {
            path: ROUTES.FORGOT_PASSWORD,
            element: <ForgotPasswordPage />,
          },
        ],
      },
      {
        path: ROUTES.RESET_PASSWORD,
        element: <ResetPasswordPage />,
      },

      // End-user Role Shell & Nested Routes
      {
        path: "/user",
        element: <RequireAuth allowedRoles={["Consumer"]} />,
        children: [
          {
            element: <RoleLayout role="end-user" />,
            children: [
              {
                index: true,
                element: <Navigate to={ROUTES.USER.DASHBOARD} replace />,
              },
              {
                path: "dashboard",
                element: <Dashboard />,
              },
              {
                path: "bills",
                element: <BillsPage />,
              },
              {
                path: "bills/:billId",
                element: <BillDetailsPage />,
              },
              {
                path: "meter-data",
                element: <MeterDataPage />,
              },
              {
                path: "alerts",
                element: <AlertsPage />,
              },
            ],
          },
        ],
      },

      // Zone Admin Role Shell & Nested Routes
      {
        path: "/zone",
        element: <RequireAuth allowedRoles={["ZoneAdmin"]} />,
        children: [
          {
            element: <ZoneLayout />,
            children: [
              {
                index: true,
                element: <Navigate to={ROUTES.ZONE.DASHBOARD} replace />,
              },
              {
                path: "dashboard",
                element: <ZoneDashboardPage />,
              },
              {
                path: "meters",
                element: <ZoneMetersPage />,
              },
              {
                path: "meters/:meterId",
                element: <ZoneMeterDetailsPage />,
              },
              {
                path: "users",
                element: <ZoneUsersPage />,
              },
              {
                path: "reports",
                element: <ZoneReportsPage />,
              },
              {
                path: "alerts",
                element: <ZoneAlertsPage />,
              },
              {
                path: "settings",
                element: <ZoneSettingsPage />,
              },
            ],
          },
        ],
      },

      // Enterprise Role Shell & Nested Routes
      {
        path: "/enterprise",
        element: <RequireAuth allowedRoles={["EnterpriseAdmin"]} />,
        children: [
          {
            element: <RoleLayout role="enterprise" />,
            children: [
              {
                index: true,
                element: <Navigate to={ROUTES.ENTERPRISE.DASHBOARD} replace />,
              },
              {
                path: "dashboard",
                element: <EnterpriseDashboard />,
              },
              {
                path: "zones",
                element: <EnterpriseZones />,
              },
              {
                path: "zones/:zoneId",
                element: <EnterpriseZoneDetails />,
              },
              {
                path: "meters",
                element: <EnterpriseMeters />,
              },
              {
                path: "billing",
                element: <EnterpriseBilling />,
              },
              {
                path: "users",
                element: <EnterpriseUsers />,
              },
              {
                path: "reports",
                element: <EnterpriseReports />,
              },
              {
                path: "alerts",
                element: <EnterpriseAlerts />,
              },
              {
                path: "audit-logs",
                element: <EnterpriseAuditLogs />,
              },
              {
                path: "settings",
                element: <EnterpriseSettings />,
              },
            ],
          },
        ],
      },

      // Shared authenticated pages wrapped in RoleLayout
      {
        path: ROUTES.PROFILE,
        element: <RequireAuth />,
        children: [
          {
            element: <RoleLayout />,
            children: [
              {
                index: true,
                element: <ProfilePage />,
              },
            ],
          },
        ],
      },

      // Utility Pages
      {
        path: ROUTES.MAINTENANCE,
        element: <MaintenancePage />,
      },
      {
        path: ROUTES.ACCESS_DENIED,
        element: <AccessDeniedPage />,
      },
      {
        path: ROUTES.SESSION_EXPIRED,
        element: <SessionExpiredPage />,
      },

      // Catch-all 404
      {
        path: "*",
        element: <NotFoundPage />,
      },
    ],
  },
]);

export default router;
