(() => {
    const root = document.documentElement;
    const themeKey = "mdms-theme";
    const setTheme = (theme) => {
        const selected = theme === "dark" ? "dark" : "light";
        root.dataset.mdmsTheme = selected;
        try { localStorage.setItem(themeKey, selected); } catch { /* Theme still works when storage is unavailable. */ }
        const button = document.querySelector("[data-theme-toggle]");
        if (button) {
            button.setAttribute("aria-label", `Switch to ${selected === "dark" ? "light" : "dark"} theme`);
            button.setAttribute("aria-pressed", selected === "dark" ? "true" : "false");
            const label = button.querySelector(".theme-label");
            if (label) label.textContent = selected === "dark" ? "Light mode" : "Dark mode";
        }
    };

    try {
        const savedTheme = localStorage.getItem(themeKey);
        if (savedTheme) setTheme(savedTheme);
    } catch { /* Default to light theme if browser storage is unavailable. */ }

    document.querySelector("[data-theme-toggle]")?.addEventListener("click", () => {
        setTheme(root.dataset.mdmsTheme === "dark" ? "light" : "dark");
    });

    const shell = document.querySelector(".app-shell");
    const sidebarToggle = document.querySelector("[data-sidebar-toggle]");
    const closeSidebar = () => {
        shell?.classList.remove("sidebar-open");
        sidebarToggle?.setAttribute("aria-expanded", "false");
    };
    sidebarToggle?.addEventListener("click", () => {
        const isOpen = shell?.classList.toggle("sidebar-open") ?? false;
        sidebarToggle.setAttribute("aria-expanded", String(isOpen));
    });
    document.querySelector("[data-sidebar-close]")?.addEventListener("click", closeSidebar);
    document.addEventListener("keydown", (event) => {
        if (event.key === "Escape") {
            closeSidebar();
            document.querySelectorAll("dialog[open]").forEach((dialog) => dialog.close());
        }
    });

    document.addEventListener("click", (event) => {
        const trigger = event.target.closest("[data-dialog-target]");
        if (!trigger) return;
        const dialog = document.getElementById(trigger.dataset.dialogTarget);
        if (dialog instanceof HTMLDialogElement) dialog.showModal();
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
