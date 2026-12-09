import { formatLocalizedCurrency, formatLocalizedDate } from "../../shared/i18n/format";

export const formatCurrency = (amount: number, currency = "INR") =>
  formatLocalizedCurrency(amount, currency || "INR");

export const formatDate = (value: string, options?: Intl.DateTimeFormatOptions) =>
  formatLocalizedDate(value, options);

export const formatMonth = (value: string) =>
  formatLocalizedDate(value, { month: "long", year: "numeric" });
