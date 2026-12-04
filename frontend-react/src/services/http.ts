import axios, { type AxiosError, type InternalAxiosRequestConfig } from "axios";
import { getStoredAccessToken } from "../features/auth/services/authStorage";
import {
  ApiError,
  type ProblemDetails,
  type ValidationProblemDetails,
} from "../shared/types/api";

const DEFAULT_API_BASE_URL = "http://localhost:5175";
const DEFAULT_LEGACY_JSON_SERVER_URL = "http://localhost:3000";

function normalizeBaseUrl(rawUrl: string | undefined, fallback: string): string {
  const value = (rawUrl ?? "").trim() || fallback;
  return value.replace(/\/+$/, "");
}

export const API_BASE_URL = normalizeBaseUrl(
  import.meta.env.VITE_API_BASE_URL,
  DEFAULT_API_BASE_URL,
);

export const LEGACY_JSON_SERVER_URL = normalizeBaseUrl(
  import.meta.env.VITE_LEGACY_JSON_SERVER_URL,
  DEFAULT_LEGACY_JSON_SERVER_URL,
);

type UnauthorizedHandler = (error: ApiError) => void;

let unauthorizedHandler: UnauthorizedHandler | null = null;
let isHandlingUnauthorized = false;

/**
 * Registers the global 401 session-invalidation callback from AuthContext.
 * Registered once via `useEffect` cleanup; does not accumulate interceptors.
 */
export function setUnauthorizedHandler(handler: UnauthorizedHandler | null): void {
  unauthorizedHandler = handler;
}

/**
 * Resets the single-flight 401 guard after a fresh login succeeds.
 */
export function resetUnauthorizedState(): void {
  isHandlingUnauthorized = false;
}

function isTargetBackendRequest(config: InternalAxiosRequestConfig): boolean {
  const url = config.url ?? "";
  if (!/^https?:\/\//i.test(url)) {
    return true;
  }
  return url.toLowerCase().startsWith(API_BASE_URL.toLowerCase());
}

function isAuthEndpointWithoutSessionRedirect(url: string | undefined): boolean {
  if (!url) return false;
  const normalized = url.toLowerCase();
  return normalized.includes("/api/auth/login") || normalized.includes("/api/auth/logout");
}

function parseRetryAfterSeconds(headerValue: unknown): number | undefined {
  if (typeof headerValue !== "string" && typeof headerValue !== "number") return undefined;
  const parsed = Number(headerValue);
  return Number.isFinite(parsed) && parsed > 0 ? parsed : undefined;
}

function normalizeFieldErrors(rawErrors: unknown): Record<string, string[]> {
  if (!rawErrors || typeof rawErrors !== "object") return {};
  const result: Record<string, string[]> = {};
  for (const [key, value] of Object.entries(rawErrors)) {
    if (Array.isArray(value)) {
      const messages = value.filter((item): item is string => typeof item === "string" && item.length > 0);
      if (messages.length > 0) {
        result[key] = messages;
      }
    }
  }
  return result;
}

function defaultMessageForStatus(status: number | null): string {
  switch (status) {
    case 400:
      return "The request contains invalid or incomplete data.";
    case 401:
      return "Your session is missing, invalid, or has expired.";
    case 403:
      return "You do not have permission to perform this action.";
    case 404:
      return "The requested resource was not found.";
    case 409:
      return "This operation conflicts with the current state of the resource.";
    case 423:
      return "This account is temporarily locked due to too many failed attempts.";
    case 429:
      return "Too many requests. Please wait a moment and try again.";
    default:
      if (status !== null && status >= 500) {
        return "A server error occurred. Please try again shortly.";
      }
      return "Unable to reach the MDMS server. Please check your connection.";
  }
}

export function normalizeAxiosError(error: unknown): ApiError {
  if (error instanceof ApiError) {
    return error;
  }

  if (!axios.isAxiosError(error)) {
    return new ApiError({
      message: error instanceof Error ? error.message : "An unexpected error occurred.",
      status: null,
    });
  }

  const axiosError = error as AxiosError<ProblemDetails | ValidationProblemDetails | { message?: string }>;
  const response = axiosError.response;

  if (!response) {
    return new ApiError({
      message: defaultMessageForStatus(null),
      status: null,
      isNetworkError: true,
    });
  }

  const status = response.status;
  const data = response.data;
  const problem = data && typeof data === "object" ? (data as ValidationProblemDetails & { message?: string }) : undefined;

  const fieldErrors = normalizeFieldErrors(problem?.errors);
  const firstFieldError = Object.values(fieldErrors)[0]?.[0];
  const retryAfterSeconds = parseRetryAfterSeconds(response.headers?.["retry-after"]);

  const detail = typeof problem?.detail === "string" ? problem.detail : undefined;
  const title = typeof problem?.title === "string" ? problem.title : undefined;
  const legacyMessage = typeof problem?.message === "string" ? problem.message : undefined;
  const errorCode = typeof problem?.errorCode === "string" ? problem.errorCode : undefined;
  const traceId = typeof problem?.traceId === "string" ? problem.traceId : undefined;

  const message =
    detail ||
    legacyMessage ||
    firstFieldError ||
    title ||
    defaultMessageForStatus(status);

  return new ApiError({
    message,
    status,
    errorCode,
    title,
    detail,
    fieldErrors,
    retryAfterSeconds,
    isNetworkError: false,
    traceId,
  });
}

/**
 * Shared authenticated Axios client for the ASP.NET Core MDMS Web API (`VITE_API_BASE_URL`).
 * Attaches `Authorization: Bearer <accessToken>` only to requests targeting `API_BASE_URL`.
 */
export const apiClient = axios.create({
  baseURL: API_BASE_URL,
  timeout: 15000,
  headers: {
    "Content-Type": "application/json",
    Accept: "application/json, application/problem+json",
  },
});

apiClient.interceptors.request.use((config) => {
  if (isTargetBackendRequest(config)) {
    const token = getStoredAccessToken();
    if (token) {
      config.headers.Authorization = `Bearer ${token}`;
    } else if (config.headers.Authorization) {
      delete config.headers.Authorization;
    }
  }
  return config;
});

apiClient.interceptors.response.use(
  (response) => response,
  (rawError: unknown) => {
    const apiError = normalizeAxiosError(rawError);
    const requestUrl = axios.isAxiosError(rawError) ? rawError.config?.url : undefined;

    if (
      apiError.status === 401 &&
      !isAuthEndpointWithoutSessionRedirect(requestUrl) &&
      unauthorizedHandler &&
      !isHandlingUnauthorized
    ) {
      isHandlingUnauthorized = true;
      try {
        unauthorizedHandler(apiError);
      } finally {
        // Allow future 401 handling after a brief tick once the session has been cleared.
        setTimeout(() => {
          isHandlingUnauthorized = false;
        }, 500);
      }
    }

    return Promise.reject(apiError);
  },
);

/**
 * @deprecated Temporary Phase 1 JSON Server client (`http://localhost:3000`).
 * Never attaches MDMS JWTs. Unmigrated Phase 1 feature services use this until A01/S04–S08
 * migrate them to `apiClient` (`/api/*`). Do not use for new Phase 2 code.
 */
export const legacyJsonServerClient = axios.create({
  baseURL: LEGACY_JSON_SERVER_URL,
  timeout: 10000,
  headers: {
    "Content-Type": "application/json",
  },
});

export default legacyJsonServerClient;
