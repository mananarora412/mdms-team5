import i18n from "i18next";
import { initReactI18next } from "react-i18next";

import { enTranslations, hiTranslations, knTranslations } from "./translations";

export const LANGUAGE_STORAGE_KEY = "mdms-language";

export function normalizeLanguageCode(raw: string | null | undefined): "EN" | "HI" | "KN" {
  const trimmed = raw?.trim().toUpperCase();
  if (trimmed === "KN" || trimmed === "KANNADA") {
    return "KN";
  }
  if (trimmed === "HI" || trimmed === "HINDI") {
    return "HI";
  }
  return "EN";
}

function readInitialLanguage(): "en" | "hi" | "kn" {
  if (typeof window === "undefined") return "en";
  try {
    const stored = window.localStorage.getItem(LANGUAGE_STORAGE_KEY);
    const code = normalizeLanguageCode(stored);
    return code === "KN" ? "kn" : code === "HI" ? "hi" : "en";
  } catch {
    return "en";
  }
}

void i18n.use(initReactI18next).init({
  resources: {
    en: { translation: enTranslations },
    hi: { translation: hiTranslations },
    kn: { translation: knTranslations },
  },
  lng: readInitialLanguage(),
  fallbackLng: "en",
  interpolation: {
    escapeValue: false,
  },
});

export function setClientLanguage(code: "EN" | "HI" | "KN"): void {
  const normalized = normalizeLanguageCode(code);
  const lng = normalized === "KN" ? "kn" : normalized === "HI" ? "hi" : "en";
  void i18n.changeLanguage(lng);
  if (typeof window !== "undefined") {
    try {
      window.localStorage.setItem(LANGUAGE_STORAGE_KEY, normalized);
      document.documentElement.lang = lng;
    } catch {
      // Ignore storage errors.
    }
  }
}

export default i18n;
