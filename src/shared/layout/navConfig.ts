import {
  BarChart3,
  Bell,
  FileText,
  Gauge,
  LayoutGrid,
  Map,
  ScrollText,
  Settings,
  ShieldAlert,
  Users,
  type LucideIcon,
} from "lucide-react";

export type UserRole = "end-user" | "zone-admin" | "enterprise";

export interface NavItem {
  label: string;
  icon: LucideIcon;
  to: string;
  badge?: string;
}

export interface NavGroup {
  section: string;
  items: NavItem[];
}

export interface RoleProfile {
  name: string;
  title: string;
  initials: string;
}

export interface RoleMeta {
  label: string;
  subtitle: string;
  homePath: string;
  defaultProfile: RoleProfile;
}

export const ROLE_META: Record<UserRole, RoleMeta> = {
  "end-user": {
    label: "End-user",
    subtitle: "Customer Portal",
    homePath: "/user/dashboard",
    defaultProfile: {
      name: "Ananya Shetty",
      title: "Customer · MNG-4471-0932",
      initials: "AS",
    },
  },
  "zone-admin": {
    label: "Zone Admin",
    subtitle: "Zone Administration",
    homePath: "/zone/dashboard",
    defaultProfile: {
      name: "Vikram Pai",
      title: "Zone Admin · Mangalore",
      initials: "VP",
    },
  },
  enterprise: {
    label: "Enterprise",
    subtitle: "Enterprise Administration",
    homePath: "/enterprise/dashboard",
    defaultProfile: {
      name: "Rohan Kamath",
      title: "Enterprise Admin",
      initials: "RK",
    },
  },
};

export const ROLE_NAVIGATION: Record<UserRole, NavGroup[]> = {
  "end-user": [
    {
      section: "My account",
      items: [
        { label: "Dashboard", icon: LayoutGrid, to: "/user/dashboard" },
        { label: "Bills & Payments", icon: FileText, to: "/user/bills" },
        { label: "Meter Data", icon: Gauge, to: "/user/meter-data" },
        { label: "Alerts", icon: Bell, to: "/user/alerts", badge: "2" },
      ],
    },
  ],
  "zone-admin": [
    {
      section: "Operations",
      items: [
        { label: "Dashboard", icon: LayoutGrid, to: "/zone/dashboard" },
        { label: "Meter Management", icon: Gauge, to: "/zone/meters" },
        { label: "User Management", icon: Users, to: "/zone/users" },
      ],
    },
    {
      section: "Administration",
      items: [
        { label: "Reports & Analytics", icon: BarChart3, to: "/zone/reports" },
        { label: "Alerts", icon: ShieldAlert, to: "/zone/alerts", badge: "5" },
        { label: "Settings", icon: Settings, to: "/zone/settings" },
      ],
    },
  ],
  enterprise: [
    {
      section: "Operations",
      items: [
        { label: "Dashboard", icon: LayoutGrid, to: "/enterprise/dashboard" },
        { label: "Zone Management", icon: Map, to: "/enterprise/zones" },
        { label: "Meter Management", icon: Gauge, to: "/enterprise/meters" },
      ],
    },
    {
      section: "Administration",
      items: [
        { label: "User & Role Management", icon: Users, to: "/enterprise/users" },
        { label: "Reports & Analytics", icon: BarChart3, to: "/enterprise/reports" },
        { label: "Alerts", icon: ShieldAlert, to: "/enterprise/alerts", badge: "23" },
        { label: "Audit Logs", icon: ScrollText, to: "/enterprise/audit-logs" },
        { label: "Settings", icon: Settings, to: "/enterprise/settings" },
      ],
    },
  ],
};

export interface StaticNotification {
  title: string;
  meta: string;
  tone: string;
}

export const STATIC_NOTIFICATIONS: Record<UserRole, StaticNotification[]> = {
  "end-user": [
    { title: "November bill generated (₹2,486)", meta: "Billing · today", tone: "bg-primary" },
    { title: "Planned maintenance, 28 Nov 10:00–13:00", meta: "Mangalore Zone · yesterday", tone: "bg-warning" },
  ],
  "zone-admin": [
    { title: "High consumption alert on MNG-1042", meta: "Mangalore · 14 min ago", tone: "bg-destructive" },
    { title: "Inactive meter MNG-0881 (>24 h)", meta: "Mangalore · 1 h ago", tone: "bg-warning" },
    { title: "Monthly zone readings compiled", meta: "Mangalore · 3 h ago", tone: "bg-success" },
  ],
  enterprise: [
    { title: "Critical alert in Mangalore zone", meta: "Mangalore · 12 min ago", tone: "bg-destructive" },
    { title: "Abnormal reading frequency in Surathkal", meta: "Surathkal · 26 min ago", tone: "bg-destructive" },
    { title: "Monthly billing cycle ready", meta: "All zones · 1 h ago", tone: "bg-success" },
  ],
};

export const LANGUAGE_OPTIONS = [
  { code: "EN", label: "English" },
  { code: "HI", label: "Hindi" },
  { code: "KN", label: "Kannada" },
] as const;

export type LanguageCode = (typeof LANGUAGE_OPTIONS)[number]["code"];
