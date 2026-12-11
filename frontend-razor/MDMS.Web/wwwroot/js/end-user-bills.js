(() => {
    document.querySelectorAll("[data-auto-submit]").forEach((select) => {
        select.addEventListener("change", () => {
            select.closest("form")?.submit();
        });
    });

    document.addEventListener("click", (event) => {
        if (!(event.target instanceof Element)) return;
        if (event.target.closest("[data-print-bill]")) {
            window.print();
        }
    });

    const createBadge = (variant, label) => {
        const badge = document.createElement("span");
        badge.className = `status-badge status-${(variant || "neutral").toLowerCase()}`;
        const dot = document.createElement("span");
        dot.className = "status-dot";
        dot.setAttribute("aria-hidden", "true");
        badge.append(dot, document.createTextNode(label || ""));
        return badge;
    };

    const billsRoot = document.getElementById("end-user-bills-root");
    const billsLiveEndpoint = billsRoot?.dataset?.liveEndpoint;
    if (billsLiveEndpoint) {
        let liveInFlight = false;
        const refreshBillsLive = async () => {
            if (liveInFlight || document.visibilityState !== "visible") return;
            liveInFlight = true;
            try {
                const activeTab = billsRoot.dataset.tab || "bills";
                if (activeTab === "history" && window.mdmsHasPermission?.("payments.history.view") !== true) return;
                const params = new URLSearchParams();
                params.set("tab", activeTab);
                if (activeTab === "history") {
                    if (billsRoot.dataset.historyStatus) params.set("historyStatus", billsRoot.dataset.historyStatus);
                    if (billsRoot.dataset.historyProvider) params.set("historyProvider", billsRoot.dataset.historyProvider);
                    if (billsRoot.dataset.historySearch) params.set("search", billsRoot.dataset.historySearch);
                    if (billsRoot.dataset.historyPage) params.set("historyPage", billsRoot.dataset.historyPage);
                    if (billsRoot.dataset.historySortBy) params.set("historySortBy", billsRoot.dataset.historySortBy);
                    if (billsRoot.dataset.historySortDir) params.set("historySortDir", billsRoot.dataset.historySortDir);
                } else {
                    if (billsRoot.dataset.status) params.set("status", billsRoot.dataset.status);
                    if (billsRoot.dataset.page) params.set("page", billsRoot.dataset.page);
                    if (billsRoot.dataset.sortBy) params.set("sortBy", billsRoot.dataset.sortBy);
                    if (billsRoot.dataset.sortDir) params.set("sortDir", billsRoot.dataset.sortDir);
                }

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

                if (payload.tab === "history") {
                    const historyCountEl = billsRoot.querySelector("[data-history-count]");
                    if (historyCountEl && payload.totalCountLabel) {
                        historyCountEl.textContent = payload.totalCountLabel;
                    }
                    const historyTbody = billsRoot.querySelector("[data-history-tbody]");
                    if (historyTbody && Array.isArray(payload.historyRows)) {
                        historyTbody.replaceChildren();
                        payload.historyRows.forEach((row) => {
                            const tr = document.createElement("tr");

                            const tdTime = document.createElement("td");
                            tdTime.className = "num";
                            tdTime.textContent = row.timestampLabel || "";

                            const tdBill = document.createElement("td");
                            const monthSpan = document.createElement("span");
                            monthSpan.className = "bills-month-cell d-block";
                            monthSpan.textContent = row.billingMonthLabel || "";
                            const meterSmall = document.createElement("small");
                            meterSmall.className = "bills-meter-cell";
                            const meterCode = document.createElement("code");
                            meterCode.textContent = row.meterNumberLabel || "—";
                            meterSmall.appendChild(meterCode);
                            tdBill.append(monthSpan, meterSmall);

                            const tdMethod = document.createElement("td");
                            const methodSpan = document.createElement("span");
                            methodSpan.textContent = row.paymentMethodLabel || "—";
                            const providerSmall = document.createElement("small");
                            providerSmall.className = "bill-late-fee-hint d-block";
                            providerSmall.textContent = row.provider || "";
                            tdMethod.append(methodSpan, providerSmall);

                            const tdAmount = document.createElement("td");
                            tdAmount.className = "is-right num bills-amount-cell";
                            tdAmount.textContent = row.amountLabel || "";

                            const tdStatus = document.createElement("td");
                            tdStatus.className = "is-center";
                            tdStatus.appendChild(createBadge(row.statusVariant, row.statusLabel || row.statusValue));

                            const tdRef = document.createElement("td");
                            const refCode = document.createElement("code");
                            refCode.textContent = row.referenceLabel || "—";
                            tdRef.appendChild(refCode);

                            const tdActions = document.createElement("td");
                            tdActions.className = "is-right";
                            const actionsWrap = document.createElement("div");
                            actionsWrap.className = "bills-row-actions";
                            const viewLink = document.createElement("a");
                            viewLink.href = row.viewBillUrl || `/user/bills/${row.billId}`;
                            viewLink.className = "button button-ghost bills-action-btn";
                            viewLink.textContent = "View";
                            actionsWrap.appendChild(viewLink);
                            if (row.isSucceeded) {
                                const receiptBtn = document.createElement("button");
                                receiptBtn.type = "button";
                                receiptBtn.className = "button button-secondary bills-action-btn";
                                receiptBtn.setAttribute("data-view-receipt-id", String(row.paymentTransactionId));
                                receiptBtn.setAttribute("data-mdms-permission", "payments.receipt.download");
                                receiptBtn.textContent = "Receipt";
                                actionsWrap.appendChild(receiptBtn);

                                const pdfLink = document.createElement("a");
                                pdfLink.href = row.receiptDownloadUrl;
                                pdfLink.setAttribute("data-mdms-permission", "payments.receipt.download");
                                pdfLink.className = "button button-ghost bills-action-btn";
                                pdfLink.textContent = "Download PDF";
                                actionsWrap.appendChild(pdfLink);
                            }
                            tdActions.appendChild(actionsWrap);

                            tr.append(tdTime, tdBill, tdMethod, tdAmount, tdStatus, tdRef, tdActions);
                            historyTbody.appendChild(tr);
                        });
                    }
                    return;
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
                        tdStatus.appendChild(createBadge(row.statusVariant, row.statusLabel || row.statusValue));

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
                            payBtn.className = "button button-primary bills-action-btn";
                            payBtn.setAttribute("data-pay-bill-id", String(row.billId));
                            payBtn.setAttribute("data-pay-bill-month", row.billingMonthLabel || "");
                            payBtn.setAttribute("data-pay-bill-amount", row.amountLabel || "");
                            payBtn.setAttribute("data-pay-bill-latefee", row.lateFeeLabel || "");
                            payBtn.setAttribute("data-pay-bill-due", row.dueDateLabel || "");
                            payBtn.setAttribute("data-pay-bill-meter", row.meterNumberLabel || "—");
                            payBtn.setAttribute("data-pay-bill-status", row.statusLabel || row.statusValue || "Pending");
                            payBtn.setAttribute("data-pay-bill-status-variant", row.statusVariant || "pending");
                            payBtn.setAttribute("data-pay-bill-raw-amount", String(row.totalAmountValue || 0));
                            payBtn.setAttribute("data-pay-bill-currency", row.currency || "INR");
                            payBtn.textContent = "Pay Now";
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

        document.addEventListener("mdms:payment-settled", () => {
            void refreshBillsLive();
        });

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

                const payNowBtn = detailRoot.querySelector("[data-bill-pay-now-btn]");
                if (payNowBtn && payload.isPayable === false) {
                    payNowBtn.hidden = true;
                }

                const paymentsList = detailRoot.querySelector("[data-bill-payments-list]");
                if (paymentsList && Array.isArray(payload.billPayments)) {
                    paymentsList.replaceChildren();
                    if (payload.billPayments.length === 0) {
                        const emptyP = document.createElement("p");
                        emptyP.className = "stat-hint mb-0";
                        emptyP.textContent = "No payment attempts match your current filters.";
                        paymentsList.appendChild(emptyP);
                    } else {
                        payload.billPayments.forEach((tx) => {
                            const rowEl = document.createElement("div");
                            rowEl.className = "bill-payment-row";

                            const infoEl = document.createElement("div");
                            infoEl.className = "bill-payment-row-info";

                            const headEl = document.createElement("div");
                            headEl.className = "bill-payment-row-head";
                            headEl.appendChild(createBadge(tx.statusVariant, tx.statusLabel || tx.statusValue));
                            const strongAmt = document.createElement("strong");
                            strongAmt.className = "num";
                            strongAmt.textContent = tx.amountLabel || "";
                            const methodEl = document.createElement("span");
                            methodEl.className = "stat-hint";
                            methodEl.textContent = `${tx.paymentMethodLabel || "—"} (${tx.provider || ""})`;
                            headEl.append(strongAmt, methodEl);

                            const metaEl = document.createElement("div");
                            metaEl.className = "bill-payment-row-meta mono";
                            metaEl.textContent = `${tx.referenceLabel || "—"} · ${tx.timestampLabel || ""}`;

                            infoEl.append(headEl, metaEl);
                            if (tx.failureReason) {
                                const errEl = document.createElement("div");
                                errEl.className = "bill-payment-row-error";
                                errEl.textContent = tx.failureReason;
                                infoEl.appendChild(errEl);
                            }

                            rowEl.appendChild(infoEl);
                            if (tx.isSucceeded) {
                                const actionsEl = document.createElement("div");
                                actionsEl.className = "bills-row-actions";
                                const receiptBtn = document.createElement("button");
                                receiptBtn.type = "button";
                                receiptBtn.className = "button button-secondary bills-action-btn";
                                receiptBtn.setAttribute("data-view-receipt-id", String(tx.paymentTransactionId));
                                receiptBtn.setAttribute("data-mdms-permission", "payments.receipt.download");
                                receiptBtn.textContent = "Receipt";
                                const pdfLink = document.createElement("a");
                                pdfLink.href = tx.receiptDownloadUrl;
                                pdfLink.setAttribute("data-mdms-permission", "payments.receipt.download");
                                pdfLink.className = "button button-ghost bills-action-btn";
                                pdfLink.textContent = "Download PDF";
                                actionsEl.append(receiptBtn, pdfLink);
                                rowEl.appendChild(actionsEl);
                            }
                            paymentsList.appendChild(rowEl);
                        });
                    }
                }
            } catch {
                // Ignore transient errors during background polling.
            } finally {
                liveInFlight = false;
            }
        };

        document.addEventListener("mdms:payment-settled", () => {
            void refreshBillDetailsLive();
        });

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
