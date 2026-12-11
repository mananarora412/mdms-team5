(function () {
  const body = document.body;
  if (!body) return;
  const deniedText = body.dataset.mdmsPermissionDenied || "You do not have permission to perform this action.";
  let grants = {};
  try { grants = JSON.parse(body.dataset.mdmsPermissions || "{}"); } catch { grants = {}; }
  const setGranted = (permission, allowed) => {
    grants[permission] = allowed === true;
    document.querySelectorAll(`[data-mdms-permission="${CSS.escape(permission)}"]`).forEach((control) => {
      const denied = !grants[permission];
      control.dataset.mdmsPermissionState = denied ? "denied" : "granted";
      if (control.matches("section, div[role='region']")) control.inert = denied;
      if (control.matches("button, input, select, textarea")) {
        if (denied) {
          if (!control.hasAttribute("data-mdms-was-disabled")) control.dataset.mdmsWasDisabled = control.disabled ? "true" : "false";
          control.disabled = true;
        } else {
          control.disabled = control.dataset.mdmsWasDisabled === "true";
          delete control.dataset.mdmsWasDisabled;
        }
      }
      if (denied) {
        if (!control.hasAttribute("data-mdms-original-title-present")) {
          control.dataset.mdmsOriginalTitlePresent = control.hasAttribute("title") ? "true" : "false";
          control.dataset.mdmsOriginalTitle = control.getAttribute("title") || "";
          control.dataset.mdmsOriginalAriaDisabledPresent = control.hasAttribute("aria-disabled") ? "true" : "false";
          control.dataset.mdmsOriginalAriaDisabled = control.getAttribute("aria-disabled") || "";
          if (control.matches("a")) {
            control.dataset.mdmsOriginalTabindexPresent = control.hasAttribute("tabindex") ? "true" : "false";
            control.dataset.mdmsOriginalTabindex = control.getAttribute("tabindex") || "";
          }
        }
        control.title = deniedText;
        control.setAttribute("aria-disabled", "true");
        control.classList.add("mdms-permission-denied");
        if (control.matches("button, input, select, textarea") && !control._mdmsPermissionWrapper) {
          const wrapper = document.createElement("span");
          wrapper.className = "mdms-permission-tooltip-wrapper";
          wrapper.tabIndex = 0;
          wrapper.setAttribute("role", "group");
          wrapper.setAttribute("aria-label", deniedText);
          wrapper.title = deniedText;
          control.before(wrapper);
          wrapper.append(control);
          control._mdmsPermissionWrapper = wrapper;
        }
        if (control.matches("a")) control.tabIndex = 0;
      } else {
        if (control.hasAttribute("data-mdms-original-title-present")) {
          if (control.dataset.mdmsOriginalTitlePresent === "true") control.setAttribute("title", control.dataset.mdmsOriginalTitle || "");
          else control.removeAttribute("title");
          if (control.dataset.mdmsOriginalAriaDisabledPresent === "true") control.setAttribute("aria-disabled", control.dataset.mdmsOriginalAriaDisabled || "");
          else control.removeAttribute("aria-disabled");
          delete control.dataset.mdmsOriginalTitlePresent;
          delete control.dataset.mdmsOriginalTitle;
          delete control.dataset.mdmsOriginalAriaDisabledPresent;
          delete control.dataset.mdmsOriginalAriaDisabled;
        }
        control.classList.remove("mdms-permission-denied");
        if (control._mdmsPermissionWrapper) {
          control._mdmsPermissionWrapper.replaceWith(control);
          delete control._mdmsPermissionWrapper;
        }
        if (control.matches("a") && control.hasAttribute("data-mdms-original-tabindex-present")) {
          if (control.dataset.mdmsOriginalTabindexPresent === "true") control.setAttribute("tabindex", control.dataset.mdmsOriginalTabindex || "");
          else control.removeAttribute("tabindex");
          delete control.dataset.mdmsOriginalTabindexPresent;
          delete control.dataset.mdmsOriginalTabindex;
        }
      }
    });
  };
  const syncAll = () => [...new Set([...document.querySelectorAll("[data-mdms-permission]")].map((control) => control.dataset.mdmsPermission))]
    .forEach((permission) => setGranted(permission, grants[permission] === true));
  syncAll();
  const observer = new MutationObserver(syncAll);
  observer.observe(document.body, { childList: true, subtree: true });
  document.addEventListener("click", (event) => {
    const control = event.target.closest("[data-mdms-permission-state='denied']");
    if (control) { event.preventDefault(); event.stopImmediatePropagation(); }
  }, true);
  document.addEventListener("submit", (event) => {
    const control = event.target.querySelector("[data-mdms-permission-state='denied']");
    if (control) { event.preventDefault(); event.stopImmediatePropagation(); }
  }, true);
  let refreshing = false;
  const refresh = async () => {
    if (refreshing || document.hidden) return;
    refreshing = true;
    try {
      const response = await fetch("/permissions/current", { credentials: "same-origin", cache: "no-store", headers: { Accept: "application/json" } });
      if (response.status === 401) { window.location.reload(); return; }
      if (!response.ok) return;
      const next = await response.json();
      if (!next || typeof next !== "object") return;
      grants = next;
      syncAll();
    } catch { /* keep current UI state; server remains authoritative */ }
    finally { refreshing = false; }
  };
  window.mdmsHasPermission = (permission) => grants[permission] === true;
  window.setInterval(refresh, 15_000);
  window.addEventListener("focus", refresh);
  const unsubscribeRealtime = window.mdmsRealtime?.subscribe({
    eventTypes: ["PermissionsChanged"],
    debounceMs: 100,
    refreshOnReconnect: true,
    pollIntervalMs: 120_000,
    onInvalidate: refresh,
  });
  window.addEventListener("pagehide", () => { if (typeof unsubscribeRealtime === "function") unsubscribeRealtime(); }, { once: true });
  refresh();
})();
