import {
  useCallback,
  useEffect,
  useMemo,
  useRef,
  useState,
  type ReactNode,
} from "react";
import {
  HubConnection,
  HubConnectionBuilder,
  HubConnectionState,
  LogLevel,
} from "@microsoft/signalr";
import { useAuth } from "../../features/auth/context/useAuth";
import { getStoredAccessToken } from "../../features/auth/services/authStorage";
import { API_BASE_URL } from "../../services/http";
import type {
  RealtimeConnectionState,
  SignalRInvalidationMessage,
} from "../types/realtime";
import { RealtimeEventTypes } from "../types/realtime";
import { useRealtimeInvalidation } from "./useRealtimeInvalidation";
import {
  RealtimeContext,
  type RealtimeContextValue,
  type RealtimeInvalidationListener,
  type RealtimeReconnectListener,
} from "./realtimeContext";

const DEFAULT_HUB_PATH = "/hubs/mdms";
const DEFAULT_POLL_INTERVAL_MS = 10_000;
const RETRY_CONNECT_DELAY_MS = 15_000;
const SESSION_VALIDATION_INTERVAL_MS = 30_000;

function resolveHubUrl(): string {
  const rawPath = (import.meta.env.VITE_SIGNALR_HUB_PATH ?? "").trim() || DEFAULT_HUB_PATH;
  const normalizedPath = rawPath.startsWith("/") ? rawPath : `/${rawPath}`;
  return `${API_BASE_URL}${normalizedPath}`;
}

function resolveDefaultPollIntervalMs(): number {
  const raw = Number(import.meta.env.VITE_SIGNALR_POLL_INTERVAL_MS ?? DEFAULT_POLL_INTERVAL_MS);
  if (!Number.isFinite(raw) || raw < 5_000) return DEFAULT_POLL_INTERVAL_MS;
  return Math.min(raw, 120_000);
}

interface SubscriptionEntry {
  eventTypes: Set<string>;
  listener: RealtimeInvalidationListener;
}

export interface RealtimeProviderProps {
  children: ReactNode;
}

function PermissionRefreshBridge({ children }: RealtimeProviderProps) {
  const { user, refreshSession } = useAuth();
  const userId = user?.userId;
  const { connectionState } = useRealtimeInvalidation({
    eventTypes: [RealtimeEventTypes.PermissionsChanged],
    onInvalidate: async () => { await refreshSession(); },
    enabled: user !== null,
    debounceMs: 100,
    pollIntervalMs: 30_000,
  });
  useEffect(() => {
    if (userId === undefined) return;
    const refresh = () => { void refreshSession(); };
    window.addEventListener("focus", refresh);
    const timer = connectionState === "connected"
      ? window.setInterval(refresh, 30_000)
      : null;
    return () => {
      if (timer !== null) window.clearInterval(timer);
      window.removeEventListener("focus", refresh);
    };
  }, [userId, refreshSession, connectionState]);
  return <>{children}</>;
}

export function RealtimeProvider({ children }: RealtimeProviderProps) {
  const { user } = useAuth();
  const [connectionState, setConnectionState] =
    useState<RealtimeConnectionState>("disconnected");

  const subscriptionsRef = useRef<Set<SubscriptionEntry>>(new Set());
  const reconnectListenersRef = useRef<Set<RealtimeReconnectListener>>(new Set());
  const connectionRef = useRef<HubConnection | null>(null);
  const retryTimerRef = useRef<number | null>(null);

  const defaultPollIntervalMs = useMemo(() => resolveDefaultPollIntervalMs(), []);

  const clearRetryTimer = useCallback(() => {
    if (retryTimerRef.current !== null) {
      window.clearTimeout(retryTimerRef.current);
      retryTimerRef.current = null;
    }
  }, []);

  const dispatchInvalidation = useCallback((message: SignalRInvalidationMessage) => {
    if (!message || typeof message.eventType !== "string") return;
    const normalizedType = message.eventType.toLowerCase();
    for (const entry of subscriptionsRef.current) {
      if (entry.eventTypes.has(normalizedType)) {
        try {
          entry.listener(message);
        } catch {
          // Isolate listener errors from other subscribers.
        }
      }
    }
  }, []);

  const dispatchReconnect = useCallback(() => {
    for (const listener of reconnectListenersRef.current) {
      try {
        listener();
      } catch {
        // Isolate listener errors.
      }
    }
  }, []);

  const sessionIdentityKey = user
    ? `${user.userId}:${user.role}:${user.zoneId ?? ""}`
    : null;

  useEffect(() => {
    clearRetryTimer();

    if (!sessionIdentityKey) {
      const existing = connectionRef.current;
      connectionRef.current = null;
      if (existing) {
        void existing.stop();
      }
      return;
    }

    let disposed = false;
    let isStarting = false;
    let sessionValidationTimer: number | null = null;
    const hubUrl = resolveHubUrl();

    const connection = new HubConnectionBuilder()
      .withUrl(hubUrl, {
        accessTokenFactory: () => getStoredAccessToken() ?? "",
      })
      .withAutomaticReconnect([0, 2000, 5000, 10000, 30000])
      .configureLogging(LogLevel.Warning)
      .build();

    connectionRef.current = connection;

    connection.on("Invalidate", (message: SignalRInvalidationMessage) => {
      if (!disposed) {
        dispatchInvalidation(message);
      }
    });

    connection.onreconnecting(() => {
      if (!disposed) {
        setConnectionState("reconnecting");
      }
    });

    connection.onreconnected(() => {
      if (!disposed) {
        setConnectionState("connected");
        dispatchReconnect();
      }
    });

    const scheduleReconnectRetry = () => {
      clearRetryTimer();
      if (disposed || !getStoredAccessToken()) return;
      retryTimerRef.current = window.setTimeout(() => {
        if (!disposed) {
          void startConnection(true);
        }
      }, RETRY_CONNECT_DELAY_MS);
    };

    connection.onclose(() => {
      if (!disposed) {
        setConnectionState("disconnected");
        scheduleReconnectRetry();
      }
    });

    const startConnection = async (isRetryAfterDisconnect: boolean) => {
      if (disposed || isStarting) return;
      if (connection.state !== HubConnectionState.Disconnected) return;

      const token = getStoredAccessToken();
      if (!token) {
        setConnectionState("disconnected");
        return;
      }

      isStarting = true;
      await Promise.resolve();
      if (disposed) {
        isStarting = false;
        return;
      }
      setConnectionState(isRetryAfterDisconnect ? "reconnecting" : "connecting");

      try {
        await connection.start();
        if (disposed) {
          await connection.stop();
          return;
        }
        setConnectionState("connected");
        if (sessionValidationTimer === null) {
          sessionValidationTimer = window.setInterval(() => {
            if (connection.state !== HubConnectionState.Connected) return;
            void connection.invoke("ValidateSession").catch(() => {
              void connection.stop();
            });
          }, SESSION_VALIDATION_INTERVAL_MS);
        }
        if (isRetryAfterDisconnect) {
          dispatchReconnect();
        }
      } catch {
        if (!disposed) {
          setConnectionState("disconnected");
          scheduleReconnectRetry();
        }
      } finally {
        isStarting = false;
      }
    };

    void startConnection(false);

    return () => {
      disposed = true;
      clearRetryTimer();
      if (sessionValidationTimer !== null) {
        window.clearInterval(sessionValidationTimer);
        sessionValidationTimer = null;
      }
      connection.off("Invalidate");
      if (connectionRef.current === connection) {
        connectionRef.current = null;
      }
      void connection.stop();
    };
  }, [sessionIdentityKey, clearRetryTimer, dispatchInvalidation, dispatchReconnect]);

  const subscribe = useCallback(
    (
      eventTypes: readonly string[],
      listener: RealtimeInvalidationListener,
    ): (() => void) => {
      const entry: SubscriptionEntry = {
        eventTypes: new Set(eventTypes.map((type) => type.toLowerCase())),
        listener,
      };
      subscriptionsRef.current.add(entry);
      return () => {
        subscriptionsRef.current.delete(entry);
      };
    },
    [],
  );

  const subscribeReconnect = useCallback(
    (listener: RealtimeReconnectListener): (() => void) => {
      reconnectListenersRef.current.add(listener);
      return () => {
        reconnectListenersRef.current.delete(listener);
      };
    },
    [],
  );

  const effectiveConnectionState: RealtimeConnectionState = sessionIdentityKey
    ? connectionState
    : "disconnected";

  const value = useMemo<RealtimeContextValue>(
    () => ({
      connectionState: effectiveConnectionState,
      defaultPollIntervalMs,
      subscribe,
      subscribeReconnect,
    }),
    [effectiveConnectionState, defaultPollIntervalMs, subscribe, subscribeReconnect],
  );

  return (
    <RealtimeContext.Provider value={value}>
      <PermissionRefreshBridge>{children}</PermissionRefreshBridge>
    </RealtimeContext.Provider>
  );
}

