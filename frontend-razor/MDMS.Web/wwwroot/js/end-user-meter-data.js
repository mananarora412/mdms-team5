(() => {
    const form = document.getElementById("meter-data-filter-form");
    const rangeInput = document.getElementById("meter-time-range-input");
    const meterSelect = document.getElementById("meter-filter");
    const fromInput = document.getElementById("usage-from");
    const toInput = document.getElementById("usage-to");
    const dateErrorEl = document.getElementById("meter-date-range-error");

    const validateDates = () => {
        if (!(fromInput instanceof HTMLInputElement) || !(toInput instanceof HTMLInputElement)) {
            return true;
        }

        const from = fromInput.value.trim();
        const to = toInput.value.trim();
        let message = "";

        if ((from && !to) || (!from && to)) {
            message = "Please provide both From and To dates together, or clear both.";
        } else if (from && to && from > to) {
            message = "From date cannot be later than To date.";
        }

        const hasError = Boolean(message);
        fromInput.classList.toggle("is-input-error", hasError);
        toInput.classList.toggle("is-input-error", hasError);

        if (dateErrorEl) {
            dateErrorEl.textContent = message;
            dateErrorEl.classList.toggle("d-none", !hasError);
        }

        return !hasError;
    };

    form?.addEventListener("submit", (event) => {
        if (!validateDates()) {
            event.preventDefault();
            if (fromInput instanceof HTMLInputElement) {
                fromInput.focus();
            }
        }
    });

    [fromInput, toInput].forEach((input) => {
        input?.addEventListener("input", () => {
            if (dateErrorEl && !dateErrorEl.classList.contains("d-none")) {
                validateDates();
            }
        });
        input?.addEventListener("change", () => {
            if (validateDates()) {
                form?.submit();
            }
        });
    });

    meterSelect?.addEventListener("change", () => {
        if (validateDates()) {
            form?.submit();
        }
    });

    document.addEventListener("mdms:timerangechange", (event) => {
        if (event.detail?.name !== "end-user-meter-data") return;
        const selected = event.detail.range;
        if (rangeInput instanceof HTMLInputElement && selected) {
            rangeInput.value = selected;
            if (validateDates()) {
                form?.submit();
            }
        }
    });

    const canvas = document.getElementById("meter-data-comparison-chart");
    const dataScript = document.getElementById("meter-data-chart-json");
    if (!(canvas instanceof HTMLCanvasElement) || !dataScript?.textContent || typeof Chart === "undefined") {
        return;
    }

    let series = null;
    try {
        series = JSON.parse(dataScript.textContent);
    } catch {
        return;
    }

    if (!series || !Array.isArray(series.points) || series.points.length === 0) {
        return;
    }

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

    const numberFormatter = new Intl.NumberFormat("en-IN", {
        minimumFractionDigits: 2,
        maximumFractionDigits: 2,
    });

    let chartInstance = null;
    const formatRange = (from, to) => {
        if (!from || !to) return "";
        const fmt = (value) => new Intl.DateTimeFormat("en-IN", { day: "numeric", month: "short", year: "numeric", timeZone: "UTC" }).format(new Date(`${value}T00:00:00Z`));
        return from === to ? fmt(from) : `${fmt(from)} – ${fmt(to)}`;
    };

    const renderComparisonChart = () => {
        const theme = {
            chart1: resolveCssColor("var(--chart-1)"),
            chart4: resolveCssColor("var(--chart-4)"),
            grid: resolveCssColor("var(--chart-grid)"),
            ticks: resolveCssColor("var(--subtle-foreground)"),
            card: resolveCssColor("var(--card)"),
            popover: resolveCssColor("var(--popover)"),
            foreground: resolveCssColor("var(--foreground)"),
            mutedForeground: resolveCssColor("var(--muted-foreground)"),
            border: resolveCssColor("var(--border)"),
        };

        const labels = series.points.map((p) => p.label);
        const currentValues = series.points.map((p) => (p.hasData ? Number(p.currentKwh) : null));
        const previousValues = series.points.map((p) => Number(p.previousKwh ?? 0));
        const singlePoint = series.points.length === 1;
        const unit = series.unit || "kWh";
        const currentRange = formatRange(series.from, series.to);
        const previousRange = formatRange(series.previousFrom, series.previousTo);
        const currentLegendEl = document.querySelector("[data-current-period-label]");
        const previousLegendEl = document.querySelector("[data-previous-period-label]");
        const currentLabel = `${currentLegendEl?.dataset.baseLabel || "Current"}${currentRange ? ` (${currentRange})` : ""}`;
        const previousLabel = `${previousLegendEl?.dataset.baseLabel || "Previous"}${previousRange ? ` (${previousRange})` : ""}`;
        if (currentLegendEl) currentLegendEl.textContent = currentLabel;
        if (previousLegendEl) previousLegendEl.textContent = previousLabel;

        const datasets = [
            {
                label: previousLabel,
                data: previousValues,
                borderColor: theme.chart4,
                borderWidth: 1.5,
                borderDash: [5, 4],
                fill: false,
                tension: 0.3,
                pointRadius: singlePoint ? 3 : 0,
                pointBackgroundColor: theme.chart4,
                pointHoverRadius: 3,
                order: 2,
            },
            {
                label: currentLabel,
                data: currentValues,
                borderColor: theme.chart1,
                borderWidth: 2,
                fill: false,
                tension: 0.3,
                spanGaps: false,
                pointRadius: singlePoint ? 4 : 0,
                pointBackgroundColor: theme.chart1,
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
                    grid: { display: false },
                    border: { display: false },
                    ticks: {
                        color: theme.ticks,
                        font: { size: 11 },
                        maxRotation: 0,
                        autoSkip: true,
                    },
                },
                y: {
                    beginAtZero: true,
                    border: { display: false },
                    grid: { color: theme.grid },
                    ticks: {
                        color: theme.ticks,
                        font: { size: 11 },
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

    renderComparisonChart();

    const themeObserver = new MutationObserver((mutations) => {
        for (const mutation of mutations) {
            if (mutation.attributeName === "data-mdms-theme") {
                renderComparisonChart();
                break;
            }
        }
    });
    themeObserver.observe(document.documentElement, { attributes: true });

    const root = document.getElementById("end-user-meter-data-root");
    const liveEndpoint = root?.dataset?.liveEndpoint;
    const hasDateError = root?.dataset?.hasDateError === "true";

    if (liveEndpoint && !hasDateError) {
        let liveInFlight = false;
        const refreshMeterDataLive = async () => {
            if (liveInFlight || document.visibilityState !== "visible") return;
            liveInFlight = true;
            try {
                const params = new URLSearchParams();
                if (root.dataset.meterId) params.set("meterId", root.dataset.meterId);
                if (root.dataset.timeRange) params.set("timeRange", root.dataset.timeRange);
                if (root.dataset.from) params.set("from", root.dataset.from);
                if (root.dataset.to) params.set("to", root.dataset.to);
                if (root.dataset.page) params.set("page", root.dataset.page);

                const response = await fetch(`${liveEndpoint}?${params.toString()}`, {
                    headers: { Accept: "application/json" }
                });
                if (response.status === 401) {
                    window.location.replace("/session-expired");
                    return;
                }
                if (!response.ok) return;
                const payload = await response.json();

                if (payload.unreadCount !== null && payload.unreadCount !== undefined) {
                    window.mdmsSyncHeaderNotificationCount?.(payload.unreadCount);
                }

                const badgeEl = root.querySelector("[data-readings-badge]");
                if (badgeEl && payload.totalReadingsBadge) {
                    badgeEl.textContent = payload.totalReadingsBadge;
                }

                const tbodyEl = root.querySelector("[data-readings-tbody]");
                if (tbodyEl && Array.isArray(payload.readings) && payload.readings.length > 0) {
                    const showMeter = Boolean(payload.showMeterColumn);
                    tbodyEl.replaceChildren();
                    payload.readings.forEach((item) => {
                        const tr = document.createElement("tr");

                        const tdDate = document.createElement("td");
                        tdDate.className = "num";
                        tdDate.textContent = item.readingTimeLabel || "—";
                        tr.appendChild(tdDate);

                        if (showMeter) {
                            const tdMeter = document.createElement("td");
                            tdMeter.className = "meter-code-cell";
                            tdMeter.textContent = item.meterNumber || "—";
                            tr.appendChild(tdMeter);
                        }

                        const tdVal = document.createElement("td");
                        tdVal.className = "is-right num";
                        tdVal.textContent = item.readingValueLabel || "—";
                        tr.appendChild(tdVal);

                        const tdDiff = document.createElement("td");
                        tdDiff.className = "is-right num";
                        tdDiff.textContent = item.differenceLabel || "—";
                        tr.appendChild(tdDiff);

                        const tdNotes = document.createElement("td");
                        tdNotes.className = "meter-notes-cell";
                        tdNotes.textContent = item.notesLabel || "—";
                        tr.appendChild(tdNotes);

                        tbodyEl.appendChild(tr);
                    });
                }

                if (payload.chart) {
                    series = payload.chart;
                    renderComparisonChart();
                }
            } catch {
                // Keep visible chart and table unchanged on transient polling error.
            } finally {
                liveInFlight = false;
            }
        };

        if (window.mdmsRealtime && typeof window.mdmsRealtime.subscribe === "function") {
            window.mdmsRealtime.subscribe({
                eventTypes: ["ReadingIngested"],
                debounceMs: 600,
                onInvalidate: refreshMeterDataLive,
            });
        } else {
            const pollTimer = window.setInterval(refreshMeterDataLive, 10000);
            document.addEventListener("visibilitychange", () => {
                if (document.visibilityState === "visible") {
                    void refreshMeterDataLive();
                }
            });
            window.addEventListener("beforeunload", () => window.clearInterval(pollTimer));
        }
    }
})();
