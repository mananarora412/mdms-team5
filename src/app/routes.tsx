import { lazy } from "react";
import {
  createBrowserRouter,
  Navigate,
} from "react-router-dom";

import { RoleLayout } from "./RoleLayout";
import { ZoneLayout } from "../features/zone/ZoneLayout";
import { RouteErrorElement } from "./RouteErrorElement";
import { PlaceholderView } from "./PlaceholderView";
import { NotFoundPage, MaintenancePage, AccessDeniedPage } from "./UtilityPages";
import { ROUTES } from "./routePaths";

// Auth Pages
const LoginPage = lazy(() => import("../features/auth/pages/LoginPage"));
const ForgotPasswordPage = lazy(() => import("../features/auth/pages/ForgotPasswordPage"));
const ResetPasswordPage = lazy(() => import("../features/auth/pages/ResetPasswordPage"));

// Lazy-loaded pages where available
const Dashboard = lazy(() => import("../features/end-user/pages/Dashboard"));

const router = createBrowserRouter([
  {
    path: "/",
    errorElement: <RouteErrorElement />,
    children: [
      {
        index: true,
        element: <Navigate to={ROUTES.LOGIN} replace />,
      },

      // Authentication Screens (Stand-alone layout)
      {
        path: ROUTES.LOGIN,
        element: <LoginPage />,
      },
      {
        path: ROUTES.FORGOT_PASSWORD,
        element: <ForgotPasswordPage />,
      },
      {
        path: ROUTES.RESET_PASSWORD,
        element: <ResetPasswordPage />,
      },

      // End-user Role Shell & Nested Routes
      {
        path: "/user",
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
            element: (
              <PlaceholderView
                title="Bills & Payments"
                subtitle="View monthly electricity bills, payment records, and payment options."
              />
            ),
          },
          {
            path: "bills/:billId",
            element: (
              <PlaceholderView
                title="Bill Details"
                subtitle="Detailed breakdown of monthly consumption, tariff calculations, and daily readings."
              />
            ),
          },
          {
            path: "meter-data",
            element: (
              <PlaceholderView
                title="Meter Data"
                subtitle="Hourly, daily, and monthly smart meter telemetry and comparison charts."
              />
            ),
          },
          {
            path: "alerts",
            element: (
              <PlaceholderView
                title="Alerts & Notifications"
                subtitle="High consumption notices, billing updates, and scheduled maintenance alerts."
              />
            ),
          },
        ],
      },

      // Zone Admin Role Shell & Nested Routes
      {
        path: "/zone",
        element: <ZoneLayout />,
        children: [
          {
            index: true,
            element: <Navigate to={ROUTES.ZONE.DASHBOARD} replace />,
          },
          {
            path: "dashboard",
            element: (
              <PlaceholderView
                title="Zone Dashboard"
                subtitle="Overview of zone smart meters, consumer load trends, and operational alerts."
              />
            ),
          },
          {
            path: "meters",
            element: (
              <PlaceholderView
                title="Meter Management"
                subtitle="Manage meters in the assigned zone, track statuses, and register new units."
              />
            ),
          },
          {
            path: "meters/:meterId",
            element: (
              <PlaceholderView
                title="Meter Details"
                subtitle="Telemetry logs, customer ownership, tariff category, and operational health."
              />
            ),
          },
          {
            path: "users",
            element: (
              <PlaceholderView
                title="User Management"
                subtitle="Manage consumers within the zone, their connected meters, and profile details."
              />
            ),
          },
          {
            path: "reports",
            element: (
              <PlaceholderView
                title="Reports & Analytics"
                subtitle="Zone-wide energy consumption trends, peak load analysis, and exportable reports."
              />
            ),
          },
          {
            path: "alerts",
            element: (
              <PlaceholderView
                title="Zone Alerts"
                subtitle="Review and triage abnormal consumption, power outages, and tamper warnings."
              />
            ),
          },
          {
            path: "settings",
            element: (
              <PlaceholderView
                title="Zone Settings"
                subtitle="Configure threshold parameters, notification channels, and operational limits."
              />
            ),
          },
        ],
      },

      // Enterprise Role Shell & Nested Routes
      {
        path: "/enterprise",
        element: <RoleLayout role="enterprise" />,
        children: [
          {
            index: true,
            element: <Navigate to={ROUTES.ENTERPRISE.DASHBOARD} replace />,
          },
          {
            path: "dashboard",
            element: (
              <PlaceholderView
                title="Enterprise Dashboard"
                subtitle="Cross-zone infrastructure monitoring, aggregate energy consumption, and high-priority alarms."
              />
            ),
          },
          {
            path: "zones",
            element: (
              <PlaceholderView
                title="Zone Management"
                subtitle="Manage electricity distribution zones, assigned admins, and regional coverage."
              />
            ),
          },
          {
            path: "zones/:zoneId",
            element: (
              <PlaceholderView
                title="Zone Details"
                subtitle="Detailed zone operational statistics, regional meters, and consumer base."
              />
            ),
          },
          {
            path: "meters",
            element: (
              <PlaceholderView
                title="Meter Management"
                subtitle="Global meter directory across all distribution zones with filtering and analytics."
              />
            ),
          },
          {
            path: "users",
            element: (
              <PlaceholderView
                title="User & Role Management"
                subtitle="Supervisory overview of system administrators, zone admins, and consumer accounts."
              />
            ),
          },
          {
            path: "reports",
            element: (
              <PlaceholderView
                title="Reports & Analytics"
                subtitle="Cross-zone comparative analytics, long-term consumption trends, and performance metrics."
              />
            ),
          },
          {
            path: "alerts",
            element: (
              <PlaceholderView
                title="Enterprise Alerts"
                subtitle="Centralized alert console tracking anomalies, critical faults, and system health."
              />
            ),
          },
          {
            path: "audit-logs",
            element: (
              <PlaceholderView
                title="Audit Logs"
                subtitle="Immutable log of user actions, administrative configuration updates, and security events."
              />
            ),
          },
          {
            path: "settings",
            element: (
              <PlaceholderView
                title="Enterprise Settings"
                subtitle="Organization-wide policies, default threshold values, and security preferences."
              />
            ),
          },
        ],
      },

      // Shared authenticated pages wrapped in RoleLayout (defaults to end-user if opened directly)
      {
        path: ROUTES.PROFILE,
        element: <RoleLayout role="end-user" />,
        children: [
          {
            index: true,
            element: (
              <PlaceholderView
                title="Profile & Settings"
                subtitle="Shared preferences, user credentials, security keys, and notification channels."
              />
            ),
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

      // Catch-all 404
      {
        path: "*",
        element: <NotFoundPage />,
      },
    ],
  },
]);

export default router;
