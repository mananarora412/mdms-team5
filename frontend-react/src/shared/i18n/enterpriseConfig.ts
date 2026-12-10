import type { ClientConfigurationDto } from "../types/api";

const DEFAULTS: ClientConfigurationDto = {
  autoLogoutMinutes: 15,
  timeZone: "Asia/Kolkata",
  currency: "INR",
  dateFormat: "dd/MM/yyyy",
  defaultLanguage: "English",
};

let current = DEFAULTS;
const listeners = new Set<() => void>();
const changed = () => listeners.forEach((listener) => listener());
if (typeof window !== "undefined") {
  window.addEventListener("storage", (event) => {
    if (event.key === "mdms.auth.session") return;
    if (event.key === "mdms.enterprise.config" && event.newValue) {
      try { current = { ...DEFAULTS, ...(JSON.parse(event.newValue) as Partial<ClientConfigurationDto>) }; }
      catch { current = DEFAULTS; }
      changed();
    }
  });
}

export function getEnterpriseConfig(): ClientConfigurationDto {
  return current;
}

export function setEnterpriseConfig(config: ClientConfigurationDto | null): void {
  current = config ?? DEFAULTS;
  try {
    if (config) window.localStorage.setItem("mdms.enterprise.config", JSON.stringify(current));
    else window.localStorage.removeItem("mdms.enterprise.config");
  } catch { /* Configuration remains available in memory. */ }
  changed();
}

export function subscribeEnterpriseConfig(listener: () => void): () => void {
  listeners.add(listener);
  return () => listeners.delete(listener);
}

export function resolveEnterpriseTimeZone(): string {
  const candidate = current.timeZone || DEFAULTS.timeZone;
  try {
    new Intl.DateTimeFormat("en", { timeZone: candidate });
    return candidate;
  } catch {
    return DEFAULTS.timeZone;
  }
}

export function enterpriseDateOptions(
  options?: Intl.DateTimeFormatOptions,
): Intl.DateTimeFormatOptions {
  const format = current.dateFormat;
  const pattern = format === "MM/dd/yyyy" ? "mdy" : format === "yyyy-MM-dd" ? "ymd" : "dmy";
  const defaults: Intl.DateTimeFormatOptions = pattern === "ymd"
    ? { year: "numeric", month: "2-digit", day: "2-digit" }
    : pattern === "mdy"
      ? { month: "2-digit", day: "2-digit", year: "numeric" }
      : { day: "2-digit", month: "2-digit", year: "numeric" };
  // Intl forbids combining dateStyle/timeStyle with individual date or time
  // fields. Let explicit styles replace the enterprise pattern defaults.
  if (options?.dateStyle || options?.timeStyle) {
    return { ...options, timeZone: options.timeZone ?? resolveEnterpriseTimeZone() };
  }
  return { ...defaults, ...options, timeZone: options?.timeZone ?? resolveEnterpriseTimeZone() };
}
