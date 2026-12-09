(() => {
    const card = document.getElementById("consumption-overview-card");
    const canvas = document.getElementById("end-user-consumption-chart");
    const dataScript = document.getElementById("end-user-chart-data");
    if (!card || !(canvas instanceof HTMLCanvasElement) || typeof Chart === "undefined") {
        return;
    }

    const userId = card.dataset.userId;
    const endpoint = card.dataset.endpoint;
    let activeRange = card.dataset.initialRange || "Week";
    let activeController = null;
    let chartInstance = null;
    let currentSeries = null;

    const summaryEl = card.querySelector("[data-chart-summary]");
    const totalEl = card.querySelector("[data-summary-total]");
    const unitEl = card.querySelector("[data-summary-unit]");
    const avgLabelEl = card.querySelector("[data-summary-avg-label]");
    const avgEl = card.querySelector("[data-summary-avg]");
    const peakEl = card.querySelector("[data-summary-peak]");
    const peakValueEl = card.querySelector("[data-summary-peak-value]");
    const deltaEl = card.querySelector("[data-summary-delta]");
    const subtitleEl = card.querySelector("[data-chart-subtitle]");
    const currentLegendEl = card.querySelector("[data-current-period-label]");
    const previousLegendEl = card.querySelector("[data-previous-period-label]");
    const canvasWrap = card.querySelector("[data-chart-canvas-wrap]");
    const loadingEl = card.querySelector("[data-chart-loading]");
    const emptyEl = card.querySelector("[data-chart-empty]");
    const errorEl = card.querySelector("[data-chart-error]");
    const errorTextEl = card.querySelector("[data-chart-error-text]");
    const retryBtn = card.querySelector("[data-chart-retry]");

    const numberFormatter = new Intl.NumberFormat("en-IN", {
        minimumFractionDigits: 2,
        maximumFractionDigits: 2,
    });

    const resolveCssColor = (cssExpression) => {
        const probe = document.createElement("span");
        probe.style.position = "absolute";
        probe.style.visibility = "hidden";
        probe.style.color = cssExpression;
        document.body.appendChild(probe);
        const resolved = getComputedStyle(probe).color;
        probe.remove();
        return resolved || "#b86b3a";
    };

    const getChartTheme = () => ({
        chart1: resolveCssColor("var(--chart-1)"),
        chart1FillTop: resolveCssColor("color-mix(in srgb, var(--chart-1) 20%, transparent)"),
        chart1FillBottom: resolveCssColor("color-mix(in srgb, var(--chart-1) 0%, transparent)"),
        chart4: resolveCssColor("var(--chart-4)"),
        grid: resolveCssColor("var(--chart-grid)"),
        ticks: resolveCssColor("var(--subtle-foreground)"),
        card: resolveCssColor("var(--card)"),
        popover: resolveCssColor("var(--popover)"),
        foreground: resolveCssColor("var(--foreground)"),
        mutedForeground: resolveCssColor("var(--muted-foreground)"),
        border: resolveCssColor("var(--border)"),
    });

    const formatRangeAvgLabel = (range) => {
        if (range === "Day") return "Avg / hour";
        if (range === "Year") return "Avg / month";
        return "Avg / bucket";
    };

    const updateSummary = (series) => {
        if (!series || !series.hasData || !Array.isArray(series.points) || series.points.length === 0) {
            summaryEl?.classList.add("d-none");
            return;
        }

        summaryEl?.classList.remove("d-none");
        const unit = series.unit || "kWh";

        if (totalEl) totalEl.textContent = numberFormatter.format(Number(series.totalCurrentKwh ?? 0));
        if (unitEl) unitEl.textContent = unit;
        if (avgLabelEl) avgLabelEl.textContent = formatRangeAvgLabel(series.timeRange);
        if (avgEl) avgEl.textContent = numberFormatter.format(Number(series.averagePerBucketKwh ?? 0));
        if (peakEl) peakEl.textContent = series.peakLabel || "—";
        if (peakValueEl) {
            peakValueEl.textContent = series.peakKwh !== null && series.peakKwh !== undefined
                ? `${numberFormatter.format(Number(series.peakKwh))} ${unit}`
                : "";
        }

        if (deltaEl) {
            deltaEl.classList.remove("is-up", "is-down");
            if (series.changePercent === null || series.changePercent === undefined) {
                deltaEl.textContent = "—";
            } else {
                const delta = Number(series.changePercent);
                deltaEl.textContent = `${delta >= 0 ? "+" : ""}${delta.toFixed(1)}%`;
                if (delta > 0) deltaEl.classList.add("is-up");
                if (delta < 0) deltaEl.classList.add("is-down");
            }
        }

        if (subtitleEl) {
            subtitleEl.textContent = `${series.granularity || series.timeRange} consumption (${unit})`;
        }
    };

    const showChartView = (mode, errorMessage) => {
        loadingEl?.classList.toggle("d-none", mode !== "loading");
        canvasWrap?.classList.toggle("d-none", mode !== "chart" && mode !== "loading");
        emptyEl?.classList.toggle("d-none", mode !== "empty");
        errorEl?.classList.toggle("d-none", mode !== "error");
        if (mode === "error" && errorTextEl && errorMessage) {
            errorTextEl.textContent = errorMessage;
        }
    };

    const renderChart = (series) => {
        currentSeries = series;
        updateSummary(series);

        if (!series || !series.hasData || !Array.isArray(series.points) || series.points.length === 0) {
            if (chartInstance) {
                chartInstance.destroy();
                chartInstance = null;
            }
            showChartView("empty");
            return;
        }

        showChartView("chart");

        const theme = getChartTheme();
        const labels = series.points.map((p) => p.label);
        const currentValues = series.points.map((p) => (p.hasData ? Number(p.currentKwh) : null));
        const previousValues = series.points.map((p) => Number(p.previousKwh ?? 0));
        const unit = series.unit || "kWh";
        const formatRange = (from, to) => {
            if (!from || !to) return "";
            const fmt = (value) => new Intl.DateTimeFormat("en-IN", { day: "numeric", month: "short", year: "numeric", timeZone: "UTC" }).format(new Date(`${value}T00:00:00Z`));
            return from === to ? fmt(from) : `${fmt(from)} – ${fmt(to)}`;
        };
        const currentRange = formatRange(series.from, series.to);
        const previousRange = formatRange(series.previousFrom, series.previousTo);
        const currentBase = currentLegendEl?.dataset.baseLabel || "Current";
        const previousBase = previousLegendEl?.dataset.baseLabel || "Previous";
        const currentLabel = `${currentBase}${currentRange ? ` (${currentRange})` : ""}`;
        const previousLabel = `${previousBase}${previousRange ? ` (${previousRange})` : ""}`;
        if (currentLegendEl) currentLegendEl.textContent = currentLabel;
        if (previousLegendEl) previousLegendEl.textContent = previousLabel;

        const ctx = canvas.getContext("2d");
        const gradient = ctx ? ctx.createLinearGradient(0, 0, 0, 280) : theme.chart1FillTop;
        if (typeof gradient !== "string") {
            gradient.addColorStop(0, theme.chart1FillTop);
            gradient.addColorStop(1, theme.chart1FillBottom);
        }

        const datasets = [
            {
                label: previousLabel,
                data: previousValues,
                borderColor: theme.chart4,
                borderWidth: 1.5,
                borderDash: [4, 4],
                fill: false,
                tension: 0.3,
                pointRadius: 0,
                pointHoverRadius: 3,
                order: 2,
            },
            {
                label: currentLabel,
                data: currentValues,
                borderColor: theme.chart1,
                backgroundColor: gradient,
                borderWidth: 2,
                fill: true,
                tension: 0.3,
                spanGaps: false,
                pointRadius: 0,
                pointHoverRadius: 4,
                pointHoverBackgroundColor: theme.card,
                pointHoverBorderColor: theme.chart1,
                pointHoverBorderWidth: 2,
                order: 1,
            },
        ];

        const options = {
            responsive: true,
            maintainAspectRatio: false,
            interaction: {
                mode: "index",
                intersect: false,
            },
            plugins: {
                legend: {
                    display: false,
                },
                tooltip: {
                    backgroundColor: theme.popover,
                    titleColor: theme.foreground,
                    bodyColor: theme.mutedForeground,
                    borderColor: theme.border,
                    borderWidth: 1,
                    cornerRadius: 10,
                    padding: 10,
                    displayColors: true,
                    callbacks: {
                        label: (context) => {
                            const val = context.parsed.y;
                            if (val === null || val === undefined) {
                                return `${context.dataset.label}: No reading`;
                            }
                            return `${context.dataset.label}: ${numberFormatter.format(val)} ${unit}`;
                        },
                    },
                },
            },
            scales: {
                x: {
                    grid: {
                        display: false,
                    },
                    border: {
                        display: false,
                    },
                    ticks: {
                        color: theme.ticks,
                        font: {
                            size: 11,
                        },
                        maxRotation: 0,
                        autoSkip: true,
                    },
                },
                y: {
                    beginAtZero: true,
                    border: {
                        display: false,
                    },
                    grid: {
                        color: theme.grid,
                    },
                    ticks: {
                        color: theme.ticks,
                        font: {
                            size: 11,
                        },
                    },
                },
            },
        };

        if (chartInstance) {
            chartInstance.data.labels = labels;
            chartInstance.data.datasets = datasets;
            chartInstance.options = options;
            chartInstance.update("none");
        } else {
            chartInstance = new Chart(canvas, {
                type: "line",
                data: { labels, datasets },
                options,
            });
        }
    };

    const loadTimeRange = async (range) => {
        if (!endpoint || !userId) return;
        activeRange = range;

        if (activeController) {
            activeController.abort();
        }
        activeController = new AbortController();
        showChartView("loading");

        try {
            const url = `${endpoint}?userId=${encodeURIComponent(userId)}&timeRange=${encodeURIComponent(range)}`;
            const response = await fetch(url, {
                headers: { Accept: "application/json" },
                signal: activeController.signal,
            });

            if (!response.ok) {
                let message = `Could not load consumption chart (HTTP ${response.status}).`;
                try {
                    const errBody = await response.json();
                    if (errBody?.message) message = errBody.message;
                } catch {
                    // Use default error message.
                }
                summaryEl?.classList.add("d-none");
                showChartView("error", message);
                return;
            }

            const series = await response.json();
            renderChart(series);
        } catch (err) {
            if (err?.name === "AbortError") return;
            summaryEl?.classList.add("d-none");
            showChartView("error", "Could not reach the server to load consumption data.");
        }
    };

    if (dataScript?.textContent) {
        try {
            const initial = JSON.parse(dataScript.textContent);
            if (initial) {
                renderChart(initial);
            }
        } catch {
            // Keep server-rendered state if initial JSON cannot be parsed.
        }
    }

    document.addEventListener("mdms:timerangechange", (event) => {
        if (event.detail?.name !== "end-user-consumption") return;
        const selected = event.detail.range;
        if (selected) {
            loadTimeRange(selected);
        }
    });

    retryBtn?.addEventListener("click", () => {
        loadTimeRange(activeRange);
    });

    const themeObserver = new MutationObserver((mutations) => {
        for (const mutation of mutations) {
            if (mutation.attributeName === "data-mdms-theme" && currentSeries) {
                renderChart(currentSeries);
                break;
            }
        }
    });
    themeObserver.observe(document.documentElement, { attributes: true });

    const dashboardRoot = document.getElementById("end-user-dashboard-root");
    const liveEndpoint = dashboardRoot?.dataset?.liveEndpoint;
    if (liveEndpoint) {
        let liveInFlight = false;
        const syncLiveDashboard = async () => {
            if (liveInFlight || document.visibilityState !== "visible") return;
            liveInFlight = true;
            try {
                const url = `${liveEndpoint}?timeRange=${encodeURIComponent(activeRange)}`;
                const response = await fetch(url, { headers: { Accept: "application/json" } });
                if (response.status === 401) {
                    window.location.replace("/session-expired");
                    return;
                }
                if (!response.ok) return;
                const payload = await response.json();

                const lastSyncedEl = dashboardRoot.querySelector("[data-live-last-synced]");
                if (lastSyncedEl && payload.lastSyncedLabel) {
                    lastSyncedEl.textContent = payload.lastSyncedLabel;
                }

                const meterEl = dashboardRoot.querySelector("[data-live-source-meter]");
                if (meterEl && payload.sourceMeterText) {
                    meterEl.textContent = payload.sourceMeterText;
                }

                const sourceLabelEl = dashboardRoot.querySelector("[data-live-source-label]");
                if (sourceLabelEl) {
                    if (payload.lastReadingSource) {
                        sourceLabelEl.textContent = payload.lastReadingSource;
                        sourceLabelEl.classList.remove("d-none");
                    } else {
                        sourceLabelEl.textContent = "";
                        sourceLabelEl.classList.add("d-none");
                    }
                }

                if (Array.isArray(payload.summaryCards)) {
                    const cardElements = dashboardRoot.querySelectorAll("[data-stat-card]");
                    payload.summaryCards.forEach((item, index) => {
                        const cardEl = cardElements[index];
                        if (!cardEl) return;
                        const valEl = cardEl.querySelector("[data-stat-value]");
                        const hintEl = cardEl.querySelector("[data-stat-hint]");
                        if (valEl && item.value !== undefined) valEl.textContent = item.value;
                        if (hintEl) {
                            if (item.hint) {
                                hintEl.textContent = item.hint;
                                hintEl.classList.remove("d-none");
                            } else {
                                hintEl.textContent = "";
                                hintEl.classList.add("d-none");
                            }
                        }
                    });
                }

                if (payload.unreadCount !== null && payload.unreadCount !== undefined) {
                    window.mdmsSyncHeaderNotificationCount?.(payload.unreadCount);
                }

                if (payload.chart) {
                    renderChart(payload.chart);
                }
            } catch {
                // Silent background live refresh ignores transient network failures.
            } finally {
                liveInFlight = false;
            }
        };

        if (window.mdmsRealtime && typeof window.mdmsRealtime.subscribe === "function") {
            window.mdmsRealtime.subscribe({
                eventTypes: ["ReadingIngested", "BillGenerated", "BillOverdue", "PaymentCompleted"],
                debounceMs: 600,
                onInvalidate: syncLiveDashboard,
            });
        } else {
            const pollTimer = window.setInterval(syncLiveDashboard, 10000);
            document.addEventListener("visibilitychange", () => {
                if (document.visibilityState === "visible") {
                    void syncLiveDashboard();
                }
            });
            window.addEventListener("beforeunload", () => window.clearInterval(pollTimer));
        }
    }
})();
