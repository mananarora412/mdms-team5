import { useEffect, useRef } from "react";

/**
 * Visibility-aware bounded polling fallback used for live UI updates until or alongside
 * real-time SignalR push invalidation (M09). Pauses when the tab is hidden and catches
 * up immediately when the tab becomes visible again.
 */
export function useLivePolling(
  onTick: () => void | Promise<void>,
  intervalMs = 10_000,
  enabled = true,
): void {
  const tickRef = useRef(onTick);
  const inFlightRef = useRef(false);

  useEffect(() => {
    tickRef.current = onTick;
  }, [onTick]);

  useEffect(() => {
    if (!enabled || intervalMs <= 0) {
      return;
    }

    let disposed = false;

    const runTick = () => {
      if (disposed || inFlightRef.current) {
        return;
      }
      if (typeof document !== "undefined" && document.visibilityState !== "visible") {
        return;
      }

      inFlightRef.current = true;
      Promise.resolve(tickRef.current())
        .catch(() => {
          // Live background ticks should never disrupt visible state on transient errors.
        })
        .finally(() => {
          inFlightRef.current = false;
        });
    };

    const timerId = window.setInterval(runTick, intervalMs);

    const handleVisibilityChange = () => {
      if (document.visibilityState === "visible") {
        runTick();
      }
    };

    document.addEventListener("visibilitychange", handleVisibilityChange);

    return () => {
      disposed = true;
      window.clearInterval(timerId);
      document.removeEventListener("visibilitychange", handleVisibilityChange);
    };
  }, [enabled, intervalMs]);
}
