import i18n from "i18next";
import { initReactI18next } from "react-i18next";

import { enTranslations, hiTranslations, knTranslations } from "./translations";

export const LANGUAGE_STORAGE_KEY = "mdms-language";

export type LanguageCode = "EN" | "HI" | "KN";
export type I18nLanguage = "en" | "hi" | "kn";

export interface SupportedLanguageDefinition {
  code: LanguageCode;
  lng: I18nLanguage;
  intlLocale: string;
  nativeLabel: string;
}

export const SUPPORTED_LANGUAGES: readonly SupportedLanguageDefinition[] = [
  { code: "EN", lng: "en", intlLocale: "en-IN", nativeLabel: "English" },
  { code: "HI", lng: "hi", intlLocale: "hi-IN", nativeLabel: "हिन्दी" },
  { code: "KN", lng: "kn", intlLocale: "kn-IN", nativeLabel: "ಕನ್ನಡ" },
];

export function normalizeLanguageCode(raw: string | null | undefined): LanguageCode {
  const trimmed = raw?.trim().toUpperCase();
  if (trimmed === "KN" || trimmed === "KANNADA") {
    return "KN";
  }
  if (trimmed === "HI" || trimmed === "HINDI") {
    return "HI";
  }
  return "EN";
}

export function toI18nLanguage(codeOrLng: string | null | undefined): I18nLanguage {
  const normalized = normalizeLanguageCode(codeOrLng);
  return normalized === "KN" ? "kn" : normalized === "HI" ? "hi" : "en";
}

export function getIntlLocale(language?: string): string {
  const lng = toI18nLanguage(language ?? i18n.language);
  return SUPPORTED_LANGUAGES.find((item) => item.lng === lng)?.intlLocale ?? "en-IN";
}

function readInitialLanguage(): I18nLanguage {
  if (typeof window === "undefined") return "en";
  try {
    const stored = window.localStorage.getItem(LANGUAGE_STORAGE_KEY);
    return toI18nLanguage(stored);
  } catch {
    return "en";
  }
}

const initialLanguage = readInitialLanguage();
if (typeof document !== "undefined") {
  document.documentElement.lang = initialLanguage;
}

void i18n.use(initReactI18next).init({
  resources: {
    en: { translation: enTranslations },
    hi: { translation: hiTranslations },
    kn: { translation: knTranslations },
  },
  lng: initialLanguage,
  fallbackLng: "en",
  interpolation: {
    escapeValue: false,
  },
});

export function setClientLanguage(code: LanguageCode): void {
  const normalized = normalizeLanguageCode(code);
  const lng = toI18nLanguage(normalized);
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
