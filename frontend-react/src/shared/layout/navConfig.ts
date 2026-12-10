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
      title: "Customer · MDMS-00021",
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
        { label: "Alerts", icon: Bell, to: "/user/alerts" },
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
        { label: "Alerts", icon: ShieldAlert, to: "/zone/alerts" },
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
        { label: "Billing Management", icon: FileText, to: "/enterprise/billing" },
      ],
    },
    {
      section: "Administration",
      items: [
        { label: "User & Role Management", icon: Users, to: "/enterprise/users" },
        { label: "Reports & Analytics", icon: BarChart3, to: "/enterprise/reports" },
        { label: "Alerts", icon: ShieldAlert, to: "/enterprise/alerts" },
        { label: "Audit Logs", icon: ScrollText, to: "/enterprise/audit-logs" },
        { label: "Settings", icon: Settings, to: "/enterprise/settings" },
      ],
    },
  ],
};

export const LANGUAGE_OPTIONS = [
  { code: "EN", label: "English" },
  { code: "HI", label: "Hindi" },
  { code: "KN", label: "Kannada" },
] as const;

export type LanguageCode = (typeof LANGUAGE_OPTIONS)[number]["code"];
