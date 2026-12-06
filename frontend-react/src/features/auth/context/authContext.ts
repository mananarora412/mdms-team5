import { createContext } from "react";
import type { UserRole } from "../../../shared/layout/navConfig";
import type { AuthUserDto, EntityId, LoginRequest } from "../../../shared/types/api";

export interface LoginInput extends LoginRequest {
  rememberMe?: boolean;
}

export interface AuthContextValue {
  user: AuthUserDto | null;
  role: UserRole | null;
  userId: EntityId | null;
  zoneId: EntityId | null;
  isAuthenticated: boolean;
  isInitializing: boolean;
  sessionError: string | null;
  login: (input: LoginInput) => Promise<AuthUserDto>;
  logout: () => Promise<void>;
  refreshSession: () => Promise<AuthUserDto | null>;
  replaceSession: (session: { accessToken: string; expiresAtUtc: string; user: AuthUserDto }) => void;
  clearSessionError: () => void;
}

export const AuthContext = createContext<AuthContextValue | undefined>(undefined);
