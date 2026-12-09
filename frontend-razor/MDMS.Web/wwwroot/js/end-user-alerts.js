(() => {
    const root = document.getElementById("end-user-alerts-root");
    if (!root) return;

    const liveEndpoint = root.dataset.liveEndpoint;
    let liveInFlight = false;

    const createIconSvg = (iconKey) => {
        const ns = "http://www.w3.org/2000/svg";
        const svg = document.createElementNS(ns, "svg");
        svg.setAttribute("viewBox", "0 0 24 24");

        const path = (d) => {
            const el = document.createElementNS(ns, "path");
            el.setAttribute("d", d);
            svg.appendChild(el);
        };

        if (iconKey === "credit-card") {
            const rect = document.createElementNS(ns, "rect");
            rect.setAttribute("x", "2");
            rect.setAttribute("y", "5");
            rect.setAttribute("width", "20");
            rect.setAttribute("height", "14");
            rect.setAttribute("rx", "2");
            svg.appendChild(rect);
            path("M2 10h20");
        } else if (iconKey === "check-circle") {
            const circle = document.createElementNS(ns, "circle");
            circle.setAttribute("cx", "12");
            circle.setAttribute("cy", "12");
            circle.setAttribute("r", "10");
            svg.appendChild(circle);
            path("m9 12 2 2 4-4");
        } else if (iconKey === "wrench") {
            path("M14.7 6.3a1 1 0 0 0 0 1.4l1.6 1.6a1 1 0 0 0 1.4 0l3.77-3.77a6 6 0 0 1-7.94 7.94l-6.91 6.91a2.12 2.12 0 0 1-3-3l6.91-6.91a6 6 0 0 1 7.94-7.94l-3.76 3.76Z");
        } else if (iconKey === "zap") {
            path("M13 2 3 14h9l-1 8 10-12h-9l1-8Z");
        } else {
            path("M20.5 13a8.5 8.5 0 1 0-17 0v5.25A1.75 1.75 0 0 0 5.25 20h13.5a1.75 1.75 0 0 0 1.75-1.75Z");
            path("m12 13 4-4");
        }
        return svg;
    };

    const syncUnreadControls = (unreadCount, totalCountLabel) => {
        window.mdmsSyncHeaderNotificationCount?.(unreadCount);

        const unreadPill = root.querySelector(".alerts-unread-pill");
        if (unreadPill) {
            unreadPill.textContent = String(unreadCount);
            unreadPill.hidden = unreadCount === 0;
        }

        const readAllForm = root.querySelector("[data-alerts-read-all-form]");
        if (readAllForm) {
            readAllForm.hidden = unreadCount === 0;
        }

        const countEl = root.querySelector("[data-alerts-count]");
        if (countEl && totalCountLabel) {
            countEl.textContent = totalCountLabel;
        }
    };

    const renderAlertItems = (payload) => {
        syncUnreadControls(payload.unreadCount ?? 0, payload.totalCountLabel);

        const listEl = root.querySelector("[data-alerts-list]");
        if (!Array.isArray(payload.items)) return;

        if (!listEl && payload.items.length > 0) {
            window.location.reload();
            return;
        }
        if (listEl && payload.items.length === 0) {
            window.location.reload();
            return;
        }
        if (!listEl) return;

        const token = document.querySelector("meta[name='mdms-antiforgery']")?.getAttribute("content") ?? "";
        const filter = root.dataset.filter || "All";
        const page = root.dataset.page || "1";

        listEl.replaceChildren();
        payload.items.forEach((item) => {
            const article = document.createElement("article");
            article.className = `alert-row ${item.isRead ? "is-read" : "is-unread"}`;
            article.setAttribute("role", "listitem");
            article.dataset.alertItemId = String(item.notificationId);

            const iconSpan = document.createElement("span");
            iconSpan.className = `alert-row-icon ${item.isRead ? "" : "is-unread"}`;
            iconSpan.setAttribute("aria-hidden", "true");
            iconSpan.appendChild(createIconSvg(item.iconKey));

            const body = document.createElement("div");
            body.className = "alert-row-body";

            const head = document.createElement("div");
            head.className = "alert-row-head";

            const h2 = document.createElement("h2");
            h2.className = "alert-row-title";
            h2.textContent = item.title || "";
            head.appendChild(h2);

            if (!item.isRead) {
                const newBadge = document.createElement("span");
                newBadge.className = "alert-new-badge";
                newBadge.setAttribute("data-alert-new-badge", "");
                newBadge.textContent = "New";
                head.appendChild(newBadge);
            }

            const typeChip = document.createElement("span");
            typeChip.className = "alert-type-chip";
            typeChip.textContent = item.typeLabel || "";
            head.appendChild(typeChip);

            if (Array.isArray(item.deliveries)) {
                item.deliveries.forEach((d) => {
                    const pill = document.createElement("span");
                    pill.className = `alert-delivery-pill tone-${d.tone || "neutral"}`;
                    if (d.tooltip) pill.title = d.tooltip;
                    pill.textContent = `${d.channelLabel}: ${d.statusLabel}`;
                    head.appendChild(pill);
                });
            }

            const p = document.createElement("p");
            p.className = "alert-row-message";
            p.textContent = item.message || "";

            const time = document.createElement("time");
            time.className = "alert-row-time num";
            if (item.createdAtIso) time.setAttribute("datetime", item.createdAtIso);
            time.textContent = item.createdAtLabel || "";

            body.append(head, p, time);
            article.append(iconSpan, body);

            if (!item.isRead && token) {
                const controls = document.createElement("div");
                controls.style.display = "flex";
                controls.style.alignItems = "center";
                controls.style.gap = "0.5rem";
                controls.setAttribute("data-alert-read-controls", "");

                const form = document.createElement("form");
                form.method = "post";
                form.action = `/user/alerts/${encodeURIComponent(item.notificationId)}/read`;
                form.style.display = "inline";
                form.setAttribute("data-alerts-read-one-form", "");

                const af = document.createElement("input");
                af.type = "hidden";
                af.name = "__RequestVerificationToken";
                af.value = token;

                const fInput = document.createElement("input");
                fInput.type = "hidden";
                fInput.name = "filter";
                fInput.value = filter;

                const pInput = document.createElement("input");
                pInput.type = "hidden";
                pInput.name = "page";
                pInput.value = page;

                const btn = document.createElement("button");
                btn.type = "submit";
                btn.className = "button button-ghost";
                btn.textContent = "Mark read";

                form.append(af, fInput, pInput, btn);

                const dot = document.createElement("span");
                dot.className = "alert-unread-dot";
                dot.setAttribute("role", "img");
                dot.setAttribute("aria-label", "Unread notification");

                controls.append(form, dot);
                article.appendChild(controls);
            }

            listEl.appendChild(article);
        });
    };

    const refreshAlertsLive = async () => {
        if (!liveEndpoint || liveInFlight || document.visibilityState !== "visible") return;
        liveInFlight = true;
        try {
            const params = new URLSearchParams({
                filter: root.dataset.filter || "All",
                page: root.dataset.page || "1",
            });
            const response = await fetch(`${liveEndpoint}?${params.toString()}`, {
                headers: { Accept: "application/json" }
            });
            if (response.status === 401) {
                window.location.replace("/session-expired");
                return;
            }
            if (!response.ok) return;
            const payload = await response.json();
            renderAlertItems(payload);
        } catch {
            // Transient background poll errors do not overwrite rendered UI.
        } finally {
            liveInFlight = false;
        }
    };

    root.addEventListener("submit", async (event) => {
        const form = event.target;
        if (!(form instanceof HTMLFormElement)) return;
        const isOne = form.hasAttribute("data-alerts-read-one-form");
        const isAll = form.hasAttribute("data-alerts-read-all-form");
        if (!isOne && !isAll) return;

        event.preventDefault();
        const btn = form.querySelector("button[type='submit']");
        if (btn) btn.disabled = true;

        try {
            const response = await fetch(form.action, {
                method: "POST",
                body: new FormData(form),
                headers: {
                    "X-MDMS-Notification-Partial": "1",
                    "Accept": "application/json",
                },
            });
            if (!response.ok) {
                form.submit();
                return;
            }
            const payload = await response.json();
            window.mdmsSyncHeaderNotificationCount?.(payload.unreadCount);
            if (isAll && payload.message) {
                window.mdmsToast?.(payload.message);
            }
            await refreshAlertsLive();
        } catch {
            if (btn) btn.disabled = false;
            form.submit();
        }
    });

    document.addEventListener("mdms:notifications-header-updated", () => {
        void refreshAlertsLive();
    });

    if (liveEndpoint) {
        if (window.mdmsRealtime && typeof window.mdmsRealtime.subscribe === "function") {
            window.mdmsRealtime.subscribe({
                eventTypes: ["NotificationCreated", "NotificationUpdated", "AlertCreated", "AlertLifecycleChanged"],
                debounceMs: 400,
                onInvalidate: refreshAlertsLive,
            });
        } else {
            const pollTimer = window.setInterval(refreshAlertsLive, 10000);
            document.addEventListener("visibilitychange", () => {
                if (document.visibilityState === "visible") {
                    void refreshAlertsLive();
                }
            });
            window.addEventListener("beforeunload", () => window.clearInterval(pollTimer));
        }
    }
})();
