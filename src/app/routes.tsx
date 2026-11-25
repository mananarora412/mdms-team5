import Dashboard from "../features/end-user/pages/Dashboard";
import {
  createBrowserRouter,
  Navigate,
} from "react-router-dom";

import { ROUTES } from "./routePaths";

// Temporary component for testing routes
interface PlaceholderPageProps {
  title: string;
}

const PlaceholderPage = ({ title }: PlaceholderPageProps) => {
  return (
    <div style={{ padding: "30px" }}>
      <h1>{title}</h1>
      <p>This page is under development.</p>
    </div>
  );
};

// Application routes
const router = createBrowserRouter([
  {
    path: "/",
    element: <Navigate to={ROUTES.LOGIN} replace />,
  },

  // Authentication
  {
    path: ROUTES.LOGIN,
    element: <PlaceholderPage title="Login" />,
  },
  {
    path: ROUTES.FORGOT_PASSWORD,
    element: <PlaceholderPage title="Forgot Password" />,
  },
  {
    path: ROUTES.RESET_PASSWORD,
    element: <PlaceholderPage title="Reset Password" />,
  },

  // End User
  {
    path: ROUTES.USER.DASHBOARD,
    element: <Dashboard />,
  },
  {
    path: ROUTES.USER.BILLS,
    element: <PlaceholderPage title="Bills and Payments" />,
  },
  {
    path: ROUTES.USER.BILL_DETAILS,
    element: <PlaceholderPage title="Bill Details" />,
  },
  {
    path: ROUTES.USER.METER_DATA,
    element: <PlaceholderPage title="Meter Data" />,
  },
  {
    path: ROUTES.USER.ALERTS,
    element: <PlaceholderPage title="User Alerts" />,
  },

  // Zone Admin
  {
    path: ROUTES.ZONE.DASHBOARD,
    element: <PlaceholderPage title="Zone Dashboard" />,
  },
  {
    path: ROUTES.ZONE.METERS,
    element: <PlaceholderPage title="Meter Management" />,
  },
  {
    path: ROUTES.ZONE.METER_DETAILS,
    element: <PlaceholderPage title="Meter Details" />,
  },
  {
    path: ROUTES.ZONE.USERS,
    element: <PlaceholderPage title="User Management" />,
  },
  {
    path: ROUTES.ZONE.REPORTS,
    element: <PlaceholderPage title="Zone Reports" />,
  },
  {
    path: ROUTES.ZONE.ALERTS,
    element: <PlaceholderPage title="Zone Alerts" />,
  },
  {
    path: ROUTES.ZONE.SETTINGS,
    element: <PlaceholderPage title="Zone Settings" />,
  },

  // Enterprise
  {
    path: ROUTES.ENTERPRISE.DASHBOARD,
    element: <PlaceholderPage title="Enterprise Dashboard" />,
  },
  {
    path: ROUTES.ENTERPRISE.ZONES,
    element: <PlaceholderPage title="Zone Management" />,
  },
  {
    path: ROUTES.ENTERPRISE.ZONE_DETAILS,
    element: <PlaceholderPage title="Zone Details" />,
  },
  {
    path: ROUTES.ENTERPRISE.METERS,
    element: <PlaceholderPage title="Enterprise Meter Management" />,
  },
  {
    path: ROUTES.ENTERPRISE.USERS,
    element: <PlaceholderPage title="Enterprise User Management" />,
  },
  {
    path: ROUTES.ENTERPRISE.REPORTS,
    element: <PlaceholderPage title="Enterprise Reports" />,
  },
  {
    path: ROUTES.ENTERPRISE.ALERTS,
    element: <PlaceholderPage title="Enterprise Alerts" />,
  },
  {
    path: ROUTES.ENTERPRISE.AUDIT_LOGS,
    element: <PlaceholderPage title="Audit Logs" />,
  },
  {
    path: ROUTES.ENTERPRISE.SETTINGS,
    element: <PlaceholderPage title="Enterprise Settings" />,
  },

  // Shared pages
  {
    path: ROUTES.PROFILE,
    element: <PlaceholderPage title="Profile" />,
  },
  {
    path: ROUTES.MAINTENANCE,
    element: <PlaceholderPage title="Maintenance" />,
  },
  {
    path: ROUTES.ACCESS_DENIED,
    element: <PlaceholderPage title="Access Denied" />,
  },

  // 404 Page
  {
    path: "*",
    element: <PlaceholderPage title="404 - Page Not Found" />,
  },
]);

export default router;