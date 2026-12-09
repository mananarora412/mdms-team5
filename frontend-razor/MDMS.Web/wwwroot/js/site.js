(() => {
    const root = document.documentElement;
    const themeKey = "mdms-theme";
    const setTheme = (theme) => {
        const selected = theme === "dark" ? "dark" : "light";
        root.dataset.mdmsTheme = selected;
        try { localStorage.setItem(themeKey, selected); } catch { /* Theme still works when storage is unavailable. */ }
        const button = document.querySelector("[data-theme-toggle]");
        if (button) {
            button.setAttribute("aria-checked", selected === "dark" ? "true" : "false");
        }
    };

    try {
        const savedTheme = localStorage.getItem(themeKey);
        if (savedTheme) setTheme(savedTheme);
    } catch { /* Default to light theme if browser storage is unavailable. */ }

    const getAntiforgeryToken = () =>
        document.querySelector("meta[name='mdms-antiforgery']")?.getAttribute("content") ?? "";

    const authenticatedUserId = document.body?.dataset?.mdmsUserId || "";

    const persistUiPreference = async (payload) => {
        if (!authenticatedUserId) return false;
        const token = getAntiforgeryToken();
        if (!token) return false;
        try {
            const response = await fetch("/profile/preferences", {
                method: "POST",
                headers: {
                    "Content-Type": "application/json",
                    "RequestVerificationToken": token,
                },
                body: JSON.stringify(payload),
            });
            if (response.status === 401) {
                window.location.replace("/session-expired");
                return false;
            }
            return response.ok;
        } catch {
            return false;
        }
    };

    document.querySelector("[data-theme-toggle]")?.addEventListener("click", () => {
        const nextTheme = root.dataset.mdmsTheme === "dark" ? "light" : "dark";
        setTheme(nextTheme);
        void persistUiPreference({ preferredTheme: nextTheme });
    });

    const shell = document.querySelector(".app-frame");
    const sidebarToggle = document.querySelector("[data-sidebar-toggle]");
    const sidebar = shell?.querySelector(".role-sidebar");
    const mobileSidebar = window.matchMedia("(max-width: 1023px)");
    let sidebarReturnFocus = null;
    const syncSidebarAccessibility = () => {
        if (!sidebar) return;
        const hidden = mobileSidebar.matches && !(shell?.classList.contains("sidebar-open") ?? false);
        sidebar.inert = hidden;
        sidebar.setAttribute("aria-hidden", String(hidden));
    };
    syncSidebarAccessibility();
    mobileSidebar.addEventListener("change", syncSidebarAccessibility);
    const closeSidebar = () => {
        const wasOpen = shell?.classList.contains("sidebar-open") ?? false;
        shell?.classList.remove("sidebar-open");
        sidebarToggle?.setAttribute("aria-expanded", "false");
        syncSidebarAccessibility();
        if (wasOpen) (sidebarReturnFocus instanceof HTMLElement ? sidebarReturnFocus : sidebarToggle)?.focus();
    };
    sidebarToggle?.addEventListener("click", () => {
        const isOpen = !(shell?.classList.contains("sidebar-open") ?? false);
        if (isOpen) sidebarReturnFocus = document.activeElement;
        shell?.classList.toggle("sidebar-open", isOpen);
        sidebarToggle.setAttribute("aria-expanded", String(isOpen));
        syncSidebarAccessibility();
        if (isOpen) shell?.querySelector(".sidebar-link")?.focus();
    });
    document.querySelector("[data-sidebar-close]")?.addEventListener("click", closeSidebar);
    document.addEventListener("keydown", (event) => {
        if (event.key === "Escape") {
            closeSidebar();
            document.querySelectorAll("dialog[open]").forEach((dialog) => dialog.close());
            document.querySelectorAll(".header-menu[open]").forEach((menu) => menu.removeAttribute("open"));
        }
        if (event.key === "Tab" && shell?.classList.contains("sidebar-open")) {
            const focusable = [...shell.querySelectorAll(".role-sidebar a[href], .role-sidebar button:not(:disabled)")];
            if (focusable.length === 0) return;
            const first = focusable[0];
            const last = focusable[focusable.length - 1];
            if (event.shiftKey && document.activeElement === first) {
                event.preventDefault();
                last.focus();
            } else if (!event.shiftKey && document.activeElement === last) {
                event.preventDefault();
                first.focus();
            }
        }
    });

    document.addEventListener("click", (event) => {
        if (!(event.target instanceof Element)) return;
        const trigger = event.target.closest("[data-dialog-target]");
        if (!trigger) return;
        const dialog = document.getElementById(trigger.dataset.dialogTarget);
        if (dialog instanceof HTMLDialogElement) dialog.showModal();
    });

    let activeRowMenu = null;
    const closeActiveRowMenu = (restoreFocus = false) => {
        if (!activeRowMenu) return;
        const { trigger, popover } = activeRowMenu;
        popover.hidden = true;
        popover.style.top = "";
        popover.style.left = "";
        trigger.setAttribute("aria-expanded", "false");
        activeRowMenu = null;
        if (restoreFocus) trigger.focus();
    };
    window.mdmsCloseRowMenu = () => closeActiveRowMenu(false);

    const positionRowMenu = (trigger, popover) => {
        const rect = trigger.getBoundingClientRect();
        popover.hidden = false;
        const menuWidth = popover.offsetWidth || 168;
        const menuHeight = popover.offsetHeight || 120;
        const spaceBelow = window.innerHeight - rect.bottom;
        const openAbove = spaceBelow < menuHeight + 12 && rect.top > menuHeight + 12;
        const top = openAbove ? Math.max(8, rect.top - menuHeight - 6) : Math.min(window.innerHeight - menuHeight - 8, rect.bottom + 6);
        const left = Math.max(8, Math.min(window.innerWidth - menuWidth - 8, rect.right - menuWidth));
        popover.style.top = `${top}px`;
        popover.style.left = `${left}px`;
    };

    document.addEventListener("click", (event) => {
        if (!(event.target instanceof Element)) return;
        const trigger = event.target.closest("[data-row-menu-trigger]");
        if (trigger) {
            const container = trigger.closest("[data-row-menu]");
            const popover = container?.querySelector("[data-row-menu-popover]");
            if (!popover) return;
            const isSame = activeRowMenu?.popover === popover;
            closeActiveRowMenu(false);
            if (!isSame) {
                trigger.setAttribute("aria-expanded", "true");
                activeRowMenu = { trigger, popover };
                positionRowMenu(trigger, popover);
            }
            return;
        }
        if (activeRowMenu) {
            if (event.target.closest("[data-row-menu-popover] [role='menuitem']")) {
                closeActiveRowMenu(false);
            } else if (!activeRowMenu.popover.contains(event.target)) {
                closeActiveRowMenu(false);
            }
        }
    });

    document.addEventListener("keydown", (event) => {
        if (event.key === "Escape" && activeRowMenu) {
            closeActiveRowMenu(true);
        }
    });

    window.addEventListener("resize", () => closeActiveRowMenu(false));
    document.addEventListener("scroll", () => closeActiveRowMenu(false), true);

    document.querySelectorAll("[data-language-option]").forEach((option) => {
        option.addEventListener("click", async () => {
            const selectedCode = option.dataset.languageOption;
            const selectedLabel = option.dataset.languageLabel;
            const current = document.querySelector("[data-current-language]");
            if (current && selectedCode) current.textContent = selectedCode;
            document.querySelectorAll("[data-language-option]").forEach((item) => {
                item.setAttribute("aria-pressed", String(item === option));
            });
            const menu = option.closest("details");
            const selectLabelPrefix = menu?.dataset.languageSelectLabel || "Select language";
            const errorMessage = menu?.dataset.languageError || "Could not save language preference.";
            if (selectedLabel) {
                menu?.querySelector("summary")?.setAttribute("aria-label", `${selectLabelPrefix}: ${selectedLabel}`);
                menu?.removeAttribute("open");
                menu?.querySelector("summary")?.focus();
            }
            if (selectedCode && authenticatedUserId) {
                const ok = await persistUiPreference({ preferredLanguage: selectedCode });
                if (ok) {
                    window.location.reload();
                } else {
                    window.mdmsToast?.(errorMessage);
                }
            }
        });
    });

    document.addEventListener("click", (event) => {
        if (!(event.target instanceof Element)) return;
        document.querySelectorAll(".header-menu[open]").forEach((menu) => {
            if (!menu.contains(event.target)) menu.removeAttribute("open");
        });
    });

    document.querySelectorAll("[data-time-range]").forEach((control) => {
        control.querySelectorAll("[data-range]").forEach((button) => {
            button.addEventListener("click", () => {
                control.querySelectorAll("[data-range]").forEach((option) => {
                    const active = option === button;
                    option.classList.toggle("is-selected", active);
                    option.setAttribute("aria-pressed", String(active));
                });
                document.dispatchEvent(new CustomEvent("mdms:timerangechange", {
                    detail: { name: control.dataset.timeRange, range: button.dataset.range }
                }));
            });
        });
    });

    window.mdmsToast = (message) => {
        const region = document.getElementById("toast-region");
        if (!region || typeof message !== "string" || !message.trim()) return;
        const toast = document.createElement("div");
        toast.className = "toast-message";
        toast.setAttribute("role", "status");
        toast.textContent = message;
        region.append(toast);
        window.setTimeout(() => toast.remove(), 4000);
    };

    // Progressive enhancement for <select class="form-select"> so option popovers match the Lovable theme.
    let activeSelect = null;
    const closeActiveSelect = (restoreFocus = false) => {
        if (!activeSelect) return;
        const { trigger, popover } = activeSelect;
        popover.hidden = true;
        popover.style.top = "";
        popover.style.left = "";
        popover.style.minWidth = "";
        trigger.setAttribute("aria-expanded", "false");
        activeSelect = null;
        if (restoreFocus) trigger.focus();
    };

    const positionSelectPopover = (trigger, popover) => {
        const rect = trigger.getBoundingClientRect();
        popover.hidden = false;
        popover.style.minWidth = `${rect.width}px`;
        const menuHeight = Math.min(248, popover.scrollHeight || 200);
        const spaceBelow = window.innerHeight - rect.bottom;
        const openAbove = spaceBelow < menuHeight + 12 && rect.top > menuHeight + 12;
        const top = openAbove ? Math.max(8, rect.top - menuHeight - 6) : Math.min(window.innerHeight - menuHeight - 8, rect.bottom + 6);
        const left = Math.max(8, Math.min(window.innerWidth - rect.width - 8, rect.left));
        popover.style.top = `${top}px`;
        popover.style.left = `${left}px`;
    };

    const enhanceSelects = (scope = document) => {
        if (!(scope instanceof Element || scope instanceof Document)) return;
        scope.querySelectorAll("select.form-select").forEach((nativeSelect) => {
            if (nativeSelect.dataset.mdmsEnhanced === "true") return;
            nativeSelect.dataset.mdmsEnhanced = "true";

            const wrapper = document.createElement("div");
            wrapper.className = "mdms-select";
            nativeSelect.parentNode.insertBefore(wrapper, nativeSelect);
            wrapper.appendChild(nativeSelect);
            nativeSelect.classList.add("mdms-native-select-hidden");
            nativeSelect.tabIndex = -1;
            nativeSelect.setAttribute("aria-hidden", "true");

            const trigger = document.createElement("button");
            trigger.type = "button";
            trigger.className = "mdms-select-trigger";
            if (nativeSelect.getAttribute("aria-invalid") === "true") {
                trigger.classList.add("is-invalid");
            }
            trigger.disabled = nativeSelect.disabled;
            trigger.setAttribute("role", "combobox");
            trigger.setAttribute("aria-haspopup", "listbox");
            trigger.setAttribute("aria-expanded", "false");
            if (nativeSelect.id) {
                const label = document.querySelector(`label[for="${CSS.escape(nativeSelect.id)}"]`);
                if (label) {
                    if (!label.id) label.id = `${nativeSelect.id}-label`;
                    trigger.setAttribute("aria-labelledby", label.id);
                }
            }

            const valueSpan = document.createElement("span");
            valueSpan.className = "mdms-select-value";
            const chevronSvg = document.createElementNS("http://www.w3.org/2000/svg", "svg");
            chevronSvg.setAttribute("class", "mdms-select-chevron");
            chevronSvg.setAttribute("aria-hidden", "true");
            const useEl = document.createElementNS("http://www.w3.org/2000/svg", "use");
            useEl.setAttribute("href", "#icon-chevron");
            chevronSvg.appendChild(useEl);
            trigger.append(valueSpan, chevronSvg);

            const popover = document.createElement("div");
            popover.className = "mdms-select-popover";
            popover.setAttribute("role", "listbox");
            popover.hidden = true;

            const optionButtons = [];
            const syncFromNative = () => {
                const selectedOpt = nativeSelect.options[nativeSelect.selectedIndex] || nativeSelect.options[0];
                valueSpan.textContent = selectedOpt ? selectedOpt.textContent : "";
                valueSpan.classList.toggle("is-placeholder", Boolean(selectedOpt && selectedOpt.value === ""));
                optionButtons.forEach(({ btn, opt }) => {
                    const isSelected = opt.value === nativeSelect.value;
                    btn.setAttribute("aria-selected", String(isSelected));
                    btn.classList.toggle("is-selected", isSelected);
                });
            };

            Array.from(nativeSelect.options).forEach((opt) => {
                const btn = document.createElement("button");
                btn.type = "button";
                btn.className = "mdms-select-option";
                btn.setAttribute("role", "option");
                btn.disabled = opt.disabled;

                const textSpan = document.createElement("span");
                textSpan.textContent = opt.textContent;
                const checkSvg = document.createElementNS("http://www.w3.org/2000/svg", "svg");
                checkSvg.setAttribute("class", "mdms-select-check");
                checkSvg.setAttribute("aria-hidden", "true");
                const checkUse = document.createElementNS("http://www.w3.org/2000/svg", "use");
                checkUse.setAttribute("href", "#icon-check");
                checkSvg.appendChild(checkUse);
                btn.append(textSpan, checkSvg);

                btn.addEventListener("click", () => {
                    if (opt.disabled) return;
                    const changed = nativeSelect.value !== opt.value;
                    nativeSelect.value = opt.value;
                    syncFromNative();
                    closeActiveSelect(true);
                    if (changed) {
                        nativeSelect.dispatchEvent(new Event("change", { bubbles: true }));
                    }
                });

                popover.appendChild(btn);
                optionButtons.push({ btn, opt });
            });

            syncFromNative();
            wrapper.append(trigger, popover);

            nativeSelect.addEventListener("mdms:selectsync", syncFromNative);
            nativeSelect.addEventListener("change", syncFromNative);

            trigger.addEventListener("click", () => {
                if (nativeSelect.disabled) return;
                const isSame = activeSelect?.popover === popover;
                closeActiveSelect(false);
                closeActiveRowMenu(false);
                if (!isSame) {
                    trigger.setAttribute("aria-expanded", "true");
                    activeSelect = { trigger, popover };
                    positionSelectPopover(trigger, popover);
                    const selectedBtn = optionButtons.find((item) => item.opt.value === nativeSelect.value)?.btn || optionButtons[0]?.btn;
                    selectedBtn?.focus();
                }
            });

            popover.addEventListener("keydown", (event) => {
                const enabled = optionButtons.filter((item) => !item.btn.disabled).map((item) => item.btn);
                const idx = enabled.indexOf(document.activeElement);
                if (event.key === "ArrowDown") {
                    event.preventDefault();
                    enabled[(idx + 1) % enabled.length]?.focus();
                } else if (event.key === "ArrowUp") {
                    event.preventDefault();
                    enabled[(idx - 1 + enabled.length) % enabled.length]?.focus();
                } else if (event.key === "Escape") {
                    event.preventDefault();
                    event.stopPropagation();
                    closeActiveSelect(true);
                }
            });
        });
    };

    window.mdmsInitUi = (scope = document) => {
        enhanceSelects(scope);
    };

    window.mdmsInitUi(document);

    document.addEventListener("click", (event) => {
        if (!activeSelect || !(event.target instanceof Element)) return;
        if (!activeSelect.trigger.contains(event.target) && !activeSelect.popover.contains(event.target)) {
            closeActiveSelect(false);
        }
    });

    document.addEventListener("keydown", (event) => {
        if (event.key === "Escape" && activeSelect) {
            closeActiveSelect(true);
        }
    });

    window.addEventListener("resize", () => closeActiveSelect(false));
    document.addEventListener("scroll", (event) => {
        if (activeSelect && event.target instanceof Element && activeSelect.popover.contains(event.target)) return;
        closeActiveSelect(false);
    }, true);

    function syncHeaderNotificationCount(unreadCount) {
        const count = Math.max(0, Number(unreadCount) || 0);
        const trigger = document.querySelector("[data-notification-trigger]");
        const badge = document.querySelector("[data-notification-count]");
        const label = document.querySelector("[data-notification-unread-label]");
        const readAllForm = document.querySelector("[data-notification-read-all]");
        const sidebarBadge = document.querySelector("[data-sidebar-alerts-badge]");

        if (trigger) {
            trigger.setAttribute("aria-label", `Notifications (${count} unread)`);
        }
        if (badge) {
            badge.textContent = String(count);
            badge.hidden = count === 0;
        }
        if (label) {
            label.textContent = `${count} unread`;
        }
        if (readAllForm) {
            readAllForm.hidden = count === 0;
        }
        if (sidebarBadge) {
            sidebarBadge.textContent = count > 0 ? String(count) : "";
            sidebarBadge.hidden = count === 0;
        }
    }

    window.mdmsSyncHeaderNotificationCount = syncHeaderNotificationCount;

    function renderHeaderNotificationItems(items) {
        const listEl = document.querySelector("[data-notification-list]");
        if (!listEl) return;
        const token = getAntiforgeryToken();
        const returnUrl = window.location.pathname + window.location.search;

        listEl.replaceChildren();
        if (!Array.isArray(items) || items.length === 0) {
            const empty = document.createElement("div");
            empty.className = "notification-empty";
            empty.textContent = "No notifications yet";
            listEl.appendChild(empty);
            return;
        }

        items.forEach((item) => {
            const row = document.createElement("div");
            row.className = `notification-item ${item.isRead ? "is-read" : "is-unread"}`;
            row.dataset.notificationId = String(item.notificationId || "");

            const dot = document.createElement("span");
            dot.className = `notification-dot tone-${item.tone || (item.isRead ? "muted" : "accent")}`;

            const body = document.createElement("div");
            body.className = "notification-item-body";

            const strong = document.createElement("strong");
            strong.textContent = item.title || "";
            body.appendChild(strong);

            if (item.message) {
                const msg = document.createElement("p");
                msg.className = "notification-message";
                msg.textContent = item.message;
                body.appendChild(msg);
            }

            const metaRow = document.createElement("div");
            metaRow.className = "notification-item-meta";

            const meta = document.createElement("small");
            meta.textContent = item.meta || "";
            metaRow.appendChild(meta);

            if (!item.isRead && Number(item.notificationId) > 0 && token) {
                const form = document.createElement("form");
                form.action = `/notifications/${encodeURIComponent(item.notificationId)}/read`;
                form.method = "post";
                form.className = "m-0";
                form.setAttribute("data-notification-read-form", "");

                const afInput = document.createElement("input");
                afInput.type = "hidden";
                afInput.name = "__RequestVerificationToken";
                afInput.value = token;

                const retInput = document.createElement("input");
                retInput.type = "hidden";
                retInput.name = "returnUrl";
                retInput.value = returnUrl;

                const btn = document.createElement("button");
                btn.type = "submit";
                btn.className = "notification-mark-btn";
                btn.textContent = "Mark read";

                form.append(afInput, retInput, btn);
                metaRow.appendChild(form);
            }

            body.appendChild(metaRow);
            row.append(dot, body);
            listEl.appendChild(row);
        });
    }

    document.addEventListener("submit", async (event) => {
        const form = event.target;
        if (!(form instanceof HTMLFormElement)) return;
        const isReadOne = form.hasAttribute("data-notification-read-form");
        const isReadAll = form.hasAttribute("data-notification-read-all");
        if (!isReadOne && !isReadAll) return;

        event.preventDefault();
        const submitBtn = form.querySelector("button[type='submit']");
        if (submitBtn) submitBtn.disabled = true;

        try {
            const response = await fetch(form.action, {
                method: "POST",
                body: new FormData(form),
                headers: {
                    "X-MDMS-Notification-Partial": "1",
                    "Accept": "application/json"
                }
            });
            if (!response.ok) {
                form.submit();
                return;
            }
            const payload = await response.json();
            syncHeaderNotificationCount(payload.unreadCount);

            if (isReadOne) {
                const row = form.closest("[data-notification-id]");
                row?.classList.remove("is-unread");
                row?.classList.add("is-read");
                const dot = row?.querySelector(".notification-dot");
                if (dot) {
                    dot.className = "notification-dot tone-muted";
                }
                form.remove();
            } else {
                document.querySelectorAll("[data-notification-id]").forEach((row) => {
                    row.classList.remove("is-unread");
                    row.classList.add("is-read");
                    const dot = row.querySelector(".notification-dot");
                    if (dot) {
                        dot.className = "notification-dot tone-muted";
                    }
                    row.querySelector("[data-notification-read-form]")?.remove();
                });
            }

            document.dispatchEvent(new CustomEvent("mdms:notifications-header-updated", { detail: payload }));
        } catch {
            if (submitBtn) submitBtn.disabled = false;
            window.mdmsToast?.("Could not update notification status.");
        }
    });

    if (authenticatedUserId && document.querySelector("[data-notification-menu]")) {
        let headerPollInFlight = false;
        const refreshHeaderLive = async () => {
            if (headerPollInFlight || document.visibilityState !== "visible") return;
            headerPollInFlight = true;
            try {
                const response = await fetch("/notifications/header", {
                    headers: { Accept: "application/json" }
                });
                if (response.status === 401) {
                    window.location.replace("/session-expired");
                    return;
                }
                if (!response.ok) return;
                const payload = await response.json();
                syncHeaderNotificationCount(payload.unreadCount);
                renderHeaderNotificationItems(payload.items);
                document.dispatchEvent(new CustomEvent("mdms:notifications-header-updated", { detail: payload }));
            } catch {
                // Silent background polling ignores transient failures.
            } finally {
                headerPollInFlight = false;
            }
        };

        const attachHeaderRealtime = () => {
            if (window.mdmsRealtime && typeof window.mdmsRealtime.subscribe === "function") {
                window.mdmsRealtime.subscribe({
                    eventTypes: ["NotificationCreated", "NotificationUpdated", "AlertCreated", "AlertLifecycleChanged"],
                    debounceMs: 300,
                    onInvalidate: refreshHeaderLive,
                });
                return;
            }

            const headerPollId = window.setInterval(refreshHeaderLive, 10000);
            document.addEventListener("visibilitychange", () => {
                if (document.visibilityState === "visible") {
                    void refreshHeaderLive();
                }
            });
            window.addEventListener("beforeunload", () => window.clearInterval(headerPollId));
        };

        if (document.readyState === "loading") {
            document.addEventListener("DOMContentLoaded", attachHeaderRealtime, { once: true });
        } else {
            attachHeaderRealtime();
        }
    }

    const autoLogoutMinutes = Number(document.body?.dataset?.mdmsAutoLogoutMinutes || "0");
    if (authenticatedUserId && Number.isFinite(autoLogoutMinutes) && autoLogoutMinutes > 0) {
        const timeoutMs = autoLogoutMinutes * 60000;
        const activityKey = `mdms.razor.lastActivity.${authenticatedUserId}`;
        let inactivityTimer = null;
        let lastSyncMs = 0;

        const readLastActivity = () => {
            try {
                const raw = localStorage.getItem(activityKey);
                const parsed = raw ? Number(raw) : NaN;
                return Number.isFinite(parsed) && parsed > 0 ? parsed : null;
            } catch {
                return null;
            }
        };

        const writeLastActivity = (ts) => {
            try { localStorage.setItem(activityKey, String(ts)); } catch { }
        };

        const clearLastActivity = () => {
            try { localStorage.removeItem(activityKey); } catch { }
        };

        const expireNow = async () => {
            if (inactivityTimer !== null) {
                window.clearTimeout(inactivityTimer);
                inactivityTimer = null;
            }
            clearLastActivity();
            const token = getAntiforgeryToken();
            try {
                await fetch("/session/expire", {
                    method: "POST",
                    headers: token ? { "RequestVerificationToken": token } : {},
                });
            } catch { }
            window.location.replace("/session-expired");
        };

        const scheduleTimer = (remainingMs) => {
            if (inactivityTimer !== null) {
                window.clearTimeout(inactivityTimer);
            }
            const safeDelay = Math.min(Math.max(remainingMs, 0), 2147483647);
            inactivityTimer = window.setTimeout(() => { void expireNow(); }, safeDelay);
        };

        const initialLast = readLastActivity();
        if (initialLast !== null && Date.now() - initialLast >= timeoutMs) {
            void expireNow();
        } else {
            const now = Date.now();
            if (initialLast === null) writeLastActivity(now);
            scheduleTimer(initialLast !== null ? timeoutMs - (now - initialLast) : timeoutMs);
        }

        const onUserActivity = () => {
            const now = Date.now();
            const recorded = readLastActivity();
            if (recorded !== null && now - recorded >= timeoutMs) {
                void expireNow();
                return;
            }
            writeLastActivity(now);
            scheduleTimer(timeoutMs);
            if (now - lastSyncMs >= 30000) {
                lastSyncMs = now;
                const token = getAntiforgeryToken();
                if (token) {
                    void fetch("/session/activity", {
                        method: "POST",
                        headers: { "RequestVerificationToken": token },
                    }).then((res) => {
                        if (res.status === 401) {
                            void expireNow();
                        }
                    }).catch(() => { });
                }
            }
        };

        const onVisibility = () => {
            if (document.hidden) return;
            const recorded = readLastActivity();
            if (recorded !== null && Date.now() - recorded >= timeoutMs) {
                void expireNow();
            }
        };

        const activityEvents = ["pointerdown", "keydown", "scroll", "touchstart"];
        activityEvents.forEach((evt) => window.addEventListener(evt, onUserActivity, { passive: true }));
        document.addEventListener("visibilitychange", onVisibility);

        document.querySelector("[data-logout-form]")?.addEventListener("submit", () => {
            clearLastActivity();
        });

        window.addEventListener("beforeunload", () => {
            if (inactivityTimer !== null) window.clearTimeout(inactivityTimer);
            activityEvents.forEach((evt) => window.removeEventListener(evt, onUserActivity));
            document.removeEventListener("visibilitychange", onVisibility);
        });
    }
})();
