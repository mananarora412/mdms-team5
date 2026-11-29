import { useCallback, useEffect, useState, type ReactNode } from "react";
import { ZoneContext } from "./zoneContext";
import { DEFAULT_ZONE_ID, getZoneAdmin, getZoneById } from "../services/zoneService";
import type { Zone, ZoneUser } from "../types/zone";

export interface ZoneProviderProps {
  initialZoneId?: number;
  children: ReactNode;
}

export function ZoneProvider({
  initialZoneId = DEFAULT_ZONE_ID,
  children,
}: ZoneProviderProps) {
  const [zone, setZone] = useState<Zone | null>(null);
  const [admin, setAdmin] = useState<ZoneUser | null>(null);
  const [isLoading, setIsLoading] = useState<boolean>(true);
  const [error, setError] = useState<string | null>(null);
  const [reloadToken, setReloadToken] = useState<number>(0);

  const refresh = useCallback(() => {
    setIsLoading(true);
    setError(null);
    setReloadToken((prev) => prev + 1);
  }, []);

  useEffect(() => {
    let active = true;

    Promise.all([getZoneById(initialZoneId), getZoneAdmin(initialZoneId)])
      .then(([zoneData, adminData]) => {
        if (!active) return;
        setZone(zoneData);
        setAdmin(adminData);
      })
      .catch((err: unknown) => {
        if (!active) return;
        const message =
          err instanceof Error ? err.message : "Failed to load current zone context.";
        setError(message);
      })
      .finally(() => {
        if (!active) return;
        setIsLoading(false);
      });

    return () => {
      active = false;
    };
  }, [initialZoneId, reloadToken]);

  return (
    <ZoneContext.Provider
      value={{
        zoneId: admin?.zoneId ?? zone?.zoneId ?? initialZoneId,
        zone,
        admin,
        isLoading,
        error,
        refresh,
      }}
    >
      {children}
    </ZoneContext.Provider>
  );
}
