import { useCallback, useContext, useEffect, useRef } from "react";
import type { RealtimeConnectionState } from "../types/realtime";
import { RealtimeContext } from "./realtimeContext";

export interface UseRealtimeInvalidationOptions {
  /** Event types (case-insensitive) that should trigger `onInvalidate`. */
  eventTypes: readonly string[];
  /** Async or sync callback that refetches authoritative REST data. */
  onInvalidate: () => void | Promise<void>;
  /** Enables/disables subscription and fallback polling (default `true`). */
  enabled?: boolean;
  /** Coalesces rapid invalidation bursts (e.g. meter readings) in milliseconds (default `400`). */
  debounceMs?: number;
  /** Fallback polling interval when SignalR is not connected (defaults to `VITE_SIGNALR_POLL_INTERVAL_MS` or 10s). */
  pollIntervalMs?: number;
  /** Triggers `onInvalidate` once when SignalR reconnects after a drop (default `true`). */
  refreshOnReconnect?: boolean;
}

export function useRealtimeInvalidation({
  eventTypes,
  onInvalidate,
  enabled = true,
  debounceMs = 400,
  pollIntervalMs,
  refreshOnReconnect = true,
}: UseRealtimeInvalidationOptions): { connectionState: RealtimeConnectionState } {
  const ctx = useContext(RealtimeContext);
  const connectionState: RealtimeConnectionState = ctx?.connectionState ?? "disconnected";
  const effectivePollMs = pollIntervalMs ?? ctx?.defaultPollIntervalMs ?? 10_000;

  const onInvalidateRef = useRef(onInvalidate);
  useEffect(() => {
    onInvalidateRef.current = onInvalidate;
  }, [onInvalidate]);

  const inFlightRef = useRef(false);
  const pendingTrailingRef = useRef(false);
  const debounceTimerRef = useRef<number | null>(null);
  const eventTypesKey = eventTypes.map((e) => e.toLowerCase()).sort().join("|");

  const runSingleFlightRefresh = useCallback(async () => {
    if (inFlightRef.current) {
      pendingTrailingRef.current = true;
      return;
    }

    inFlightRef.current = true;
    try {
      do {
        pendingTrailingRef.current = false;
        try {
          await onInvalidateRef.current();
        } catch {
          // Callers handle their own API error state.
        }
      } while (pendingTrailingRef.current);
    } finally {
      inFlightRef.current = false;
    }
  }, []);

  useEffect(() => {
    if (!enabled || !ctx) return;

    const types = eventTypesKey.split("|").filter(Boolean);
    if (types.length === 0) return;

    const scheduleCoalescedRefresh = () => {
      if (debounceMs <= 0) {
        void runSingleFlightRefresh();
        return;
      }
      if (debounceTimerRef.current !== null) {
        window.clearTimeout(debounceTimerRef.current);
      }
      debounceTimerRef.current = window.setTimeout(() => {
        debounceTimerRef.current = null;
        void runSingleFlightRefresh();
      }, debounceMs);
    };

    const unsubscribe = ctx.subscribe(types, scheduleCoalescedRefresh);
    const unsubscribeReconnect = refreshOnReconnect
      ? ctx.subscribeReconnect(() => {
          void runSingleFlightRefresh();
        })
      : () => {};

    return () => {
      unsubscribe();
      unsubscribeReconnect();
      if (debounceTimerRef.current !== null) {
        window.clearTimeout(debounceTimerRef.current);
        debounceTimerRef.current = null;
      }
    };
  }, [ctx, enabled, eventTypesKey, debounceMs, refreshOnReconnect, runSingleFlightRefresh]);

  // Bounded polling fallback when SignalR is unavailable / disconnected / reconnecting.
  useEffect(() => {
    if (!enabled || connectionState === "connected") return;

    const timerId = window.setInterval(() => {
      void runSingleFlightRefresh();
    }, Math.max(5_000, effectivePollMs));

    return () => {
      window.clearInterval(timerId);
    };
  }, [enabled, connectionState, effectivePollMs, runSingleFlightRefresh]);

  return { connectionState };
}

