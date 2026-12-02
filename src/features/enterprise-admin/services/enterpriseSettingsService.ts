import API from "../../../services/http";
import type { EnterpriseSettingsData } from "../types/EnterpriseSettings";

export async function getEnterpriseSettings() {
  const { data } = await API.get<
    EnterpriseSettingsData | EnterpriseSettingsData[]
  >("/enterpriseSettings");
  return data;
}

export async function updateEnterpriseSettings(
  id: string,
  payload: Record<string, unknown>,
) {
  const { data } = await API.patch<EnterpriseSettingsData>(
    `/enterpriseSettings/${id}`,
    payload,
  );
  return data;
}
