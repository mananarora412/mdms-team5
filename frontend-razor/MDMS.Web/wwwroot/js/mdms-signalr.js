(() => {
    const userId = document.body?.dataset?.mdmsUserId || "";
    if (!userId) {
        return;
    }

    const DEFAULT_POLL_INTERVAL_MS = 10000;
    const RETRY_CONNECT_DELAY_MS = 15000;
    const TOKEN_REFRESH_BUFFER_MS = 15000;

    let connection = null;
    let connectionState = "disconnected";
    let defaultPollIntervalMs = DEFAULT_POLL_INTERVAL_MS;
    let cachedToken = null;
    let cachedExpiresAtMs = 0;
    let retryTimer = null;
    let isStarting = false;
    let loggedOut = false;
    let disposed = false;

    const subscribers = new Set();

    const clearRetryTimer = () => {
        if (retryTimer !== null) {
            window.clearTimeout(retryTimer);
            retryTimer = null;
        }
    };

    const fetchAccessTokenPayload = async () => {
        const response = await fetch("/realtime/access-token", {
            method: "GET",
            credentials: "same-origin",
            cache: "no-store",
            headers: { Accept: "application/json" },
        });

        if (response.status === 401 || response.status === 403) {
            cachedToken = null;
            cachedExpiresAtMs = 0;
            return null;
        }

        if (!response.ok) {
            throw new Error("Failed to acquire SignalR access token.");
        }

        const payload = await response.json();
        cachedToken = payload.accessToken || null;
        cachedExpiresAtMs = payload.expiresAtUtc ? Date.parse(payload.expiresAtUtc) : 0;
        if (typeof payload.pollingFallbackIntervalSeconds === "number" && payload.pollingFallbackIntervalSeconds >= 5) {
            defaultPollIntervalMs = Math.min(payload.pollingFallbackIntervalSeconds * 1000, 120000);
        }
        return payload;
    };

    const getTokenForSignalR = async () => {
        if (cachedToken && (!cachedExpiresAtMs || Date.now() < cachedExpiresAtMs - TOKEN_REFRESH_BUFFER_MS)) {
            return cachedToken;
        }
        const payload = await fetchAccessTokenPayload();
        return payload?.accessToken || "";
    };

    const updatePollingForAll = () => {
        for (const sub of subscribers) {
            sub.syncPolling();
        }
    };

    const setState = (nextState) => {
        if (connectionState === nextState) return;
        connectionState = nextState;
        window.dispatchEvent(new CustomEvent("mdms:realtime-state", { detail: { state: nextState } }));
        updatePollingForAll();
    };

    const dispatchInvalidation = (message) => {
        if (!message || typeof message.eventType !== "string") return;
        const normalizedType = message.eventType.toLowerCase();

        window.dispatchEvent(new CustomEvent("mdms:realtime-invalidation", { detail: message }));

        for (const sub of subscribers) {
            if (sub.eventTypes.has(normalizedType)) {
                sub.scheduleRefresh();
            }
        }
    };

    const dispatchReconnect = () => {
        for (const sub of subscribers) {
            if (sub.refreshOnReconnect) {
                sub.runSingleFlight();
            }
        }
    };

    const scheduleReconnectRetry = () => {
        clearRetryTimer();
        if (disposed) return;
        retryTimer = window.setTimeout(() => {
            if (!disposed) {
                void startConnection(true);
            }
        }, RETRY_CONNECT_DELAY_MS);
    };

    const startConnection = async (isRetryAfterDisconnect) => {
        if (disposed || loggedOut || isStarting || typeof window.signalR === "undefined") {
            if (typeof window.signalR === "undefined") {
                setState("disconnected");
            }
            return;
        }

        if (connection && connection.state !== window.signalR.HubConnectionState.Disconnected) {
            return;
        }

        isStarting = true;
        setState(isRetryAfterDisconnect ? "reconnecting" : "connecting");

        try {
            const payload = await fetchAccessTokenPayload();
            if (!payload || !payload.hubUrl || !payload.accessToken) {
                setState("disconnected");
                return;
            }

            if (!connection) {
                connection = new window.signalR.HubConnectionBuilder()
                    .withUrl(payload.hubUrl, {
                        accessTokenFactory: getTokenForSignalR,
                    })
                    .withAutomaticReconnect([0, 2000, 5000, 10000, 30000])
                    .configureLogging(window.signalR.LogLevel.Warning)
                    .build();

                connection.on("Invalidate", (message) => {
                    if (!disposed) {
                        dispatchInvalidation(message);
                    }
                });

                connection.onreconnecting(() => {
                    if (!disposed) {
                        setState("reconnecting");
                    }
                });

                connection.onreconnected(() => {
                    if (!disposed) {
                        setState("connected");
                        dispatchReconnect();
                    }
                });

                connection.onclose(() => {
                    if (!disposed) {
                        setState("disconnected");
                        scheduleReconnectRetry();
                    }
                });
            }

            await connection.start();
            if (disposed) {
                await connection.stop();
                return;
            }
            setState("connected");
            if (isRetryAfterDisconnect) {
                dispatchReconnect();
            }
        } catch {
            if (!disposed && !loggedOut) {
                setState("disconnected");
                scheduleReconnectRetry();
            }
        } finally {
            isStarting = false;
        }
    };

    const pauseConnection = () => {
        disposed = true;
        clearRetryTimer();
        for (const sub of subscribers) {
            sub.stopTimers();
        }
        if (connection) {
            try {
                connection.off("Invalidate");
                void connection.stop();
            } catch {
                // Ignore teardown errors.
            }
            connection = null;
        }
        connectionState = "disconnected";
    };

    const stopAll = () => {
        loggedOut = true;
        cachedToken = null;
        cachedExpiresAtMs = 0;
        pauseConnection();
        for (const sub of Array.from(subscribers)) {
            sub.dispose();
        }
        subscribers.clear();
    };

    const subscribe = (options) => {
        const eventTypes = new Set((options?.eventTypes || []).map((t) => String(t).toLowerCase()));
        const onInvalidate = options?.onInvalidate;
        const debounceMs = typeof options?.debounceMs === "number" ? options.debounceMs : 400;
        const pollIntervalMs = typeof options?.pollIntervalMs === "number" ? options.pollIntervalMs : defaultPollIntervalMs;
        const refreshOnReconnect = options?.refreshOnReconnect !== false;

        if (typeof onInvalidate !== "function" || eventTypes.size === 0) {
            return () => {};
        }

        let inFlight = false;
        let pendingTrailing = false;
        let debounceTimer = null;
        let pollTimer = null;

        const runSingleFlight = () => {
            if (disposed) return;
            if (inFlight) {
                pendingTrailing = true;
                return;
            }

            inFlight = true;
            Promise.resolve()
                .then(() => onInvalidate())
                .catch(() => {
                    // Callers handle their own UI error states.
                })
                .finally(() => {
                    inFlight = false;
                    if (pendingTrailing && !disposed) {
                        pendingTrailing = false;
                        runSingleFlight();
                    }
                });
        };

        const scheduleRefresh = () => {
            if (debounceMs <= 0) {
                runSingleFlight();
                return;
            }
            if (debounceTimer !== null) {
                window.clearTimeout(debounceTimer);
            }
            debounceTimer = window.setTimeout(() => {
                debounceTimer = null;
                runSingleFlight();
            }, debounceMs);
        };

        const syncPolling = () => {
            if (disposed || connectionState === "connected") {
                if (pollTimer !== null) {
                    window.clearInterval(pollTimer);
                    pollTimer = null;
                }
                return;
            }

            if (pollTimer === null) {
                pollTimer = window.setInterval(runSingleFlight, Math.max(5000, pollIntervalMs));
            }
        };

        const stopTimers = () => {
            if (debounceTimer !== null) {
                window.clearTimeout(debounceTimer);
                debounceTimer = null;
            }
            if (pollTimer !== null) {
                window.clearInterval(pollTimer);
                pollTimer = null;
            }
        };

        const dispose = () => {
            stopTimers();
            subscribers.delete(entry);
        };

        const entry = {
            eventTypes,
            refreshOnReconnect,
            runSingleFlight,
            scheduleRefresh,
            syncPolling,
            stopTimers,
            dispose,
        };

        subscribers.add(entry);
        syncPolling();

        return dispose;
    };

    window.mdmsRealtime = {
        getState: () => connectionState,
        subscribe,
        stop: stopAll,
    };

    document.querySelectorAll("[data-logout-form]").forEach((form) => {
        form.addEventListener("submit", stopAll);
    });
    window.addEventListener("pagehide", (event) => {
        if (event.persisted) {
            pauseConnection();
        } else {
            stopAll();
        }
    });
    window.addEventListener("pageshow", (event) => {
        if (event.persisted && !loggedOut) {
            disposed = false;
            updatePollingForAll();
            void startConnection(true);
        }
    });

    void startConnection(false);
})();
