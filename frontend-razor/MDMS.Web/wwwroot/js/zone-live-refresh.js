(() => {
    const eventGroups = {
        dashboard: ["ReadingIngested", "AlertCreated", "AlertLifecycleChanged", "BillGenerated", "BillOverdue"],
        "meter-details": ["ReadingIngested", "AlertCreated", "AlertLifecycleChanged"],
        reports: ["ReadingIngested", "BillGenerated", "BillOverdue"],
        alerts: ["AlertCreated", "AlertLifecycleChanged"],
        commands: ["CommandStatusChanged"],
    };

    const refreshRegion = async (kind) => {
        const selector = `[data-zone-live-region="${kind}"]`;
        const current = document.querySelector(selector);
        if (!current) return;

        current.setAttribute("aria-busy", "true");
        try {
            const response = await fetch(window.location.href, {
                credentials: "same-origin",
                cache: "no-store",
                headers: { Accept: "text/html" },
            });
            if (!response.ok) throw new Error(`HTTP ${response.status}`);

            const html = await response.text();
            const nextDocument = new DOMParser().parseFromString(html, "text/html");
            const next = nextDocument.querySelector(selector);
            if (!next) throw new Error("Updated zone content was unavailable.");

            current.querySelectorAll("canvas").forEach((canvas) => window.mdmsCharts?.destroy(canvas));
            current.replaceWith(next);
            window.mdmsCharts?.initAll(next);
        } catch {
            current.removeAttribute("aria-busy");
            console.warn("Zone live content could not be refreshed; the current view is retained.");
        }
    };

    const subscribe = (kind, options = {}) => {
        if (!window.mdmsRealtime || typeof window.mdmsRealtime.subscribe !== "function") return;
        const hasRegion = Boolean(document.querySelector(`[data-zone-live-region="${kind}"]`));
        const hasTable = options.tableSelector && Boolean(document.querySelector(options.tableSelector));
        if (!hasRegion && !hasTable) return;
        window.mdmsRealtime.subscribe({
            eventTypes: eventGroups[kind],
            pollIntervalMs: options.pollIntervalMs,
            debounceMs: 500,
            onInvalidate: async () => {
                const jobs = [];
                if (document.querySelector(`[data-zone-live-region="${kind}"]`)) {
                    jobs.push(refreshRegion(kind));
                }
                if (options.tableSelector && typeof window.mdmsRefreshAsyncTables === "function") {
                    jobs.push(window.mdmsRefreshAsyncTables(options.tableSelector));
                }
                await Promise.all(jobs);
            },
        });
    };

    subscribe("dashboard");
    subscribe("meter-details", { tableSelector: '[data-async-table-id="zone-meter-readings"]' });
    subscribe("reports", { pollIntervalMs: 30000, tableSelector: '[data-async-table-id="zone-reports-summary"]' });
    subscribe("alerts", { tableSelector: '[data-async-table-id="zone-alerts"]' });
    subscribe("commands");
})();
