import { apiClient } from "../../../services/http";
import type { AuthUserDto } from "../../../shared/types/api";

export interface UserProfileDto extends AuthUserDto {
  phone: string | null;
  createdAt: string | null;
  updatedAt: string | null;
}

export interface UpdateProfileRequest {
  fullName: string;
  email: string;
  phone: string;
}

export interface NotificationPreferenceDto {
  preferenceId: number;
  userId: number;
  fullName: string;
  email: string;
  emailNotifications: boolean;
  smsNotifications: boolean;
  updatedAt: string | null;
}

export interface UpdateNotificationPreferenceRequest {
  emailNotifications: boolean;
  smsNotifications: boolean;
}

export interface ChangePasswordRequest {
  currentPassword: string;
  newPassword: string;
  confirmPassword: string;
}

export interface ChangePasswordResponse {
  message: string;
  accessToken: string;
  tokenType: string;
  expiresAtUtc: string;
  expiresInSeconds: number;
  user: AuthUserDto;
}

export async function getMyProfile(): Promise<UserProfileDto> {
  const { data } = await apiClient.get<UserProfileDto>("/api/profile");
  return data;
}

export async function updateMyProfile(request: UpdateProfileRequest): Promise<UserProfileDto> {
  const { data } = await apiClient.put<UserProfileDto>("/api/profile", request);
  return data;
}

export async function changeMyPassword(request: ChangePasswordRequest): Promise<ChangePasswordResponse> {
  const { data } = await apiClient.post<ChangePasswordResponse>("/api/profile/change-password", request);
  return data;
}

export async function getMyNotificationPreferences(): Promise<NotificationPreferenceDto> {
  const { data } = await apiClient.get<NotificationPreferenceDto>("/api/notifications/preferences");
  return data;
}

export async function updateMyNotificationPreferences(
  request: UpdateNotificationPreferenceRequest,
): Promise<NotificationPreferenceDto> {
  const { data } = await apiClient.put<NotificationPreferenceDto>("/api/notifications/preferences", request);
  return data;
}
