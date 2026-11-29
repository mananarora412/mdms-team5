import API from "../../../services/http";
import type { Zone, ZoneUser } from "../types/zone";

/**
 * Temporary Phase 1 default zone (Mangalore) matching db.json (`zoneId: 1`)
 * and `ROLE_META["zone-admin"]` in `navConfig.ts`.
 */
export const DEFAULT_ZONE_ID = 1;

export async function getZoneById(zoneId: number): Promise<Zone> {
  const response = await API.get<Zone[]>("/zones", {
    params: { zoneId },
  });
  const zone = response.data[0];
  if (!zone) {
    throw new Error(`Zone with zoneId=${zoneId} was not found.`);
  }
  return zone;
}

export async function getZoneAdmin(zoneId: number): Promise<ZoneUser> {
  const response = await API.get<ZoneUser[]>("/users", {
    params: { role: "ZoneAdmin", zoneId },
  });
  const admin = response.data[0];
  if (!admin) {
    throw new Error(`Zone Admin for zoneId=${zoneId} was not found.`);
  }
  return admin;
}
