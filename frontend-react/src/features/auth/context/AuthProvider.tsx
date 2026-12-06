import { useCallback, useEffect, useMemo, useRef, useState, type ReactNode } from "react";
import { toast } from "sonner";
import { resetUnauthorizedState, setUnauthorizedHandler } from "../../../services/http";
import { isApiError, type AuthUserDto, type LoginResponse } from "../../../shared/types/api";
import * as authService from "../services/authService";
import {
  clearStoredSession,
  getStoredSession,
  isSessionExpired,
  replaceStoredSession,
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
  const expiryTimerRef = useRef<number | null>(null);

  const clearExpiryTimer = useCallback(() => {
    if (expiryTimerRef.current !== null) {
      window.clearTimeout(expiryTimerRef.current);
      expiryTimerRef.current = null;
    }
  }, []);

  const clearClientSession = useCallback(() => {
    clearExpiryTimer();
    clearStoredSession();
    setUser(null);
  }, [clearExpiryTimer]);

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
      setUser(currentUser);
      setSessionError(null);
      resetUnauthorizedState();
      scheduleExpiryTimer(stored.expiresAtUtc);
      return currentUser;
    } catch (error: unknown) {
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
  }, [clearClientSession, scheduleExpiryTimer]);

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
      .then((currentUser) => {
        if (!active) return;
        setUser(currentUser);
        setSessionError(null);
        resetUnauthorizedState();
        scheduleExpiryTimer(stored.expiresAtUtc);
      })
      .catch((error: unknown) => {
        if (!active) return;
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
  }, [clearClientSession, clearExpiryTimer, scheduleExpiryTimer]);

  useEffect(() => {
    setUnauthorizedHandler(() => {
      clearClientSession();
      setSessionError(null);
      toast.error("Your session expired or is no longer active. Please sign in again.");
    });
    return () => {
      setUnauthorizedHandler(null);
    };
  }, [clearClientSession]);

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
      resetUnauthorizedState();
      setUser(response.user);
      scheduleExpiryTimer(response.expiresAtUtc);
      return response.user;
    },
    [clearClientSession, scheduleExpiryTimer],
  );

  const logout = useCallback(async () => {
    clearClientSession();
    setSessionError(null);
    try {
      await authService.logout();
    } catch {
      // Stateless logout: local token/session cleanup is authoritative even if offline.
    }
  }, [clearClientSession]);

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
