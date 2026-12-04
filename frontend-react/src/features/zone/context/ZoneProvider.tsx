import { useCallback, useEffect, useMemo, useState, type ReactNode } from "react";
import { apiClient } from "../../../services/http";
import { isApiError } from "../../../shared/types/api";
import { useAuth } from "../../auth/context/useAuth";
import type { Zone, ZoneUser } from "../types/zone";
import { ZoneContext } from "./zoneContext";

export interface ZoneProviderProps {
  initialZoneId?: number;
  children: ReactNode;
}

export function ZoneProvider({
  initialZoneId,
  children,
}: ZoneProviderProps) {
  const { user } = useAuth();
  const effectiveZoneId = initialZoneId ?? user?.zoneId ?? 0;

  const [zone, setZone] = useState<Zone | null>(null);
  const [isFetching, setIsFetching] = useState<boolean>(Boolean(effectiveZoneId));
  const [error, setError] = useState<string | null>(null);
  const [reloadToken, setReloadToken] = useState<number>(0);

  const admin = useMemo<ZoneUser | null>(() => {
    if (!user) return null;
    return {
      userId: user.userId,
      zoneId: user.zoneId,
      fullName: user.fullName,
      email: user.email,
      phone: "",
      role: user.role,
      status: user.status,
      createdAt: "",
    };
  }, [user]);

  const refresh = useCallback(() => {
    if (!effectiveZoneId) return;
    setIsFetching(true);
    setError(null);
    setReloadToken((prev) => prev + 1);
  }, [effectiveZoneId]);

  useEffect(() => {
    let active = true;

    if (!effectiveZoneId) {
      return () => {
        active = false;
      };
    }

    apiClient
      .get<Zone>(`/api/zones/${effectiveZoneId}`)
      .then((response) => {
        if (!active) return;
        setZone(response.data);
        setError(null);
      })
      .catch((err: unknown) => {
        if (!active) return;
        const message = isApiError(err)
          ? err.message
          : err instanceof Error
            ? err.message
            : "Failed to load current zone context.";
        setError(message);
      })
      .finally(() => {
        if (!active) return;
        setIsFetching(false);
      });

    return () => {
      active = false;
    };
  }, [effectiveZoneId, reloadToken]);

  const resolvedZone = effectiveZoneId ? zone : null;
  const resolvedLoading = effectiveZoneId ? isFetching : false;
  const resolvedError = effectiveZoneId
    ? error
    : "Your account does not have an assigned zone.";

  return (
    <ZoneContext.Provider
      value={{
        zoneId: effectiveZoneId,
        zone: resolvedZone,
        admin,
        isLoading: resolvedLoading,
        error: resolvedError,
        refresh,
      }}
    >
      {children}
    </ZoneContext.Provider>
  );
}
