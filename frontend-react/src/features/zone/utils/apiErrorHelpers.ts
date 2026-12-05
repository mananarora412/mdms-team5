import { isApiError } from "../../../shared/types/api";

export interface ExtractedFormError {
  formError: string | null;
  fieldErrors: Record<string, string>;
}

/**
 * Maps `ApiError.fieldErrors` case-insensitively onto known form keys and returns
 * a top-level banner message when non-field errors or conflict codes are returned.
 */
export function extractFormApiError<TKey extends string>(
  error: unknown,
  fieldMap: Record<string, TKey>,
  fallbackMessage: string,
  conflictFieldMap?: Record<string, TKey>,
): ExtractedFormError {
  if (!isApiError(error)) {
    return {
      formError: error instanceof Error && error.message ? error.message : fallbackMessage,
      fieldErrors: {},
    };
  }

  const mapped: Record<string, string> = {};
  const normalizedLookup = new Map<string, TKey>();
  for (const [alias, targetKey] of Object.entries(fieldMap)) {
    normalizedLookup.set(alias.toLowerCase(), targetKey);
  }

  for (const [rawKey, messages] of Object.entries(error.fieldErrors)) {
    const first = messages?.[0];
    if (!first) continue;
    const target = normalizedLookup.get(rawKey.toLowerCase());
    if (target) {
      mapped[target] = first;
    }
  }

  if (
    Object.keys(mapped).length === 0 &&
    error.errorCode &&
    conflictFieldMap &&
    conflictFieldMap[error.errorCode]
  ) {
    mapped[conflictFieldMap[error.errorCode]] = error.message || fallbackMessage;
  }

  const hasFieldErrors = Object.keys(mapped).length > 0;
  const formError = hasFieldErrors ? null : error.message || fallbackMessage;

  return {
    formError,
    fieldErrors: mapped,
  };
}

export function getApiErrorMessage(error: unknown, fallback: string): string {
  if (isApiError(error)) {
    return error.message || fallback;
  }
  return error instanceof Error && error.message ? error.message : fallback;
}
