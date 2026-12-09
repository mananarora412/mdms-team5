(() => {
    document.querySelectorAll("[data-auto-submit]").forEach((select) => {
        select.addEventListener("change", () => {
            select.closest("form")?.submit();
        });
    });

    document.addEventListener("click", (event) => {
        if (!(event.target instanceof Element)) return;
        const payBtn = event.target.closest("[data-pay-preview]");
        if (payBtn) {
            const month = payBtn.getAttribute("data-pay-preview");
            const message = month
                ? `Online payment for ${month} will be enabled in S04.`
                : "Online payment will be enabled in S04.";
            window.mdmsToast?.(message);
            return;
        }

        if (event.target.closest("[data-print-bill]")) {
            window.print();
        }
    });

    const billsRoot = document.getElementById("end-user-bills-root");
    const billsLiveEndpoint = billsRoot?.dataset?.liveEndpoint;
    if (billsLiveEndpoint) {
        let liveInFlight = false;
        const refreshBillsLive = async () => {
            if (liveInFlight || document.visibilityState !== "visible") return;
            liveInFlight = true;
            try {
                const params = new URLSearchParams();
                if (billsRoot.dataset.status) params.set("status", billsRoot.dataset.status);
                if (billsRoot.dataset.page) params.set("page", billsRoot.dataset.page);
                if (billsRoot.dataset.sortBy) params.set("sortBy", billsRoot.dataset.sortBy);
                if (billsRoot.dataset.sortDir) params.set("sortDir", billsRoot.dataset.sortDir);

                const response = await fetch(`${billsLiveEndpoint}?${params.toString()}`, {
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

                const countEl = billsRoot.querySelector("[data-bills-count]");
                if (countEl && payload.totalCountLabel) {
                    countEl.textContent = payload.totalCountLabel;
                }

                const tbodyEl = billsRoot.querySelector("[data-bills-tbody]");
                if (tbodyEl && Array.isArray(payload.rows) && payload.rows.length > 0) {
                    tbodyEl.replaceChildren();
                    payload.rows.forEach((row) => {
                        const tr = document.createElement("tr");

                        const tdMonth = document.createElement("td");
                        tdMonth.className = "bills-month-cell";
                        tdMonth.textContent = row.billingMonthLabel || "";

                        const tdMeter = document.createElement("td");
                        tdMeter.className = "bills-meter-cell";
                        const code = document.createElement("code");
                        code.textContent = row.meterNumberLabel || "—";
                        tdMeter.appendChild(code);

                        const tdUnits = document.createElement("td");
                        tdUnits.className = "is-right num";
                        tdUnits.textContent = row.unitsLabel || "";

                        const tdAmount = document.createElement("td");
                        tdAmount.className = "is-right num bills-amount-cell";
                        const amountSpan = document.createElement("span");
                        amountSpan.textContent = row.amountLabel || "";
                        tdAmount.appendChild(amountSpan);
                        if (row.lateFeeLabel) {
                            const feeEl = document.createElement("small");
                            feeEl.className = "bill-late-fee-hint d-block";
                            feeEl.textContent = row.lateFeeLabel;
                            tdAmount.appendChild(feeEl);
                        }

                        const tdDue = document.createElement("td");
                        tdDue.className = "num";
                        tdDue.textContent = row.dueDateLabel || "";

                        const tdStatus = document.createElement("td");
                        tdStatus.className = "is-center";
                        const statusVariant = (row.statusVariant || row.statusValue || "pending").toLowerCase();
                        const badge = document.createElement("span");
                        badge.className = `status-badge status-${statusVariant}`;
                        const dot = document.createElement("span");
                        dot.className = "status-dot";
                        dot.setAttribute("aria-hidden", "true");
                        badge.append(dot, document.createTextNode(row.statusLabel || row.statusValue || ""));
                        tdStatus.appendChild(badge);

                        const tdActions = document.createElement("td");
                        tdActions.className = "is-right";
                        const actionsWrap = document.createElement("div");
                        actionsWrap.className = "bills-row-actions";
                        const viewLink = document.createElement("a");
                        viewLink.href = row.viewUrl || `/user/bills/${row.billId}`;
                        viewLink.className = "button button-ghost bills-action-btn";
                        viewLink.textContent = "View";
                        actionsWrap.appendChild(viewLink);
                        if (row.isPayable) {
                            const payBtn = document.createElement("button");
                            payBtn.type = "button";
                            payBtn.className = "button button-secondary bills-action-btn";
                            payBtn.setAttribute("data-pay-preview", row.billingMonthLabel || "");
                            payBtn.textContent = "Pay";
                            actionsWrap.appendChild(payBtn);
                        }
                        tdActions.appendChild(actionsWrap);

                        tr.append(tdMonth, tdMeter, tdUnits, tdAmount, tdDue, tdStatus, tdActions);
                        tbodyEl.appendChild(tr);
                    });
                }
            } catch {
                // Silent polling ignores transient errors.
            } finally {
                liveInFlight = false;
            }
        };

        if (window.mdmsRealtime && typeof window.mdmsRealtime.subscribe === "function") {
            window.mdmsRealtime.subscribe({
                eventTypes: ["BillGenerated", "BillOverdue", "PaymentCompleted", "PaymentFailed"],
                debounceMs: 500,
                onInvalidate: refreshBillsLive,
            });
        } else {
            const pollTimer = window.setInterval(refreshBillsLive, 15000);
            document.addEventListener("visibilitychange", () => {
                if (document.visibilityState === "visible") void refreshBillsLive();
            });
            window.addEventListener("beforeunload", () => window.clearInterval(pollTimer));
        }
    }

    const detailRoot = document.getElementById("end-user-bill-details-root");
    const detailEndpoint = detailRoot?.dataset?.liveEndpoint;
    if (detailEndpoint) {
        let liveInFlight = false;
        const refreshBillDetailsLive = async () => {
            if (liveInFlight || document.visibilityState !== "visible") return;
            liveInFlight = true;
            try {
                const response = await fetch(detailEndpoint, {
                    headers: { Accept: "application/json" }
                });
                if (response.status === 401) {
                    window.location.replace("/session-expired");
                    return;
                }
                if (!response.ok) return;
                const payload = await response.json();

                const statusWrap = detailRoot.querySelector("[data-bill-status-wrap]");
                if (statusWrap && payload.statusValue) {
                    const statusVariant = (payload.statusVariant || payload.statusValue || "pending").toLowerCase();
                    const badge = document.createElement("span");
                    badge.className = `status-badge status-${statusVariant}`;
                    const dot = document.createElement("span");
                    dot.className = "status-dot";
                    dot.setAttribute("aria-hidden", "true");
                    badge.append(dot, document.createTextNode(payload.statusLabel || payload.statusValue));
                    statusWrap.replaceChildren(badge);
                }

                const totalEl = detailRoot.querySelector("[data-bill-total-amount]");
                if (totalEl && payload.totalAmountLabel) totalEl.textContent = payload.totalAmountLabel;

                const breakdownTotalEl = detailRoot.querySelector("[data-bill-breakdown-total]");
                if (breakdownTotalEl && payload.totalAmountLabel) breakdownTotalEl.textContent = payload.totalAmountLabel;

                const footerTotalEl = detailRoot.querySelector("[data-bill-footer-total]");
                if (footerTotalEl && payload.totalAmountLabel) footerTotalEl.textContent = payload.totalAmountLabel;

                const energyEl = detailRoot.querySelector("[data-bill-energy-charge]");
                if (energyEl && payload.energyChargeLabel) energyEl.textContent = payload.energyChargeLabel;

                const fixedEl = detailRoot.querySelector("[data-bill-fixed-charge]");
                if (fixedEl && payload.fixedChargeLabel) fixedEl.textContent = payload.fixedChargeLabel;

                const taxEl = detailRoot.querySelector("[data-bill-tax-amount]");
                if (taxEl && payload.taxAmountLabel) taxEl.textContent = payload.taxAmountLabel;

                const lateFeeEl = detailRoot.querySelector("[data-bill-late-fee]");
                if (lateFeeEl && payload.lateFeeLabel) {
                    lateFeeEl.textContent = payload.lateFeeLabel;
                    lateFeeEl.classList.toggle("is-late-fee", Boolean(payload.hasLateFee));
                }

                const paidOnRow = detailRoot.querySelector("[data-bill-paid-on-row]");
                const paidOnEl = detailRoot.querySelector("[data-bill-paid-on]");
                if (paidOnRow && paidOnEl) {
                    if (payload.paidOnLabel) {
                        paidOnEl.textContent = payload.paidOnLabel;
                        paidOnRow.classList.remove("d-none");
                    } else {
                        paidOnRow.classList.add("d-none");
                    }
                }
            } catch {
                // Ignore transient errors during background polling.
            } finally {
                liveInFlight = false;
            }
        };

        if (window.mdmsRealtime && typeof window.mdmsRealtime.subscribe === "function") {
            window.mdmsRealtime.subscribe({
                eventTypes: ["BillGenerated", "BillOverdue", "PaymentCompleted", "PaymentFailed"],
                debounceMs: 500,
                onInvalidate: refreshBillDetailsLive,
            });
        } else {
            const pollTimer = window.setInterval(refreshBillDetailsLive, 15000);
            document.addEventListener("visibilitychange", () => {
                if (document.visibilityState === "visible") void refreshBillDetailsLive();
            });
            window.addEventListener("beforeunload", () => window.clearInterval(pollTimer));
        }
    }
})();
