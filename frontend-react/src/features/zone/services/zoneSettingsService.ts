import API from "../../../services/http";
import type { ZoneSettings } from "../types/zone";

/**
 * Fetches the zone-level alert threshold and notification settings
 * for the specified `zoneId` from JSON Server (`GET /zoneSettings?zoneId=...`).
 */
export async function getZoneSettings(
  zoneId: number,
): Promise<ZoneSettings | null> {
  const response = await API.get<ZoneSettings[]>("/zoneSettings", {
    params: { zoneId },
  });
  return response.data[0] ?? null;
}
