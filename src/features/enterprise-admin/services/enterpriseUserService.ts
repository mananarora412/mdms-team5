import type { User, Zone } from "../types/EnterpriseUsers";
import { getUsers, getZones } from "./enterpriseAdminService";

export async function getEnterpriseUsersData() {
  const [users, zones] = await Promise.all([
    getUsers<User>(),
    getZones<Zone>(),
  ]);

  return { users, zones };
}
