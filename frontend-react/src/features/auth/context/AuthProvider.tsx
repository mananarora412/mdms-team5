import { useCallback, useEffect, useMemo, useRef, useState, type ReactNode } from "react";
import { toast } from "sonner";
import { ROUTES } from "../../../app/routePaths";
import { resetUnauthorizedState, setUnauthorizedHandler } from "../../../services/http";
import { LANGUAGE_STORAGE_KEY, setClientLanguage } from "../../../shared/i18n/i18n";
import { getEnterpriseConfig, setEnterpriseConfig, subscribeEnterpriseConfig } from "../../../shared/i18n/enterpriseConfig";
import { useTheme } from "../../../shared/theme";
import { isApiError, type AuthUserDto, type LoginResponse } from "../../../shared/types/api";
import * as authService from "../services/authService";
import {
  clearStoredSession,
  getLastActivityAtMs,
  getStoredSession,
  isSessionExpired,
  replaceStoredSession,
  setLastActivityAtMs,
  setStoredSession,
} from "../services/authStorage";
import { AuthContext, type AuthContextValue, type LoginInput } from "./authContext";

export interface AuthProviderProps {
  children: ReactNode;
}

export function AuthProvider({ children }: AuthProviderProps) {
  const [user, setUser] = useState<AuthUserDto | null>(null);
  const [isInitializing, setIsInitializing] = useState<boolean>(true);
  const [sessionError, setSessionError] = useState<string | null>(null);
  const [enterpriseTimeoutMinutes, setEnterpriseTimeoutMinutes] = useState(() => getEnterpriseConfig().autoLogoutMinutes);
  const { setTheme } = useTheme();
  const expiryTimerRef = useRef<number | null>(null);
  const inactivityTimerRef = useRef<number | null>(null);
  const lastActivitySyncRef = useRef<number>(0);

  useEffect(() => subscribeEnterpriseConfig(() => {
    setEnterpriseTimeoutMinutes(getEnterpriseConfig().autoLogoutMinutes);
  }), []);

  const applyUserPreferences = useCallback(
    (authUser: AuthUserDto) => {
      if (authUser.preferredTheme === "light" || authUser.preferredTheme === "dark") {
        setTheme(authUser.preferredTheme);
      }
      setClientLanguage(
        authUser.preferredLanguage === "KN"
          ? "KN"
          : authUser.preferredLanguage === "HI"
            ? "HI"
            : "EN",
      );
    },
    [setTheme],
  );

  const resetUserScopedPreferences = useCallback(() => {
    try {
      window.localStorage.removeItem(LANGUAGE_STORAGE_KEY);
    } catch {
      // Ignore storage errors.
    }
    setClientLanguage("EN");
  }, []);

  const clearExpiryTimer = useCallback(() => {
    if (expiryTimerRef.current !== null) {
      window.clearTimeout(expiryTimerRef.current);
      expiryTimerRef.current = null;
    }
  }, []);

  const clearInactivityTimer = useCallback(() => {
    if (inactivityTimerRef.current !== null) {
      window.clearTimeout(inactivityTimerRef.current);
      inactivityTimerRef.current = null;
    }
  }, []);

  const clearClientSession = useCallback(() => {
    clearExpiryTimer();
    clearInactivityTimer();
    clearStoredSession();
    setEnterpriseConfig(null);
    setUser(null);
  }, [clearExpiryTimer, clearInactivityTimer]);

  const expireSession = useCallback(() => {
    clearClientSession();
    setSessionError(null);
    if (window.location.pathname !== ROUTES.SESSION_EXPIRED) {
      window.location.replace(ROUTES.SESSION_EXPIRED);
    }
  }, [clearClientSession]);

  const scheduleExpiryTimer = useCallback(
    (expiresAtUtc: string) => {
      clearExpiryTimer();
      const remainingMs = Date.parse(expiresAtUtc) - Date.now();
      if (!Number.isFinite(remainingMs) || remainingMs <= 0) {
        clearClientSession();
        return;
      }
      // Cap setTimeout delay to 2^31 - 1 ms (~24.8 days) to avoid browser overflow.
      const safeDelayMs = Math.min(remainingMs, 2_147_483_647);
      expiryTimerRef.current = window.setTimeout(() => {
        clearClientSession();
        toast.error("Your session has expired. Please sign in again.");
      }, safeDelayMs);
    },
    [clearClientSession, clearExpiryTimer],
  );

  const refreshSession = useCallback(async (): Promise<AuthUserDto | null> => {
    const stored = getStoredSession();
    if (!stored || isSessionExpired(stored.expiresAtUtc)) {
      clearClientSession();
      setSessionError(null);
      return null;
    }

    try {
      const currentUser = await authService.getMe();
      setEnterpriseConfig(await authService.getClientConfiguration());
      setUser(currentUser);
      applyUserPreferences(currentUser);
      setSessionError(null);
      resetUnauthorizedState();
      scheduleExpiryTimer(stored.expiresAtUtc);
      return currentUser;
    } catch (error: unknown) {
      setEnterpriseConfig(null);
      if (isApiError(error) && (error.status === 401 || error.status === 403)) {
        clearClientSession();
        setSessionError(null);
        return null;
      }
      setUser(null);
      setSessionError(
        isApiError(error)
          ? error.message
          : "Unable to verify your session. Please try again.",
      );
      return null;
    }
  }, [applyUserPreferences, clearClientSession, scheduleExpiryTimer]);

  useEffect(() => {
    let active = true;
    const stored = getStoredSession();
    if (!stored || isSessionExpired(stored.expiresAtUtc)) {
      clearStoredSession();
      Promise.resolve().then(() => {
        if (active) {
          setIsInitializing(false);
        }
      });
      return () => {
        active = false;
        clearExpiryTimer();
      };
    }

    authService
      .getMe()
      .then(async (currentUser) => {
        if (!active) return;
        setEnterpriseConfig(await authService.getClientConfiguration());
        if (!active) return;
        setUser(currentUser);
        applyUserPreferences(currentUser);
        setSessionError(null);
        resetUnauthorizedState();
        scheduleExpiryTimer(stored.expiresAtUtc);
      })
      .catch((error: unknown) => {
        if (!active) return;
        setEnterpriseConfig(null);
        if (isApiError(error) && (error.status === 401 || error.status === 403)) {
          clearClientSession();
          setSessionError(null);
          return;
        }
        setUser(null);
        setSessionError(
          isApiError(error)
            ? error.message
            : "Unable to verify your session. Please try again.",
        );
      })
      .finally(() => {
        if (active) {
          setIsInitializing(false);
        }
      });

    return () => {
      active = false;
      clearExpiryTimer();
    };
  }, [applyUserPreferences, clearClientSession, clearExpiryTimer, scheduleExpiryTimer]);

  useEffect(() => {
    setUnauthorizedHandler((error) => {
      if (error.errorCode === "session_expired") {
        expireSession();
        return;
      }
      clearClientSession();
      setSessionError(null);
      toast.error("Your session expired or is no longer active. Please sign in again.");
    });
    return () => {
      setUnauthorizedHandler(null);
    };
  }, [clearClientSession, expireSession]);

  useEffect(() => {
    const timeoutMinutes = user ? enterpriseTimeoutMinutes : 0;
    if (!user || timeoutMinutes <= 0) {
      clearInactivityTimer();
      return;
    }

    const timeoutMs = timeoutMinutes * 60_000;
    const activityEvents = ["pointerdown", "keydown", "scroll", "touchstart"] as const;

    const scheduleInactivity = (remainingMs: number) => {
      clearInactivityTimer();
      const safeDelayMs = Math.min(Math.max(remainingMs, 0), 2_147_483_647);
      inactivityTimerRef.current = window.setTimeout(() => {
        expireSession();
      }, safeDelayMs);
    };

    const existingLastActivity = getLastActivityAtMs();
    if (existingLastActivity !== null) {
      const elapsed = Date.now() - existingLastActivity;
      if (elapsed >= timeoutMs) {
        scheduleInactivity(0);
        return;
      }
      scheduleInactivity(timeoutMs - elapsed);
    } else {
      const now = Date.now();
      setLastActivityAtMs(now);
      scheduleInactivity(timeoutMs);
    }

    const handleUserActivity = () => {
      const now = Date.now();
      const recorded = getLastActivityAtMs();
      if (recorded !== null && now - recorded >= timeoutMs) {
        expireSession();
        return;
      }
      setLastActivityAtMs(now);
      scheduleInactivity(timeoutMs);

      if (now - lastActivitySyncRef.current >= 30_000) {
        lastActivitySyncRef.current = now;
        void authService.recordActivity().catch(() => {
          // 401 session_expired is handled by the global interceptor.
        });
      }
    };

    const onSharedActivity = (event: StorageEvent) => {
      if (event.key !== "mdms.auth.lastActivityMs" || !event.newValue) return;
      const shared = Number(event.newValue);
      if (!Number.isFinite(shared)) return;
      const elapsed = Date.now() - shared;
      if (elapsed >= timeoutMs) expireSession();
      else scheduleInactivity(timeoutMs - elapsed);
    };

    const handleVisibilityChange = () => {
      if (document.hidden) return;
      const recorded = getLastActivityAtMs();
      if (recorded !== null && Date.now() - recorded >= timeoutMs) {
        expireSession();
      }
    };

    for (const evt of activityEvents) {
      window.addEventListener(evt, handleUserActivity, { passive: true });
    }
    window.addEventListener("storage", onSharedActivity);
    document.addEventListener("visibilitychange", handleVisibilityChange);

    return () => {
      clearInactivityTimer();
      for (const evt of activityEvents) {
        window.removeEventListener(evt, handleUserActivity);
      }
      window.removeEventListener("storage", onSharedActivity);
      document.removeEventListener("visibilitychange", handleVisibilityChange);
    };
  }, [user, enterpriseTimeoutMinutes, clearInactivityTimer, expireSession]);

  const login = useCallback(
    async ({ email, password, rememberMe = false }: LoginInput): Promise<AuthUserDto> => {
      // Clear any prior user session before establishing a new one to prevent data leakage.
      clearClientSession();
      setSessionError(null);

      const response = await authService.login({ email, password });
      setStoredSession(
        {
          accessToken: response.accessToken,
          expiresAtUtc: response.expiresAtUtc,
        },
        rememberMe,
      );
      setLastActivityAtMs(Date.now());
      lastActivitySyncRef.current = Date.now();
      setEnterpriseConfig(await authService.getClientConfiguration());
      resetUnauthorizedState();
      setUser(response.user);
      applyUserPreferences(response.user);
      scheduleExpiryTimer(response.expiresAtUtc);
      return response.user;
    },
    [applyUserPreferences, clearClientSession, scheduleExpiryTimer],
  );

  const logout = useCallback(async () => {
    clearClientSession();
    resetUserScopedPreferences();
    setSessionError(null);
    try {
      await authService.logout();
    } catch {
      // Stateless logout: local token/session cleanup is authoritative even if offline.
    }
  }, [clearClientSession, resetUserScopedPreferences]);

  const replaceSession = useCallback((session: Pick<LoginResponse, "accessToken" | "expiresAtUtc" | "user">) => {
    replaceStoredSession({ accessToken: session.accessToken, expiresAtUtc: session.expiresAtUtc });
    setUser(session.user);
    setSessionError(null);
    resetUnauthorizedState();
    scheduleExpiryTimer(session.expiresAtUtc);
  }, [scheduleExpiryTimer]);

  const clearSessionError = useCallback(() => {
    setSessionError(null);
  }, []);

  const value = useMemo<AuthContextValue>(() => {
    return {
      user,
      role: user ? authService.mapMdmsRoleToUserRole(user.role) : null,
      userId: user?.userId ?? null,
      zoneId: user?.zoneId ?? null,
      isAuthenticated: user !== null,
      isInitializing,
      sessionError,
      login,
      logout,
      refreshSession,
      replaceSession,
      clearSessionError,
    };
  }, [user, isInitializing, sessionError, login, logout, refreshSession, replaceSession, clearSessionError]);

  return <AuthContext.Provider value={value}>{children}</AuthContext.Provider>;
}
