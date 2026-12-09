import { ROUTES } from "../../../app/routePaths";
import { apiClient } from "../../../services/http";
import type { UserRole } from "../../../shared/layout/navConfig";
import {
  isApiError,
  type AuthUserDto,
  type ClientConfigurationDto,
  type ForgotPasswordRequest,
  type ForgotPasswordResponse,
  type LoginRequest,
  type LoginResponse,
  type LogoutResponse,
  type MdmsRole,
  type PasswordActionResponse,
  type ResetPasswordRequest,
  type SessionActivityResponse,
} from "../../../shared/types/api";

export async function login(request: LoginRequest): Promise<LoginResponse> {
  const { data } = await apiClient.post<LoginResponse>("/api/auth/login", {
    email: request.email.trim(),
    password: request.password,
  });
  return data;
}

export async function getMe(): Promise<AuthUserDto> {
  const { data } = await apiClient.get<AuthUserDto>("/api/auth/me");
  return data;
}

export async function getClientConfiguration(): Promise<ClientConfigurationDto> {
  const { data } = await apiClient.get<ClientConfigurationDto>("/api/auth/context");
  return data;
}

export async function logout(): Promise<LogoutResponse> {
  const { data } = await apiClient.post<LogoutResponse>("/api/auth/logout");
  return data;
}

export async function recordActivity(): Promise<SessionActivityResponse> {
  const { data } = await apiClient.post<SessionActivityResponse>("/api/auth/activity");
  return data;
}

export async function forgotPassword(
  request: ForgotPasswordRequest,
): Promise<ForgotPasswordResponse> {
  const { data } = await apiClient.post<ForgotPasswordResponse>("/api/auth/forgot-password", {
    email: request.email.trim(),
    clientApp: request.clientApp ?? "react",
  });
  return data;
}

export async function resetPassword(
  request: ResetPasswordRequest,
): Promise<PasswordActionResponse> {
  const { data } = await apiClient.post<PasswordActionResponse>("/api/auth/reset-password", {
    token: request.token,
    newPassword: request.newPassword,
  });
  return data;
}

export async function setupPassword(
  request: ResetPasswordRequest,
): Promise<PasswordActionResponse> {
  const { data } = await apiClient.post<PasswordActionResponse>("/api/auth/setup-password", {
    token: request.token,
    newPassword: request.newPassword,
  });
  return data;
}

export function mapMdmsRoleToUserRole(role: MdmsRole): UserRole {
  switch (role) {
    case "EnterpriseAdmin":
      return "enterprise";
    case "ZoneAdmin":
      return "zone-admin";
    case "Consumer":
      return "end-user";
  }
}

export function getRoleHomePath(role: MdmsRole): string {
  switch (role) {
    case "EnterpriseAdmin":
      return ROUTES.ENTERPRISE.DASHBOARD;
    case "ZoneAdmin":
      return ROUTES.ZONE.DASHBOARD;
    case "Consumer":
      return ROUTES.USER.DASHBOARD;
  }
}

export function isSafeInternalPath(path: string | null | undefined): path is string {
  if (!path || typeof path !== "string") return false;
  if (!path.startsWith("/") || path.startsWith("//") || path.includes("\\")) {
    return false;
  }
  if (/^[a-zA-Z][a-zA-Z0-9+.-]*:/.test(path)) {
    return false;
  }
  if (path === ROUTES.LOGIN || path === ROUTES.ACCESS_DENIED || path === ROUTES.SESSION_EXPIRED) {
    return false;
  }
  return true;
}

export function formatAuthErrorMessage(error: unknown): string {
  if (!isApiError(error)) {
    return error instanceof Error ? error.message : "Unable to sign in. Please try again.";
  }

  if (error.isNetworkError) {
    return "Cannot reach the MDMS authentication server. Ensure the backend is running and try again.";
  }

  switch (error.errorCode) {
    case "invalid_credentials":
      return "Invalid email or password.";
    case "account_inactive":
      return "Your account is currently deactivated. Contact your administrator.";
    case "password_setup_required":
      return "Your account setup is incomplete. Use your account setup link to set a password.";
    case "invalid_role_assignment":
      return "Your account does not have a valid role assignment. Contact your administrator.";
    case "account_locked":
      return "Account temporarily locked due to multiple failed sign-in attempts. Try again in 15 minutes.";
    case "rate_limit_exceeded":
      return error.retryAfterSeconds
        ? `Too many sign-in attempts. Please wait ${error.retryAfterSeconds} seconds and try again.`
        : "Too many sign-in attempts. Please wait a moment and try again.";
    default:
      return error.message;
  }
}
