(() => {
    const PARTIAL_HEADER = "X-MDMS-Table-Partial";
    const instances = new WeakMap();
    const allContainers = [];
    let lastKnownUrl = new URL(window.location.href);

    const getState = (container) => {
        let state = instances.get(container);
        if (!state) {
            state = {
                abortController: null,
                requestSeq: 0,
            };
            instances.set(container, state);
        }
        return state;
    };

    const getElements = (container) => ({
        form: container.querySelector("[data-async-table-form]"),
        region: container.querySelector("[data-async-table-region]"),
        loading: container.querySelector("[data-async-table-loading]"),
        content: container.querySelector("[data-async-table-content]"),
        badge: container.querySelector("[data-async-table-badge]"),
        resetLink: container.querySelector("[data-async-table-reset]"),
    });

    const isModifiedClick = (event, link) =>
        event.defaultPrevented ||
        event.button !== 0 ||
        event.metaKey ||
        event.ctrlKey ||
        event.shiftKey ||
        event.altKey ||
        (link.target && link.target.toLowerCase() !== "_self") ||
        link.hasAttribute("download");

    const buildUrlFromForm = (container, form) => {
        const action = form.getAttribute("action") || container.dataset.asyncTableUrl || window.location.pathname;
        const url = new URL(action, window.location.origin);
        const formData = new FormData(form);
        for (const [key, rawValue] of formData.entries()) {
            if (typeof rawValue !== "string") continue;
            const trimmed = rawValue.trim();
            if (trimmed.length === 0) continue;
            if (key === "page") continue;
            url.searchParams.set(key, trimmed);
        }
        return url.toString();
    };

    const syncHiddenInput = (form, name, value) => {
        let input = form.querySelector(`input[type="hidden"][name="${CSS.escape(name)}"]`);
        if (value) {
            if (!input) {
                input = document.createElement("input");
                input.type = "hidden";
                input.name = name;
                form.appendChild(input);
            }
            input.value = value;
        } else if (input) {
            input.value = "";
        }
    };

    const syncFormFromUrl = (form, urlString) => {
        if (!form) return;
        const url = new URL(urlString, window.location.origin);
        const params = url.searchParams;

        syncHiddenInput(form, "sortBy", params.get("sortBy") || "");
        syncHiddenInput(form, "sortDir", params.get("sortDir") || "");

        form.querySelectorAll("input:not([type='hidden']), select").forEach((field) => {
            const name = field.getAttribute("name");
            if (!name) return;

            if (params.has(name)) {
                field.value = params.get(name) ?? "";
            } else if (field.tagName === "SELECT") {
                const defaultVal = name === "pageSize" && Array.from(field.options).some((o) => o.value === "10")
                    ? "10"
                    : "";
                field.value = defaultVal;
            } else {
                field.value = "";
            }

            if (field.tagName === "SELECT") {
                field.dispatchEvent(new CustomEvent("mdms:selectsync"));
            }
        });
    };

    const updateHeaderAndReset = (container, partialRoot) => {
        const { badge, resetLink } = getElements(container);
        const badgeText = partialRoot?.dataset.asyncBadgeText?.trim() || "";
        const hasFilters = partialRoot?.dataset.asyncHasFilters === "true";
        const resetUrl = partialRoot?.dataset.asyncResetUrl || "";

        if (badge) {
            if (badgeText) {
                let pill = badge.querySelector(".status-badge, .status-pill");
                if (!pill) {
                    pill = document.createElement("span");
                    pill.className = "status-badge status-neutral";
                    badge.replaceChildren(pill);
                }
                pill.textContent = badgeText;
            } else {
                badge.replaceChildren();
            }
        }

        if (resetLink) {
            resetLink.hidden = !hasFilters;
            if (resetUrl) {
                resetLink.setAttribute("href", resetUrl);
            }
        }
    };

    const showInlineError = (container, content, message, retryUrl) => {
        content.querySelector(".async-table-error-banner")?.remove();

        const banner = document.createElement("section");
        banner.className = "notice notice-error async-table-error-banner mb-3";
        banner.setAttribute("role", "alert");

        const title = document.createElement("strong");
        title.textContent = "Unable to refresh table";

        const body = document.createElement("p");
        body.textContent = message;

        const actions = document.createElement("div");
        actions.className = "d-flex align-items-center gap-3";

        const retryBtn = document.createElement("button");
        retryBtn.type = "button";
        retryBtn.className = "text-link button-link";
        retryBtn.textContent = "Retry";
        retryBtn.addEventListener("click", () => {
            loadTable(container, retryUrl, { pushHistory: false });
        });

        const dismissBtn = document.createElement("button");
        dismissBtn.type = "button";
        dismissBtn.className = "text-link button-link";
        dismissBtn.textContent = "Dismiss";
        dismissBtn.addEventListener("click", () => {
            banner.remove();
        });

        actions.append(retryBtn, dismissBtn);
        banner.append(title, body, actions);
        content.prepend(banner);
    };

    const captureFocusTarget = (content) => {
        const active = document.activeElement;
        if (!(active instanceof Element) || !content.contains(active)) return null;
        if (active.matches("a.sort-link")) {
            return { type: "sort", text: active.textContent?.replace(/[↑↓↕]/g, "").trim() || "" };
        }
        if (active.matches(".pagination a.page-link")) {
            return { type: "page", text: active.textContent?.trim() || "" };
        }
        return { type: "region" };
    };

    const restoreFocusTarget = (content, target) => {
        if (!target) return;
        let el = null;
        if (target.type === "sort" && target.text) {
            el = Array.from(content.querySelectorAll("a.sort-link"))
                .find((a) => (a.textContent?.replace(/[↑↓↕]/g, "").trim() || "") === target.text);
        } else if (target.type === "page" && target.text) {
            el = Array.from(content.querySelectorAll(".pagination a.page-link"))
                .find((a) => (a.textContent?.trim() || "") === target.text);
        }
        if (!(el instanceof HTMLElement)) {
            if (!content.hasAttribute("tabindex")) content.setAttribute("tabindex", "-1");
            el = content;
        }
        el.focus({ preventScroll: true });
    };

    const loadTable = async (container, targetUrl, options = {}) => {
        const { pushHistory = true, syncForm = false } = options;
        const { form, region, loading, content } = getElements(container);
        if (!region || !content) {
            window.location.assign(targetUrl);
            return;
        }

        const state = getState(container);
        state.abortController?.abort();
        const controller = new AbortController();
        state.abortController = controller;
        const seq = ++state.requestSeq;

        region.setAttribute("aria-busy", "true");
        region.classList.add("is-loading");
        if (loading) loading.hidden = false;

        const focusTarget = captureFocusTarget(content);

        try {
            const response = await fetch(targetUrl, {
                method: "GET",
                headers: {
                    [PARTIAL_HEADER]: "1",
                    "Accept": "text/html",
                },
                signal: controller.signal,
                credentials: "same-origin",
            });

            if (seq !== state.requestSeq) return;

            if (response.redirected) {
                window.location.assign(response.url || targetUrl);
                return;
            }

            const html = await response.text();
            const trimmed = html.trimStart();
            if (trimmed.startsWith("<!DOCTYPE") || trimmed.startsWith("<html")) {
                window.location.assign(targetUrl);
                return;
            }

            const template = document.createElement("template");
            template.innerHTML = html;
            const partialRoot = template.content.querySelector("[data-async-table-partial]");

            if (!partialRoot || (!response.ok && response.status !== 400)) {
                showInlineError(
                    container,
                    content,
                    `The server returned an unexpected response (HTTP ${response.status}). Showing the last loaded table.`,
                    targetUrl);
                return;
            }

            window.mdmsCloseRowMenu?.();
            content.replaceChildren(template.content);
            updateHeaderAndReset(container, partialRoot);
            window.mdmsInitUi?.(content);

            if (syncForm && form) {
                syncFormFromUrl(form, targetUrl);
            }

            const resolvedUrl = new URL(targetUrl, window.location.origin);
            if (pushHistory && resolvedUrl.href !== window.location.href) {
                window.history.pushState(
                    { mdmsAsyncTable: true, tableId: container.dataset.asyncTableId || "", url: resolvedUrl.href },
                    "",
                    resolvedUrl.href);
            }
            lastKnownUrl = resolvedUrl;

            restoreFocusTarget(content, focusTarget);
            container.dispatchEvent(new CustomEvent("mdms:tableupdated", {
                bubbles: true,
                detail: { url: resolvedUrl.href },
            }));
        } catch (err) {
            if (err && err.name === "AbortError") return;
            if (seq !== state.requestSeq) return;
            showInlineError(
                container,
                content,
                "Network error while refreshing table data. Check your connection and retry.",
                targetUrl);
        } finally {
            if (seq === state.requestSeq) {
                region.setAttribute("aria-busy", "false");
                region.classList.remove("is-loading");
                if (loading) loading.hidden = true;
            }
        }
    };

    const registerTable = (container) => {
        if (container.dataset.mdmsAsyncInitialized === "true") return;
        container.dataset.mdmsAsyncInitialized = "true";
        allContainers.push(container);

        const { form, resetLink, content } = getElements(container);

        if (form) {
            let searchTimer = null;
            const hasValidDateRange = () => {
                const fromInput = form.querySelector('input[type="date"][name="from"]');
                const toInput = form.querySelector('input[type="date"][name="to"]');
                if (!fromInput || !toInput) return true;
                if (fromInput.value && toInput.value && fromInput.value > toInput.value) {
                    return false;
                }
                return true;
            };
            const triggerFormLoad = () => {
                if (!hasValidDateRange()) return;
                const targetUrl = buildUrlFromForm(container, form);
                loadTable(container, targetUrl, { pushHistory: true });
            };

            form.addEventListener("submit", (event) => {
                event.preventDefault();
                window.clearTimeout(searchTimer);
                triggerFormLoad();
            });

            form.addEventListener("change", (event) => {
                if (!(event.target instanceof Element)) return;
                if (event.target.matches("select, input[type='date'], input[type='checkbox'], input[type='radio']")) {
                    window.clearTimeout(searchTimer);
                    triggerFormLoad();
                }
            });

            form.addEventListener("input", (event) => {
                const target = event.target;
                if (!(target instanceof HTMLInputElement)) return;
                if (target.type === "hidden" || target.type === "date" || target.type === "checkbox" || target.type === "radio") return;
                window.clearTimeout(searchTimer);
                searchTimer = window.setTimeout(triggerFormLoad, 300);
            });
        }

        if (resetLink) {
            resetLink.addEventListener("click", (event) => {
                if (isModifiedClick(event, resetLink)) return;
                event.preventDefault();
                loadTable(container, resetLink.href, { pushHistory: true, syncForm: true });
            });
        }

        container.addEventListener("click", (event) => {
            if (!(event.target instanceof Element)) return;
            if (content && !content.contains(event.target)) return;

            const link = event.target.closest("a.sort-link, .pagination a.page-link, .notice-error a.text-link");
            if (!link || !(link instanceof HTMLAnchorElement)) return;
            if (isModifiedClick(event, link)) return;

            const linkUrl = new URL(link.href, window.location.origin);
            if (linkUrl.origin !== window.location.origin || linkUrl.pathname !== window.location.pathname) return;

            event.preventDefault();
            const isResetOrSort = link.matches("a.sort-link") || link.matches(".notice-error a.text-link");
            loadTable(container, link.href, { pushHistory: true, syncForm: isResetOrSort });
        });
    };

    document.querySelectorAll("[data-mdms-async-table]").forEach(registerTable);

    if (allContainers.length > 0) {
        const pageLevelParams = ["userId", "tab", "year", "detailMeterId", "detailUserId", "returnUrl"];

        window.addEventListener("popstate", () => {
            const nextUrl = new URL(window.location.href);
            if (nextUrl.pathname !== lastKnownUrl.pathname) {
                window.location.reload();
                return;
            }
            const pageParamChanged = pageLevelParams.some(
                (key) => (nextUrl.searchParams.get(key) || "") !== (lastKnownUrl.searchParams.get(key) || ""));
            if (pageParamChanged) {
                window.location.reload();
                return;
            }

            lastKnownUrl = nextUrl;
            allContainers.forEach((container) => {
                loadTable(container, nextUrl.href, { pushHistory: false, syncForm: true });
            });
        });
    }

    window.mdmsRefreshAsyncTables = (selector) => {
        const targets = selector
            ? Array.from(document.querySelectorAll(selector)).filter((el) => allContainers.includes(el))
            : allContainers;
        return Promise.all(
            targets.map((container) =>
                loadTable(container, window.location.href, { pushHistory: false, syncForm: false })));
    };
})();
