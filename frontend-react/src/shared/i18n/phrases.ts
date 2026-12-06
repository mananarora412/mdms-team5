import type { ReactNode } from "react";
import { useTranslation } from "react-i18next";

export const KN_PHRASES: Record<string, string> = {
  // Eyebrows & Roles
  "Meter Data Management System": "ಮೀಟರ್ ಡೇಟಾ ನಿರ್ವಹಣಾ ವ್ಯವಸ್ಥೆ",
  "Customer Portal": "ಗ್ರಾಹಕ ಪೋರ್ಟಲ್",
  "Zone Administration": "ವಲಯ ಆಡಳಿತ",
  "Enterprise Administration": "ಎಂಟರ್‌ಪ್ರೈಸ್ ಆಡಳಿತ",
  "Enterprise Overview": "ಎಂಟರ್‌ಪ್ರೈಸ್ ಅವಲೋಕನ",
  Enterprise: "ಎಂಟರ್‌ಪ್ರೈಸ್",
  "Zone Admin": "ವಲಯ ನಿರ್ವಾಹಕ",
  "End-user": "ಬಳಕೆದಾರ",
  Consumer: "ಗ್ರಾಹಕ",
  Account: "ಖಾತೆ",

  // Page Titles
  Dashboard: "ಡ್ಯಾಶ್‌ಬೋರ್ಡ್",
  "End-user Dashboard": "ಬಳಕೆದಾರರ ಡ್ಯಾಶ್‌ಬೋರ್ಡ್",
  "Zone Dashboard": "ವಲಯ ಡ್ಯಾಶ್‌ಬೋರ್ಡ್",
  "Enterprise Dashboard": "ಎಂಟರ್‌ಪ್ರೈಸ್ ಡ್ಯಾಶ್‌ಬೋರ್ಡ್",
  "Bills & Payments": "ಬಿಲ್‌ಗಳು ಮತ್ತು ಪಾವತಿಗಳು",
  "Bill Details": "ಬಿಲ್ ವಿವರಗಳು",
  "Meter Data": "ಮೀಟರ್ ಡೇಟಾ",
  "Meter Details": "ಮೀಟರ್ ವಿವರಗಳು",
  Alerts: "ಎಚ್ಚರಿಕೆಗಳು",
  "Profile & Settings": "ಪ್ರೊಫೈಲ್ ಮತ್ತು ಸೆಟ್ಟಿಂಗ್‌ಗಳು",
  "Profile and Settings": "ಪ್ರೊಫೈಲ್ ಮತ್ತು ಸೆಟ್ಟಿಂಗ್‌ಗಳು",
  "Zone Management": "ವಲಯ ನಿರ್ವಹಣೆ",
  "Zone Details": "ವಲಯ ವಿವರಗಳು",
  "Meter Management": "ಮೀಟರ್ ನಿರ್ವಹಣೆ",
  "User Management": "ಬಳಕೆದಾರರ ನಿರ್ವಹಣೆ",
  "User & Role Management": "ಬಳಕೆದಾರ ಮತ್ತು ಪಾತ್ರ ನಿರ್ವಹಣೆ",
  "Reports & Analytics": "ವರದಿಗಳು ಮತ್ತು ವಿಶ್ಲೇಷಣೆ",
  "Audit Logs": "ಆಡಿಟ್ ಲಾಗ್‌ಗಳು",
  "Zone Settings": "ವಲಯ ಸೆಟ್ಟಿಂಗ್‌ಗಳು",
  "Enterprise Settings": "ಎಂಟರ್‌ಪ್ರೈಸ್ ಸೆಟ್ಟಿಂಗ್‌ಗಳು",

  // Common Subtitles
  "Monitor distribution zones, smart meters, average consumption, and critical alerts.":
    "ವಿತರಣಾ ವಲಯಗಳು, ಸ್ಮಾರ್ಟ್ ಮೀಟರ್‌ಗಳು, ಸರಾಸರಿ ಬಳಕೆ ಮತ್ತು ಗಂಭೀರ ಎಚ್ಚರಿಕೆಗಳನ್ನು ಮೇಲ್ವಿಚಾರಣೆ ಮಾಡಿ.",
  "Configure organization-wide retention, policies, localisation, and notification defaults.":
    "ಸಂಸ್ಥೆಯಾದ್ಯಂತ ಡೇಟಾ ಉಳಿಸಿಕೊಳ್ಳುವಿಕೆ, ನೀತಿಗಳು, ಸ್ಥಳೀಕರಣ ಮತ್ತು ಸೂಚನೆ ಡೀಫಾಲ್ಟ್‌ಗಳನ್ನು ಕಾನ್ಫಿಗರ್ ಮಾಡಿ.",
  "Manage your account details, password, and notification preferences.":
    "ನಿಮ್ಮ ಖಾತೆ ವಿವರಗಳು, ಪಾಸ್‌ವರ್ಡ್ ಮತ್ತು ಸೂಚನೆ ಆದ್ಯತೆಗಳನ್ನು ನಿರ್ವಹಿಸಿ.",

  // KPI / StatCard Labels & Units
  "Total Zones": "ಒಟ್ಟು ವಲಯಗಳು",
  "Total Meters": "ಒಟ್ಟು ಮೀಟರ್‌ಗಳು",
  "Active Meters": "ಸಕ್ರಿಯ ಮೀಟರ್‌ಗಳು",
  "Critical Alerts": "ಗಂಭೀರ ಎಚ್ಚರಿಕೆಗಳು",
  "Pending Alerts": "ಬಾಕಿ ಇರುವ ಎಚ್ಚರಿಕೆಗಳು",
  "Total Users": "ಒಟ್ಟು ಬಳಕೆದಾರರು",
  "Active Users": "ಸಕ್ರಿಯ ಬಳಕೆದಾರರು",
  "Deactivated Users": "ನಿಷ್ಕ್ರಿಯ ಬಳಕೆದಾರರು",
  "Current Consumption": "ಪ್ರಸ್ತುತ ಬಳಕೆ",
  "Outstanding Balance": "ಬಾಕಿ ಮೊತ್ತ",
  "Current Bill": "ಪ್ರಸ್ತುತ ಬಿಲ್",
  "Average Consumption": "ಸರಾಸರಿ ಬಳಕೆ",
  "Network Average": "ನೆಟ್‌ವರ್ಕ್ ಸರಾಸರಿ",
  "Data Retention": "ಡೇಟಾ ಉಳಿಸಿಕೊಳ್ಳುವಿಕೆ",
  "Auto Logout": "ಸ್ವಯಂ ಲಾಗ್‌ಔಟ್",
  "Audit Log Retention": "ಆಡಿಟ್ ಲಾಗ್ ಉಳಿಸಿಕೊಳ್ಳುವಿಕೆ",
  days: "ದಿನಗಳು",
  minutes: "ನಿಮಿಷಗಳು",
  "View details": "ವಿವರಗಳನ್ನು ವೀಕ್ಷಿಸಿ",

  // Chart & Section Headings
  "Consumption by zone": "ವಲಯವಾರು ಬಳಕೆ",
  "Consumption by Zone": "ವಲಯವಾರು ಬಳಕೆ",
  "Consumption Heat-map": "ಬಳಕೆಯ ಹೀಟ್-ಮ್ಯಾಪ್",
  "Zone Map": "ವಲಯ ನಕ್ಷೆ",
  "Recent Critical Alerts": "ಇತ್ತೀಚಿನ ಗಂಭೀರ ಎಚ್ಚರಿಕೆಗಳು",
  "Latest critical severity incidents across all distribution zones":
    "ಎಲ್ಲಾ ವಿತರಣಾ ವಲಯಗಳಲ್ಲಿನ ಇತ್ತೀಚಿನ ಗಂಭೀರ ಎಚ್ಚರಿಕೆಗಳು",
  "Latest critical severity alerts across all distribution zones.":
    "ಎಲ್ಲಾ ವಿತರಣಾ ವಲಯಗಳಲ್ಲಿನ ಇತ್ತೀಚಿನ ಗಂಭೀರ ಎಚ್ಚರಿಕೆಗಳು.",
  "Zone locations and current-month activity.":
    "ವಲಯ ಸ್ಥಳಗಳು ಮತ್ತು ಪ್ರಸ್ತುತ ತಿಂಗಳ ಚಟುವಟಿಕೆ.",
  "Consumption Trend": "ಬಳಕೆಯ ಪ್ರವೃತ್ತಿ",
  "Consumption Overview": "ಬಳಕೆಯ ಅವಲೋಕನ",
  "User Status Breakdown": "ಬಳಕೆದಾರರ ಸ್ಥಿತಿ ವಿವರ",
  "Meter Lifecycle": "ಮೀಟರ್ ಜೀವನಚಕ್ರ",
  "Data Retention & Policies": "ಡೇಟಾ ಉಳಿಸಿಕೊಳ್ಳುವಿಕೆ ಮತ್ತು ನೀತಿಗಳು",
  Localisation: "ಸ್ಥಳೀಕರಣ",
  "Notification Defaults": "ಸೂಚನೆ ಡೀಫಾಲ್ಟ್‌ಗಳು",
  "View all alerts": "ಎಲ್ಲಾ ಎಚ್ಚರಿಕೆಗಳನ್ನು ವೀಕ್ಷಿಸಿ",
  "View All Alerts": "ಎಲ್ಲಾ ಎಚ್ಚರಿಕೆಗಳನ್ನು ವೀಕ್ಷಿಸಿ",
  "View all bills": "ಎಲ್ಲಾ ಬಿಲ್‌ಗಳನ್ನು ವೀಕ್ಷಿಸಿ",
  "View All Bills": "ಎಲ್ಲಾ ಬಿಲ್‌ಗಳನ್ನು ವೀಕ್ಷಿಸಿ",

  // Table Headers & Common Labels
  Zone: "ವಲಯ",
  "Zone Name": "ವಲಯದ ಹೆಸರು",
  Location: "ಸ್ಥಳ",
  Meter: "ಮೀಟರ್",
  "Meter Number": "ಮೀಟರ್ ಸಂಖ್ಯೆ",
  Customer: "ಗ್ರಾಹಕ",
  Owner: "ಮಾಲೀಕ",
  "Full Name": "ಪೂರ್ಣ ಹೆಸರು",
  Name: "ಹೆಸರು",
  Email: "ಇಮೇಲ್",
  "Email address": "ಇಮೇಲ್ ವಿಳಾಸ",
  Phone: "ದೂರವಾಣಿ",
  Password: "ಪಾಸ್‌ವರ್ಡ್",
  "Current Password": "ಪ್ರಸ್ತುತ ಪಾಸ್‌ವರ್ಡ್",
  "New Password": "ಹೊಸ ಪಾಸ್‌ವರ್ಡ್",
  "Confirm Password": "ಪಾಸ್‌ವರ್ಡ್ ದೃಢೀಕರಿಸಿ",
  Role: "ಪಾತ್ರ",
  Status: "ಸ್ಥಿತಿ",
  Severity: "ತೀವ್ರತೆ",
  Title: "ಶೀರ್ಷಿಕೆ",
  Alert: "ಎಚ್ಚರಿಕೆ",
  Description: "ವಿವರಣೆ",
  Created: "ರಚಿಸಲಾಗಿದೆ",
  Updated: "ನವೀಕರಿಸಲಾಗಿದೆ",
  Period: "ಅವಧಿ",
  Amount: "ಮೊತ್ತ",
  "Due Date": "ಕೊನೆಯ ದಿನಾಂಕ",
  "Bill Month": "ಬಿಲ್ ತಿಂಗಳು",
  Consumption: "ಬಳಕೆ",
  Reading: "ರೀಡಿಂಗ್",
  Timestamp: "ಸಮಯ",
  Actor: "ಬಳಕೆದಾರ",
  Action: "ಕ್ರಿಯೆ",
  Resource: "ಸಂಪನ್ಮೂಲ",
  Outcome: "ಫಲಿತಾಂಶ",
  Actions: "ಕ್ರಿಯೆಗಳು",
  Meters: "ಮೀಟರ್‌ಗಳು",
  Users: "ಬಳಕೆದಾರರು",
  Customers: "ಗ್ರಾಹಕರು",
  "Tariff Category": "ಸುಂಕ ವರ್ಗ",
  "Last Reading": "ಕೊನೆಯ ರೀಡಿಂಗ್",

  // Buttons & Actions
  Search: "ಹುಡುಕಿ",
  "Search records...": "ದಾಖಲೆಗಳನ್ನು ಹುಡುಕಿ...",
  Filter: "ಫಿಲ್ಟರ್",
  Save: "ಉಳಿಸಿ",
  "Save Changes": "ಬದಲಾವಣೆಗಳನ್ನು ಉಳಿಸಿ",
  "Save Settings": "ಸೆಟ್ಟಿಂಗ್‌ಗಳನ್ನು ಉಳಿಸಿ",
  "Saving...": "ಉಳಿಸಲಾಗುತ್ತಿದೆ...",
  Cancel: "ರದ್ದುಮಾಡಿ",
  Close: "ಮುಚ್ಚಿ",
  Edit: "ಸಂಪಾದಿಸಿ",
  View: "ವೀಕ್ಷಿಸಿ",
  Activate: "ಸಕ್ರಿಯಗೊಳಿಸಿ",
  Deactivate: "ನಿಷ್ಕ್ರಿಯಗೊಳಿಸಿ",
  Delete: "ಅಳಿಸಿ",
  Confirm: "ದೃಢೀಕರಿಸಿ",
  Retry: "ಮತ್ತೆ ಪ್ರಯತ್ನಿಸಿ",
  Refresh: "ರಿಫ್ರೆಶ್ ಮಾಡಿ",
  "Go Back": "ಹಿಂದಕ್ಕೆ ಹೋಗಿ",
  "Back to Login": "ಲಾಗಿನ್‌ಗೆ ಹಿಂತಿರುಗಿ",
  "Go to Dashboard": "ಡ್ಯಾಶ್‌ಬೋರ್ಡ್‌ಗೆ ಹೋಗಿ",
  "Sign In": "ಸೈನ್ ಇನ್ ಮಾಡಿ",
  "Sign in": "ಸೈನ್ ಇನ್ ಮಾಡಿ",
  "Export CSV": "CSV ರಫ್ತು ಮಾಡಿ",
  "Export PDF": "PDF ರಫ್ತು ಮಾಡಿ",
  "Import CSV": "CSV ಆಮದು ಮಾಡಿ",
  "Download PDF": "PDF ಡೌನ್‌ಲೋಡ್ ಮಾಡಿ",
  Print: "ಮುದ್ರಿಸಿ",
  "Add Zone": "ವಲಯ ಸೇರಿಸಿ",
  "Add Meter": "ಮೀಟರ್ ಸೇರಿಸಿ",
  "Add Customer": "ಗ್ರಾಹಕರನ್ನು ಸೇರಿಸಿ",
  Previous: "ಹಿಂದಿನದು",
  Next: "ಮುಂದಿನದು",

  // Form Labels (Settings & Profile)
  "Data Retention Period (Days)": "ಡೇಟಾ ಉಳಿಸಿಕೊಳ್ಳುವ ಅವಧಿ (ದಿನಗಳು)",
  "Auto-Logout Timer (Minutes)": "ಸ್ವಯಂ ಲಾಗ್‌ಔಟ್ ಟೈಮರ್ (ನಿಮಿಷಗಳು)",
  "Audit Log Retention (Days)": "ಆಡಿಟ್ ಲಾಗ್ ಉಳಿಸಿಕೊಳ್ಳುವಿಕೆ (ದಿನಗಳು)",
  "Time Zone": "ಸಮಯ ವಲಯ",
  "Default Language": "ಡೀಫಾಲ್ಟ್ ಭಾಷೆ",
  Currency: "ಕರೆನ್ಸಿ",
  "Email Notifications": "ಇಮೇಲ್ ಸೂಚನೆಗಳು",
  "SMS Notifications": "SMS ಸೂಚನೆಗಳು",
  "High Consumption Threshold": "ಹೆಚ್ಚಿನ ಬಳಕೆಯ ಮಿತಿ",
  "Low Consumption Threshold": "ಕಡಿಮೆ ಬಳಕೆಯ ಮಿತಿ",

  // Empty, Loading & Error States
  "Loading...": "ಲೋಡ್ ಆಗುತ್ತಿದೆ...",
  "No records found": "ಯಾವುದೇ ದಾಖಲೆಗಳು ಕಂಡುಬಂದಿಲ್ಲ",
  "There are no items to display at this time.":
    "ಈ ಸಮಯದಲ್ಲಿ ಪ್ರದರ್ಶಿಸಲು ಯಾವುದೇ ಅಂಶಗಳಿಲ್ಲ.",
  "No critical alerts": "ಯಾವುದೇ ಗಂಭೀರ ಎಚ್ಚರಿಕೆಗಳಿಲ್ಲ",
  "There are no critical alerts reported across any zone.":
    "ಯಾವುದೇ ವಲಯದಲ್ಲಿ ಗಂಭೀರ ಎಚ್ಚರಿಕೆಗಳು ವರದಿಯಾಗಿಲ್ಲ.",
  "There are no recent critical alerts across the network.":
    "ನೆಟ್‌ವರ್ಕ್‌ನಲ್ಲಿ ಇತ್ತೀಚಿನ ಗಂಭೀರ ಎಚ್ಚರಿಕೆಗಳಿಲ್ಲ.",
  "No zone consumption data": "ವಲಯ ಬಳಕೆಯ ಡೇಟಾ ಇಲ್ಲ",
  "No consumption data available": "ಯಾವುದೇ ಬಳಕೆಯ ಡೇಟಾ ಲಭ್ಯವಿಲ್ಲ",
  "Unable to load dashboard data": "ಡ್ಯಾಶ್‌ಬೋರ್ಡ್ ಡೇಟಾವನ್ನು ಲೋಡ್ ಮಾಡಲು ಸಾಧ್ಯವಾಗಲಿಲ್ಲ",
  "Enterprise dashboard could not be loaded":
    "ಎಂಟರ್‌ಪ್ರೈಸ್ ಡ್ಯಾಶ್‌ಬೋರ್ಡ್ ಅನ್ನು ಲೋಡ್ ಮಾಡಲು ಸಾಧ್ಯವಾಗಲಿಲ್ಲ",

  // Auth Pages
  "Sign in to your account": "ನಿಮ್ಮ ಖಾತೆಗೆ ಸೈನ್ ಇನ್ ಮಾಡಿ",
  "Enter your electricity utility credentials below":
    "ಕೆಳಗೆ ನಿಮ್ಮ ವಿದ್ಯುತ್ ಯುಟಿಲಿಟಿ ವಿವರಗಳನ್ನು ನಮೂದಿಸಿ",
  "Forgot password?": "ಪಾಸ್‌ವರ್ಡ್ ಮರೆತಿರಾ?",
  "Remember me for 30 days": "30 ದಿನಗಳವರೆಗೆ ನನ್ನನ್ನು ನೆನಪಿಡಿ",
  "Remember me on this device": "ಈ ಸಾಧನದಲ್ಲಿ ನನ್ನನ್ನು ನೆನಪಿಡಿ",
  "Signing In...": "ಸೈನ್ ಇನ್ ಆಗುತ್ತಿದೆ...",
  "Reset password": "ಪಾಸ್‌ವರ್ಡ್ ಮರುಹೊಂದಿಸಿ",

  // Statuses
  Active: "ಸಕ್ರಿಯ",
  Deactivated: "ನಿಷ್ಕ್ರಿಯ",
  Pending: "ಬಾಕಿ ಇದೆ",
  Paid: "ಪಾವತಿಸಲಾಗಿದೆ",
  Unpaid: "ಪಾವತಿಸಿಲ್ಲ",
  Overdue: "ಅವಧಿ ಮೀರಿದೆ",
  Critical: "ಗಂಭೀರ",
  High: "ಹೆಚ್ಚು",
  Medium: "ಮಧ್ಯಮ",
  Low: "ಕಡಿಮೆ",
  Warning: "ಎಚ್ಚರಿಕೆ",
  Info: "ಮಾಹಿತಿ",
  Open: "ತೆರೆದಿದೆ",
  Acknowledged: "ಅಂಗೀಕರಿಸಲಾಗಿದೆ",
  Resolved: "ಪರಿಹರಿಸಲಾಗಿದೆ",
  Online: "ಆನ್‌ಲೈನ್",
  Offline: "ಆಫ್‌ಲೈನ್",
  Maintenance: "ನಿರ್ವಹಣೆ",
};

const KN_PHRASES_LOWER: Record<string, string> = Object.fromEntries(
  Object.entries(KN_PHRASES).map(([k, v]) => [k.toLowerCase(), v]),
);

export const HI_PHRASES: Record<string, string> = {
  "Meter Data Management System": "मीटर डेटा प्रबंधन प्रणाली",
  "Customer Portal": "ग्राहक पोर्टल",
  "Zone Administration": "ज़ोन प्रशासन",
  "Enterprise Administration": "एंटरप्राइज़ प्रशासन",
  "Enterprise Overview": "एंटरप्राइज़ अवलोकन",
  Enterprise: "एंटरप्राइज़",
  "Zone Admin": "ज़ोन एडमिन",
  "End-user": "उपयोगकर्ता",
  Consumer: "ग्राहक",
  Account: "खाता",

  Dashboard: "डैशबोर्ड",
  "End-user Dashboard": "उपयोगकर्ता डैशबोर्ड",
  "Zone Dashboard": "ज़ोन डैशबोर्ड",
  "Enterprise Dashboard": "एंटरप्राइज़ डैशबोर्ड",
  "Bills & Payments": "बिल और भुगतान",
  "Bill Details": "बिल विवरण",
  "Meter Data": "मीटर डेटा",
  "Meter Details": "मीटर विवरण",
  Alerts: "अलर्ट",
  "Profile & Settings": "प्रोफ़ाइल और सेटिंग्स",
  "Profile and Settings": "प्रोफ़ाइल और सेटिंग्स",
  "Zone Management": "ज़ोन प्रबंधन",
  "Zone Details": "ज़ोन विवरण",
  "Meter Management": "मीटर प्रबंधन",
  "User Management": "उपयोगकर्ता प्रबंधन",
  "User & Role Management": "उपयोगकर्ता और भूमिका प्रबंधन",
  "Reports & Analytics": "रिपोर्ट और विश्लेषण",
  "Audit Logs": "ऑडिट लॉग",
  "Zone Settings": "ज़ोन सेटिंग्स",
  "Enterprise Settings": "एंटरप्राइज़ सेटिंग्स",

  "Monitor distribution zones, smart meters, average consumption, and critical alerts.":
    "वितरण ज़ोन, स्मार्ट मीटर, औसत खपत और गंभीर अलर्ट की निगरानी करें।",
  "Configure organization-wide retention, policies, localisation, and notification defaults.":
    "संगठन-व्यापी डेटा प्रतिधारण, नीतियां, स्थानीयकरण और सूचना डिफ़ॉल्ट कॉन्फ़िगर करें।",
  "Manage your account details, password, and notification preferences.":
    "अपने खाते का विवरण, पासवर्ड और सूचना प्राथमिकताएं प्रबंधित करें।",

  "Total Zones": "कुल ज़ोन",
  "Total Meters": "कुल मीटर",
  "Active Meters": "सक्रिय मीटर",
  "Critical Alerts": "गंभीर अलर्ट",
  "Pending Alerts": "लंबित अलर्ट",
  "Total Users": "कुल उपयोगकर्ता",
  "Active Users": "सक्रिय उपयोगकर्ता",
  "Deactivated Users": "निष्क्रिय उपयोगकर्ता",
  "Current Consumption": "वर्तमान खपत",
  "Outstanding Balance": "बकाया राशि",
  "Current Bill": "वर्तमान बिल",
  "Average Consumption": "औसत खपत",
  "Network Average": "नेटवर्क औसत",
  "Data Retention": "डेटा प्रतिधारण",
  "Auto Logout": "स्वतः लॉगआउट",
  "Audit Log Retention": "ऑडिट लॉग प्रतिधारण",
  days: "दिन",
  minutes: "मिनट",
  "View details": "विवरण देखें",

  "Consumption by zone": "ज़ोन के अनुसार खपत",
  "Consumption by Zone": "ज़ोन के अनुसार खपत",
  "Consumption Heat-map": "खपत हीट-मैप",
  "Zone Map": "ज़ोन मानचित्र",
  "Recent Critical Alerts": "हाल के गंभीर अलर्ट",
  "Latest critical severity incidents across all distribution zones":
    "सभी वितरण ज़ोन में नवीनतम गंभीर घटनाएं",
  "Latest critical severity alerts across all distribution zones.":
    "सभी वितरण ज़ोन में नवीनतम गंभीर अलर्ट।",
  "Zone locations and current-month activity.":
    "ज़ोन स्थान और वर्तमान माह की गतिविधि।",
  "Consumption Trend": "खपत प्रवृत्ति",
  "Consumption Overview": "खपत अवलोकन",
  "User Status Breakdown": "उपयोगकर्ता स्थिति विवरण",
  "Meter Lifecycle": "मीटर जीवनचक्र",
  "Data Retention & Policies": "डेटा प्रतिधारण और नीतियां",
  Localisation: "स्थानीयकरण",
  "Notification Defaults": "सूचना डिफ़ॉल्ट",
  "View all alerts": "सभी अलर्ट देखें",
  "View All Alerts": "सभी अलर्ट देखें",
  "View all bills": "सभी बिल देखें",
  "View All Bills": "सभी बिल देखें",

  Zone: "ज़ोन",
  "Zone Name": "ज़ोन का नाम",
  Location: "स्थान",
  Meter: "मीटर",
  "Meter Number": "मीटर संख्या",
  Customer: "ग्राहक",
  Owner: "स्वामी",
  "Full Name": "पूरा नाम",
  Name: "नाम",
  Email: "ईमेल",
  "Email address": "ईमेल पता",
  Phone: "फ़ोन",
  Password: "पासवर्ड",
  "Current Password": "वर्तमान पासवर्ड",
  "New Password": "नया पासवर्ड",
  "Confirm Password": "पासवर्ड की पुष्टि करें",
  Role: "भूमिका",
  Status: "स्थिति",
  Severity: "गंभीरता",
  Title: "शीर्षक",
  Alert: "अलर्ट",
  Description: "विवरण",
  Created: "बनाया गया",
  Updated: "अपडेट किया गया",
  Period: "अवधि",
  Amount: "राशि",
  "Due Date": "देय तिथि",
  "Bill Month": "बिल माह",
  Consumption: "खपत",
  Reading: "रीडिंग",
  Timestamp: "समय",
  Actor: "उपयोगकर्ता",
  Action: "कार्रवाई",
  Resource: "संसाधन",
  Outcome: "परिणाम",
  Actions: "कार्रवाइयां",
  Meters: "मीटर",
  Users: "उपयोगकर्ता",
  Customers: "ग्राहक",
  "Tariff Category": "टैरिफ श्रेणी",
  "Last Reading": "अंतिम रीडिंग",

  Search: "खोजें",
  "Search records...": "रिकॉर्ड खोजें...",
  Filter: "फ़िल्टर",
  Save: "सहेजें",
  "Save Changes": "बदलाव सहेजें",
  "Save Settings": "सेटिंग्स सहेजें",
  "Saving...": "सहेजा जा रहा है...",
  Cancel: "रद्द करें",
  Close: "बंद करें",
  Edit: "संपादित करें",
  View: "देखें",
  Activate: "सक्रिय करें",
  Deactivate: "निष्क्रिय करें",
  Delete: "हटाएं",
  Confirm: "पुष्टि करें",
  Retry: "पुनः प्रयास करें",
  Refresh: "रीफ़्रेश करें",
  "Go Back": "वापस जाएं",
  "Back to Login": "लॉगिन पर वापस जाएं",
  "Go to Dashboard": "डैशबोर्ड पर जाएं",
  "Sign In": "साइन इन करें",
  "Sign in": "साइन इन करें",
  "Export CSV": "CSV निर्यात करें",
  "Export PDF": "PDF निर्यात करें",
  "Import CSV": "CSV आयात करें",
  "Download PDF": "PDF डाउनलोड करें",
  Print: "प्रिंट करें",
  "Add Zone": "ज़ोन जोड़ें",
  "Add Meter": "मीटर जोड़ें",
  "Add Customer": "ग्राहक जोड़ें",
  Previous: "पिछला",
  Next: "अगला",

  "Data Retention Period (Days)": "डेटा प्रतिधारण अवधि (दिन)",
  "Auto-Logout Timer (Minutes)": "स्वतः लॉगआउट टाइमर (मिनट)",
  "Audit Log Retention (Days)": "ऑडिट लॉग प्रतिधारण (दिन)",
  "Time Zone": "समय क्षेत्र",
  "Default Language": "डिफ़ॉल्ट भाषा",
  Currency: "मुद्रा",
  "Email Notifications": "ईमेल सूचनाएं",
  "SMS Notifications": "SMS सूचनाएं",
  "High Consumption Threshold": "उच्च खपत सीमा",
  "Low Consumption Threshold": "निम्न खपत सीमा",

  "Loading...": "लोड हो रहा है...",
  "No records found": "कोई रिकॉर्ड नहीं मिला",
  "There are no items to display at this time.":
    "इस समय प्रदर्शित करने के लिए कोई आइटम नहीं है।",
  "No critical alerts": "कोई गंभीर अलर्ट नहीं",
  "There are no critical alerts reported across any zone.":
    "किसी भी ज़ोन में कोई गंभीर अलर्ट रिपोर्ट नहीं किया गया है।",
  "There are no recent critical alerts across the network.":
    "नेटवर्क में कोई हालिया गंभीर अलर्ट नहीं है।",
  "No zone consumption data": "ज़ोन खपत डेटा नहीं है",
  "No consumption data available": "कोई खपत डेटा उपलब्ध नहीं है",
  "Unable to load dashboard data": "डैशबोर्ड डेटा लोड करने में असमर्थ",
  "Enterprise dashboard could not be loaded":
    "एंटरप्राइज़ डैशबोर्ड लोड नहीं किया जा सका",

  "Sign in to your account": "अपने खाते में साइन इन करें",
  "Enter your electricity utility credentials below":
    "नीचे अपने बिजली उपयोगिता क्रेडेंशियल दर्ज करें",
  "Forgot password?": "पासवर्ड भूल गए?",
  "Remember me for 30 days": "30 दिनों के लिए मुझे याद रखें",
  "Remember me on this device": "इस डिवाइस पर मुझे याद रखें",
  "Signing In...": "साइन इन हो रहा है...",
  "Reset password": "पासवर्ड रीसेट करें",

  Active: "सक्रिय",
  Deactivated: "निष्क्रिय",
  Pending: "लंबित",
  Paid: "भुगतान किया गया",
  Unpaid: "अवैतनिक",
  Overdue: "अतिदेय",
  Critical: "गंभीर",
  High: "उच्च",
  Medium: "मध्यम",
  Low: "कम",
  Warning: "चेतावनी",
  Info: "जानकारी",
  Open: "खुला",
  Acknowledged: "स्वीकृत",
  Resolved: "समाधान हो गया",
  Online: "ऑनलाइन",
  Offline: "ऑफ़लाइन",
  Maintenance: "रखरखाव",
};

const HI_PHRASES_LOWER: Record<string, string> = Object.fromEntries(
  Object.entries(HI_PHRASES).map(([k, v]) => [k.toLowerCase(), v]),
);

export function translatePhrase(text: string, language: string): string {
  const normalized = language.toLowerCase();
  const trimmed = text.trim();
  if (!trimmed) return text;

  if (normalized.startsWith("kn")) {
    return KN_PHRASES[trimmed] ?? KN_PHRASES_LOWER[trimmed.toLowerCase()] ?? text;
  }
  if (normalized.startsWith("hi")) {
    return HI_PHRASES[trimmed] ?? HI_PHRASES_LOWER[trimmed.toLowerCase()] ?? text;
  }
  return text;
}

export function translateNode(node: ReactNode, language: string): ReactNode {
  if (typeof node === "string") {
    return translatePhrase(node, language);
  }
  return node;
}

export function useUiTranslator() {
  const { i18n } = useTranslation();
  const lang = i18n.language || "en";
  return {
    lang,
    tr: (text: string) => translatePhrase(text, lang),
    trNode: (node: ReactNode) => translateNode(node, lang),
  };
}
