/**
 * Minimal browser persistence for MDMS JWT access tokens.
 *
 * Security trade-off:
 * - Tokens are stored in `sessionStorage` by default (or `localStorage` when "Remember me" is enabled)
 *   so sessions survive page refreshes and Vite HMR without requiring a backend cookie/BFF layer.
 * - Because Web Storage is readable by same-origin JavaScript, it is exposed to XSS if a script-injection
 *   vulnerability exists. Mitigations: never store passwords or sensitive user metadata here, keep JWT
 *   lifetimes short (60 minutes), validate sessions via `GET /api/auth/me`, and avoid `dangerouslySetInnerHTML`.
 */

export interface PersistedAuthSession {
  accessToken: string;
  expiresAtUtc: string;
}

const SESSION_KEY = "mdms.auth.session";
const LAST_ACTIVITY_KEY = "mdms.auth.lastActivityMs";

function isValidPersistedSession(value: unknown): value is PersistedAuthSession {
  if (!value || typeof value !== "object") return false;
  const candidate = value as Partial<PersistedAuthSession>;
  return (
    typeof candidate.accessToken === "string" &&
    candidate.accessToken.length > 0 &&
    typeof candidate.expiresAtUtc === "string" &&
    !Number.isNaN(Date.parse(candidate.expiresAtUtc))
  );
}

export function isSessionExpired(expiresAtUtc: string): boolean {
  const expiresAtMs = Date.parse(expiresAtUtc);
  if (Number.isNaN(expiresAtMs)) return true;
  return Date.now() >= expiresAtMs;
}

function readFromStorage(storage: Storage): PersistedAuthSession | null {
  try {
    const raw = storage.getItem(SESSION_KEY);
    if (!raw) return null;
    const parsed: unknown = JSON.parse(raw);
    if (!isValidPersistedSession(parsed) || isSessionExpired(parsed.expiresAtUtc)) {
      storage.removeItem(SESSION_KEY);
      return null;
    }
    return parsed;
  } catch {
    try {
      storage.removeItem(SESSION_KEY);
    } catch {
      // Ignore storage errors in restricted environments.
    }
    return null;
  }
}

export function getStoredSession(): PersistedAuthSession | null {
  if (typeof window === "undefined") return null;
  return readFromStorage(window.sessionStorage) ?? readFromStorage(window.localStorage);
}

export function getStoredAccessToken(): string | null {
  return getStoredSession()?.accessToken ?? null;
}

export function setStoredSession(session: PersistedAuthSession, rememberMe: boolean): void {
  if (typeof window === "undefined") return;
  clearStoredSession();
  const payload = JSON.stringify({
    accessToken: session.accessToken,
    expiresAtUtc: session.expiresAtUtc,
  });
  try {
    const target = rememberMe ? window.localStorage : window.sessionStorage;
    target.setItem(SESSION_KEY, payload);
  } catch {
    // Ignore storage errors in restricted environments.
  }
}

export function replaceStoredSession(session: PersistedAuthSession): void {
  if (typeof window === "undefined") return;
  let rememberMe = false;
  try {
    rememberMe = window.localStorage.getItem(SESSION_KEY) !== null;
  } catch {
    // Keep the replacement session usable even when persistent storage is restricted.
  }
  setStoredSession(session, rememberMe);
}

export function getLastActivityAtMs(): number | null {
  if (typeof window === "undefined") return null;
  for (const storage of [window.sessionStorage, window.localStorage]) {
    try {
      const raw = storage.getItem(LAST_ACTIVITY_KEY);
      if (raw) {
        const parsed = Number(raw);
        if (Number.isFinite(parsed) && parsed > 0) return parsed;
      }
    } catch {
      // Ignore storage errors.
    }
  }
  return null;
}

export function setLastActivityAtMs(timestampMs: number = Date.now()): void {
  if (typeof window === "undefined") return;
  try {
    const useLocal = window.localStorage.getItem(SESSION_KEY) !== null;
    const target = useLocal ? window.localStorage : window.sessionStorage;
    target.setItem(LAST_ACTIVITY_KEY, String(timestampMs));
  } catch {
    // Ignore storage errors.
  }
}

export function clearStoredSession(): void {
  if (typeof window === "undefined") return;
  try {
    window.sessionStorage.removeItem(SESSION_KEY);
    window.sessionStorage.removeItem(LAST_ACTIVITY_KEY);
  } catch {
    // Ignore storage errors.
  }
  try {
    window.localStorage.removeItem(SESSION_KEY);
    window.localStorage.removeItem(LAST_ACTIVITY_KEY);
  } catch {
    // Ignore storage errors.
  }
}
