(() => {
    const registry = new Map();
    const defaultTokens = ["--chart-1", "--chart-2", "--chart-3", "--chart-4", "--chart-5"];

    const readToken = (name, fallback) => {
        const value = getComputedStyle(document.documentElement).getPropertyValue(name).trim();
        return value || fallback;
    };

    const resolvePalette = () => ({
        series: defaultTokens.map((token, idx) => readToken(token, `hsl(${idx * 60}, 65%, 50%)`)),
        grid: readToken("--chart-grid", "rgba(128, 128, 128, 0.2)"),
        mutedText: readToken("--muted-foreground", "#6b7280"),
        foreground: readToken("--foreground", "#111827"),
        popoverBg: readToken("--popover", "#ffffff"),
        popoverText: readToken("--popover-foreground", "#111827"),
        border: readToken("--border", "#e5e7eb"),
        fontFamily: readToken("font-family", "Geist, ui-sans-serif, system-ui, sans-serif"),
    });

    const resolveColor = (dataset, index, palette) => {
        if (dataset.colorToken) {
            return readToken(dataset.colorToken, palette.series[index % palette.series.length]);
        }
        const paletteIdx = typeof dataset.colorIndex === "number" ? dataset.colorIndex : index;
        return palette.series[Math.abs(paletteIdx) % palette.series.length];
    };

    const normalizeType = (type) => {
        const value = (type || "bar").toLowerCase();
        return value === "line" || value === "doughnut" ? value : "bar";
    };

    const buildChartOptions = (config, palette) => {
        const chartType = normalizeType(config.type);
        const isCircular = chartType === "doughnut";
        const unitSuffix = config.unit ? ` ${config.unit}` : "";

        const datasets = (config.datasets || []).map((ds, idx) => {
            if (isCircular) {
                const bgColors = (ds.data || []).map((_, pointIdx) => {
                    const token = Array.isArray(ds.pointColorTokens) ? ds.pointColorTokens[pointIdx] : null;
                    if (token) {
                        return readToken(token, palette.series[pointIdx % palette.series.length]);
                    }
                    return palette.series[pointIdx % palette.series.length];
                });
                return {
                    label: ds.label || "",
                    data: ds.data || [],
                    backgroundColor: bgColors,
                    borderColor: palette.popoverBg,
                    borderWidth: 2,
                    hoverOffset: 4,
                };
            }

            const color = resolveColor(ds, idx, palette);
            if (chartType === "line") {
                return {
                    label: ds.label || "",
                    data: ds.data || [],
                    borderColor: color,
                    backgroundColor: ds.fill ? `color-mix(in oklab, ${color} 18%, transparent)` : color,
                    fill: Boolean(ds.fill),
                    tension: 0.3,
                    borderWidth: 2,
                    pointRadius: 3,
                    pointHoverRadius: 5,
                };
            }

            return {
                label: ds.label || "",
                data: ds.data || [],
                backgroundColor: color,
                borderRadius: 6,
                borderSkipped: false,
                maxBarThickness: 36,
            };
        });

        const options = {
            responsive: true,
            maintainAspectRatio: false,
            interaction: {
                mode: isCircular ? "nearest" : "index",
                intersect: isCircular,
            },
            plugins: {
                legend: {
                    display: config.showLegend !== false,
                    position: isCircular ? "bottom" : "top",
                    labels: {
                        color: palette.mutedText,
                        usePointStyle: true,
                        boxWidth: 8,
                        font: { family: palette.fontFamily, size: 12 },
                    },
                },
                tooltip: {
                    backgroundColor: palette.popoverBg,
                    titleColor: palette.popoverText,
                    bodyColor: palette.popoverText,
                    borderColor: palette.border,
                    borderWidth: 1,
                    padding: 10,
                    callbacks: {
                        label: (ctx) => {
                            const label = ctx.dataset.label ? `${ctx.dataset.label}: ` : "";
                            const val = typeof ctx.parsed === "object" ? ctx.parsed.y : ctx.parsed;
                            const formatted = typeof val === "number" ? val.toLocaleString() : val;
                            return `${label}${formatted}${unitSuffix}`;
                        },
                    },
                },
            },
        };

        if (isCircular) {
            options.cutout = "66%";
        } else {
            options.scales = {
                x: {
                    stacked: Boolean(config.stacked),
                    grid: { display: false },
                    ticks: {
                        color: palette.mutedText,
                        font: { family: palette.fontFamily, size: 11 },
                    },
                },
                y: {
                    stacked: Boolean(config.stacked),
                    beginAtZero: true,
                    grid: { color: palette.grid },
                    border: { display: false },
                    ticks: {
                        color: palette.mutedText,
                        font: { family: palette.fontFamily, size: 11 },
                        callback: (value) => {
                            const formatted = typeof value === "number" ? value.toLocaleString() : value;
                            return config.unit ? `${formatted} ${config.unit}` : formatted;
                        },
                    },
                },
            };
        }

        return {
            type: chartType,
            data: {
                labels: config.labels || [],
                datasets,
            },
            options,
        };
    };

    const resolveCanvas = (target) => {
        if (target instanceof HTMLCanvasElement) return target;
        if (typeof target === "string") return document.getElementById(target);
        return null;
    };

    const destroy = (target) => {
        const canvas = resolveCanvas(target);
        if (!canvas) return;
        const existing = registry.get(canvas.id)?.instance || window.Chart?.getChart?.(canvas);
        if (existing) {
            existing.destroy();
            registry.delete(canvas.id);
        }
    };

    const init = (target, config) => {
        if (typeof window.Chart !== "function") {
            console.warn("MDMS Charts: Chart.js is not loaded.");
            return null;
        }
        const canvas = resolveCanvas(target);
        if (!canvas || !config) return null;

        destroy(canvas);
        const palette = resolvePalette();
        const chartConfig = buildChartOptions(config, palette);
        const instance = new window.Chart(canvas.getContext("2d"), chartConfig);
        registry.set(canvas.id, { instance, config });
        return instance;
    };

    const update = (target, nextConfig) => {
        const canvas = resolveCanvas(target);
        if (!canvas) return null;
        const entry = registry.get(canvas.id);
        if (!entry || normalizeType(entry.config.type) !== normalizeType(nextConfig.type)) {
            return init(canvas, nextConfig);
        }

        const palette = resolvePalette();
        const built = buildChartOptions(nextConfig, palette);
        entry.instance.data = built.data;
        entry.instance.options = built.options;
        entry.config = nextConfig;
        entry.instance.update();
        return entry.instance;
    };

    const refreshTheme = () => {
        if (registry.size === 0) return;
        const palette = resolvePalette();
        registry.forEach((entry) => {
            const built = buildChartOptions(entry.config, palette);
            entry.instance.data = built.data;
            entry.instance.options = built.options;
            entry.instance.update("none");
        });
    };

    const initAll = (root = document) => {
        root.querySelectorAll("canvas[data-mdms-chart]").forEach((canvas) => {
            const raw = canvas.dataset.mdmsChart;
            if (!raw) return;
            try {
                const config = JSON.parse(raw);
                init(canvas, config);
            } catch (err) {
                console.warn(`MDMS Charts: invalid JSON config on #${canvas.id}`, err);
            }
        });
    };

    const observer = new MutationObserver((mutations) => {
        if (mutations.some((m) => m.attributeName === "data-mdms-theme")) {
            refreshTheme();
        }
    });
    observer.observe(document.documentElement, {
        attributes: true,
        attributeFilter: ["data-mdms-theme"],
    });

    if (document.readyState === "loading") {
        document.addEventListener("DOMContentLoaded", () => initAll());
    } else {
        initAll();
    }

    window.mdmsCharts = {
        init,
        update,
        destroy,
        initAll,
        refreshTheme,
        get: (target) => {
            const canvas = resolveCanvas(target);
            return canvas ? registry.get(canvas.id)?.instance ?? null : null;
        },
    };
})();
