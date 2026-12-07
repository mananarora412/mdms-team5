import type { TFunction } from "i18next";

import i18n, { getIntlLocale } from "./i18n";

export function formatLocalizedNumber(
  value: number,
  options?: Intl.NumberFormatOptions,
  language?: string,
): string {
  return new Intl.NumberFormat(getIntlLocale(language), options).format(value);
}

export function formatLocalizedCurrency(
  amount: number,
  currency = "INR",
  language?: string,
): string {
  return new Intl.NumberFormat(getIntlLocale(language), {
    style: "currency",
    currency,
    maximumFractionDigits: 2,
  }).format(amount);
}

export function formatLocalizedDate(
  value: string | number | Date,
  options?: Intl.DateTimeFormatOptions,
  language?: string,
): string {
  const date = value instanceof Date ? value : new Date(value);
  if (Number.isNaN(date.getTime())) {
    return typeof value === "string" ? value : "—";
  }
  return new Intl.DateTimeFormat(
    getIntlLocale(language),
    options ?? { day: "2-digit", month: "short", year: "numeric" },
  ).format(date);
}

export function formatLocalizedDateTime(
  value: string | number | Date,
  options?: Intl.DateTimeFormatOptions,
  language?: string,
): string {
  const date = value instanceof Date ? value : new Date(value);
  if (Number.isNaN(date.getTime())) {
    return typeof value === "string" ? value : "—";
  }
  return new Intl.DateTimeFormat(
    getIntlLocale(language),
    options ?? {
      day: "2-digit",
      month: "short",
      year: "numeric",
      hour: "2-digit",
      minute: "2-digit",
    },
  ).format(date);
}

const STATUS_KEY_MAP: Record<string, string> = {
  active: "status.active",
  deactivated: "status.deactivated",
  inactive: "status.deactivated",
  pending: "status.pending",
  paid: "status.paid",
  unpaid: "status.unpaid",
  overdue: "status.overdue",
  critical: "status.critical",
  high: "status.high",
  medium: "status.medium",
  low: "status.low",
  warning: "status.warning",
  info: "status.info",
  open: "status.open",
  acknowledged: "status.acknowledged",
  resolved: "status.resolved",
  online: "status.online",
  offline: "status.offline",
  maintenance: "status.maintenance",
  success: "status.success",
  failed: "status.failed",
  failure: "status.failed",
};

export function translateStatusLabel(
  status: string,
  t: TFunction = i18n.t.bind(i18n),
): string {
  const normalized = status.trim().toLowerCase();
  const key = STATUS_KEY_MAP[normalized];
  if (!key) return status;
  return t(key, { defaultValue: status });
}
