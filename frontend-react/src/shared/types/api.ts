/**
 * Shared MDMS backend API contracts, error shapes, and pagination adapters.
 * Matches backend DTOs in `MDMS.Application/DTOs/` and `docs/API_CONTRACTS.md`.
 */

/** Standard 32-bit integer primary/foreign key used by backend entities. */
export type EntityId = number;

/** 64-bit integer primary key used by high-volume backend entities (readings, audit logs, bill days). */
export type LongEntityId = number;

/** Authoritative ASP.NET Core Identity roles in MDMS. */
export type MdmsRole = "EnterpriseAdmin" | "ZoneAdmin" | "Consumer";

/** Business lifecycle status for MDMS user accounts. */
export type AccountStatus = "Active" | "Deactivated" | "Pending";

export interface AuthUserDto {
  userId: EntityId;
  fullName: string;
  email: string;
  role: MdmsRole;
  zoneId: EntityId | null;
  zoneName: string | null;
  status: AccountStatus | string;
  autoLogoutMinutes?: number | null;
  preferredTheme?: "light" | "dark" | null;
  preferredLanguage?: "EN" | "HI" | "KN" | null;
  /** Authoritative effective role grants returned by /api/auth/me. Missing data is treated as denied. */
  effectivePermissions?: Readonly<Record<string, boolean>> | null;
}

export interface SessionActivityResponse {
  lastActivityAtUtc: string;
  autoLogoutMinutes: number | null;
}

export interface ClientConfigurationDto {
  autoLogoutMinutes: number;
  timeZone: string;
  currency: string;
  dateFormat: "dd/MM/yyyy" | "MM/dd/yyyy" | "yyyy-MM-dd" | string;
  defaultLanguage: string;
}

export interface UserUiPreferencesDto {
  userId: EntityId;
  preferredTheme: "light" | "dark" | null;
  preferredLanguage: "EN" | "HI" | "KN" | null;
  effectiveLanguage: "EN" | "HI" | "KN";
  enterpriseDefaultLanguage: string | null;
  autoLogoutMinutes: number | null;
  updatedAt: string | null;
}

export interface UpdateUserUiPreferencesRequest {
  preferredTheme?: "light" | "dark" | null;
  preferredLanguage?: "EN" | "HI" | "KN" | null;
}

export interface LoginRequest {
  email: string;
  password: string;
}

export interface LoginResponse {
  accessToken: string;
  tokenType: "Bearer" | string;
  expiresAtUtc: string;
  expiresInSeconds: number;
  user: AuthUserDto;
}

export interface LogoutResponse {
  message: string;
}

export interface ForgotPasswordRequest {
  email: string;
  clientApp?: "react" | "razor";
}

export interface ForgotPasswordResponse {
  message: string;
}

export interface ResetPasswordRequest {
  token: string;
  newPassword: string;
}

export interface PasswordActionResponse {
  message: string;
}

export interface ProblemDetails {
  type?: string;
  title?: string;
  status?: number;
  detail?: string;
  instance?: string;
  errorCode?: string;
  traceId?: string;
  [key: string]: unknown;
}

export interface ValidationProblemDetails extends ProblemDetails {
  errors?: Record<string, string[]>;
}

export type SortDirection = "asc" | "desc";

export interface PagedQuery {
  page?: number;
  pageSize?: number;
  search?: string;
  sortBy?: string;
  sortDir?: SortDirection;
}

export interface PagedResult<T> {
  items: T[];
  page: number;
  pageSize: number;
  totalCount: number;
  totalPages: number;
  hasPrevious: boolean;
  hasNext: boolean;
}

/**
 * Adapter shape compatible with the shared `DataTable` component
 * (`rows`, `currentPage`, `pageSize`, `totalRecords`).
 */
export interface DataTablePage<T> {
  rows: T[];
  currentPage: number;
  pageSize: number;
  totalRecords: number;
  totalPages: number;
  hasPrevious: boolean;
  hasNext: boolean;
}

export function toDataTablePage<T>(paged: PagedResult<T>): DataTablePage<T> {
  return {
    rows: paged.items,
    currentPage: paged.page,
    pageSize: paged.pageSize,
    totalRecords: paged.totalCount,
    totalPages: paged.totalPages,
    hasPrevious: paged.hasPrevious,
    hasNext: paged.hasNext,
  };
}

/**
 * Strips empty/undefined query fields before sending `PagedQuery` params via Axios.
 */
export function toPagedQueryParams<T extends PagedQuery>(query: T): Record<string, string | number | boolean> {
  const params: Record<string, string | number | boolean> = {};
  for (const [key, value] of Object.entries(query)) {
    if (value === undefined || value === null) continue;
    if (typeof value === "string") {
      const trimmed = value.trim();
      if (!trimmed) continue;
      params[key] = trimmed;
      continue;
    }
    params[key] = value as number | boolean;
  }
  return params;
}

/**
 * Normalized API error thrown by `apiClient` response interceptors.
 */
export class ApiError extends Error {
  readonly status: number | null;
  readonly errorCode?: string;
  readonly title?: string;
  readonly detail?: string;
  readonly fieldErrors: Record<string, string[]>;
  readonly retryAfterSeconds?: number;
  readonly isNetworkError: boolean;
  readonly traceId?: string;

  constructor(options: {
    message: string;
    status: number | null;
    errorCode?: string;
    title?: string;
    detail?: string;
    fieldErrors?: Record<string, string[]>;
    retryAfterSeconds?: number;
    isNetworkError?: boolean;
    traceId?: string;
  }) {
    super(options.message);
    this.name = "ApiError";
    this.status = options.status;
    this.errorCode = options.errorCode;
    this.title = options.title;
    this.detail = options.detail;
    this.fieldErrors = options.fieldErrors ?? {};
    this.retryAfterSeconds = options.retryAfterSeconds;
    this.isNetworkError = options.isNetworkError ?? false;
    this.traceId = options.traceId;
  }
}

export function isApiError(error: unknown): error is ApiError {
  return error instanceof ApiError || (typeof error === "object" && error !== null && (error as { name?: string }).name === "ApiError");
}
