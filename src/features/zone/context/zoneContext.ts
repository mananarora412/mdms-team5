import { createContext, useContext } from "react";
import type { Zone, ZoneUser } from "../types/zone";

export interface ZoneContextValue {
  zoneId: number;
  zone: Zone | null;
  admin: ZoneUser | null;
  isLoading: boolean;
  error: string | null;
  refresh: () => void;
}

export const ZoneContext = createContext<ZoneContextValue | undefined>(undefined);

export function useZone(): ZoneContextValue {
  const context = useContext(ZoneContext);
  if (!context) {
    throw new Error("useZone must be used within a ZoneProvider.");
  }
  return context;
}
