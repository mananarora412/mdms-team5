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

    document.querySelector("[data-theme-toggle]")?.addEventListener("click", () => {
        setTheme(root.dataset.mdmsTheme === "dark" ? "light" : "dark");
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
        option.addEventListener("click", () => {
            const selectedCode = option.dataset.languageOption;
            const selectedLabel = option.dataset.languageLabel;
            const current = document.querySelector("[data-current-language]");
            if (current && selectedCode) current.textContent = selectedCode;
            document.querySelectorAll("[data-language-option]").forEach((item) => {
                item.setAttribute("aria-pressed", String(item === option));
            });
            const menu = option.closest("details");
            if (selectedLabel) {
                menu?.querySelector("summary")?.setAttribute("aria-label", `Select language, ${selectedLabel} selected`);
                menu?.removeAttribute("open");
                menu?.querySelector("summary")?.focus();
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
})();
