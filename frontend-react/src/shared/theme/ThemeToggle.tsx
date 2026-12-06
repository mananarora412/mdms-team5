import { Moon, Sun } from "lucide-react";
import { useTranslation } from "react-i18next";

import { getStoredAccessToken } from "../../features/auth/services/authStorage";
import { updateMyPreferences } from "../../features/auth/services/preferencesService";
import { cn } from "../utils/cn";
import { useTheme } from "./themeContext";

/** Two-position pill. Visual state is driven by the `.dark` class, so it never flashes. */
export function ThemeToggle({ className }: { className?: string }) {
  const { theme, toggleTheme } = useTheme();
  const { t } = useTranslation();

  const handleToggle = () => {
    const next = theme === "dark" ? "light" : "dark";
    toggleTheme();
    if (getStoredAccessToken()) {
      void updateMyPreferences({ preferredTheme: next }).catch(() => {
        // Non-blocking: local UI theme still updates immediately.
      });
    }
  };

  return (
    <button
      type="button"
      role="switch"
      aria-checked={theme === "dark"}
      aria-label={t("header.toggleDarkTheme")}
      onClick={handleToggle}
      className={cn(
        "relative inline-flex h-8 w-[60px] shrink-0 cursor-pointer items-center rounded-full border border-border bg-muted p-0.5 transition-soft hover:border-border-strong focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-ring",
        className,
      )}
    >
      <span
        aria-hidden
        data-theme-toggle-thumb
        className="absolute left-0.5 top-0.5 size-[26px] rounded-full bg-card shadow-card ring-1 ring-border transition-transform duration-200 ease-out-soft dark:translate-x-7"
      />
      <span className="relative z-[1] grid size-[26px] place-items-center text-foreground transition-soft dark:text-subtle-foreground">
        <Sun className="size-3.5" strokeWidth={1.9} />
      </span>
      <span className="relative z-[1] grid size-[26px] place-items-center text-subtle-foreground transition-soft dark:text-foreground">
        <Moon className="size-3.5" strokeWidth={1.9} />
      </span>
    </button>
  );
}
