import { apiClient } from "../../../services/http";
import type {
  UpdateUserUiPreferencesRequest,
  UserUiPreferencesDto,
} from "../../../shared/types/api";

export async function getMyPreferences(): Promise<UserUiPreferencesDto> {
  const { data } = await apiClient.get<UserUiPreferencesDto>("/api/profile/preferences");
  return data;
}

export async function updateMyPreferences(
  payload: UpdateUserUiPreferencesRequest,
): Promise<UserUiPreferencesDto> {
  const { data } = await apiClient.put<UserUiPreferencesDto>(
    "/api/profile/preferences",
    payload,
  );
  return data;
}
