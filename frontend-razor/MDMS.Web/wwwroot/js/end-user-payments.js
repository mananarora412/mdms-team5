(() => {
    const configEl = document.getElementById("mdms-payment-config");
    const checkoutDialog = document.getElementById("mdms-checkout-dialog");
    const receiptDialog = document.getElementById("mdms-receipt-dialog");
    if (!configEl || !checkoutDialog || !receiptDialog) {
        return;
    }

    const getAntiforgeryToken = () =>
        document.querySelector("meta[name='mdms-antiforgery']")?.getAttribute("content") ?? "";

    const formatCurrency = (amount, currency) => {
        const code = currency || "INR";
        try {
            return new Intl.NumberFormat(document.documentElement.lang || "en-IN", {
                style: "currency",
                currency: code,
                minimumFractionDigits: 2,
                maximumFractionDigits: 2,
            }).format(Number(amount || 0));
        } catch {
            return `${code} ${Number(amount || 0).toFixed(2)}`;
        }
    };

    const generateIdempotencyKey = (billId) => {
        if (window.crypto && typeof window.crypto.randomUUID === "function") {
            return `mdms-b${billId}-${window.crypto.randomUUID().replace(/-/g, "").slice(0, 16)}`;
        }
        return `mdms-b${billId}-${Date.now().toString(36)}-${Math.random().toString(36).slice(2, 10)}`;
    };

    let razorpayLoadPromise = null;
    const loadRazorpaySdk = () => {
        if (typeof window.Razorpay === "function") {
            return Promise.resolve();
        }
        if (razorpayLoadPromise) {
            return razorpayLoadPromise;
        }
        razorpayLoadPromise = new Promise((resolve, reject) => {
            const existing = document.querySelector('script[src="https://checkout.razorpay.com/v1/checkout.js"]');
            if (existing) {
                existing.addEventListener("load", () => {
                    if (typeof window.Razorpay === "function") resolve();
                    else reject(new Error("Razorpay Checkout script failed to initialize."));
                }, { once: true });
                existing.addEventListener("error", () => {
                    razorpayLoadPromise = null;
                    reject(new Error("Unable to load Razorpay Checkout."));
                }, { once: true });
                return;
            }
            const script = document.createElement("script");
            script.src = "https://checkout.razorpay.com/v1/checkout.js";
            script.async = true;
            script.onload = () => {
                if (typeof window.Razorpay === "function") resolve();
                else {
                    razorpayLoadPromise = null;
                    reject(new Error("Razorpay Checkout loaded without constructor."));
                }
            };
            script.onerror = () => {
                razorpayLoadPromise = null;
                reject(new Error("Unable to reach checkout.razorpay.com."));
            };
            document.head.appendChild(script);
        });
        return razorpayLoadPromise;
    };

    const getStorageKey = (billId) => `mdms.razor.checkout.pending.${billId}`;
    const readStoredOrder = (billId) => {
        try {
            const raw = sessionStorage.getItem(getStorageKey(billId));
            if (!raw) return null;
            const parsed = JSON.parse(raw);
            if (!parsed?.order?.paymentTransactionId) return null;
            if (parsed.order.expiresAtUtc) {
                const expiresMs = Date.parse(parsed.order.expiresAtUtc);
                if (!Number.isNaN(expiresMs) && expiresMs <= Date.now()) {
                    sessionStorage.removeItem(getStorageKey(billId));
                    return null;
                }
            }
            return parsed;
        } catch {
            return null;
        }
    };
    const saveStoredOrder = (billId, value) => {
        try {
            sessionStorage.setItem(getStorageKey(billId), JSON.stringify(value));
        } catch {
            // Ignore storage errors.
        }
    };
    const clearStoredOrder = (billId) => {
        try {
            sessionStorage.removeItem(getStorageKey(billId));
        } catch {
            // Ignore storage errors.
        }
    };

    const postJson = async (url, body) => {
        const token = getAntiforgeryToken();
        const response = await fetch(url, {
            method: "POST",
            headers: {
                "Content-Type": "application/json",
                "Accept": "application/json",
                ...(token ? { "RequestVerificationToken": token } : {}),
            },
            body: JSON.stringify(body),
        });
        if (response.status === 401) {
            window.location.replace("/session-expired");
            throw { status: 401, errorCode: "unauthorized", message: "Session expired." };
        }
        const payload = await response.json().catch(() => null);
        if (!response.ok) {
            throw {
                status: response.status,
                errorCode: payload?.errorCode ?? null,
                message: payload?.message || payload?.detail || payload?.title || `Request failed (${response.status}).`,
            };
        }
        return payload;
    };

    const getJson = async (url) => {
        const response = await fetch(url, {
            headers: { "Accept": "application/json" },
        });
        if (response.status === 401) {
            window.location.replace("/session-expired");
            throw { status: 401, errorCode: "unauthorized", message: "Session expired." };
        }
        const payload = await response.json().catch(() => null);
        if (!response.ok) {
            throw {
                status: response.status,
                errorCode: payload?.errorCode ?? null,
                message: payload?.message || payload?.detail || `Request failed (${response.status}).`,
            };
        }
        return payload;
    };

    // Checkout state
    const state = {
        bill: null,
        provider: "Razorpay",
        method: "UPI",
        mockOutcome: "Success",
        idempotencyKey: "",
        activeOrder: null,
        busy: false,
        phase: "select",
    };

    const els = {
        subtitle: checkoutDialog.querySelector("[data-checkout-subtitle]"),
        amount: checkoutDialog.querySelector("[data-checkout-amount]"),
        lateFee: checkoutDialog.querySelector("[data-checkout-late-fee]"),
        statusBadge: checkoutDialog.querySelector("[data-checkout-bill-status]"),
        due: checkoutDialog.querySelector("[data-checkout-due]"),
        resultWrap: checkoutDialog.querySelector("[data-checkout-result]"),
        resultBox: checkoutDialog.querySelector("[data-checkout-result-box]"),
        resultTitle: checkoutDialog.querySelector("[data-checkout-result-title]"),
        resultDesc: checkoutDialog.querySelector("[data-checkout-result-desc]"),
        resultDl: checkoutDialog.querySelector("[data-checkout-result-dl]"),
        receiptNumber: checkoutDialog.querySelector("[data-checkout-receipt-number]"),
        gatewayRef: checkoutDialog.querySelector("[data-checkout-gateway-ref]"),
        refetchBtn: checkoutDialog.querySelector("[data-checkout-refetch]"),
        switchMockBtn: checkoutDialog.querySelector("[data-checkout-switch-mock]"),
        retryBtn: checkoutDialog.querySelector("[data-checkout-retry]"),
        viewReceiptBtn: checkoutDialog.querySelector("[data-checkout-view-receipt]"),
        downloadReceiptLink: checkoutDialog.querySelector("[data-checkout-download-receipt]"),
        resumeWrap: checkoutDialog.querySelector("[data-checkout-resume]"),
        resumeText: checkoutDialog.querySelector("[data-checkout-resume-text]"),
        resumeBtn: checkoutDialog.querySelector("[data-checkout-resume-btn]"),
        fieldsWrap: checkoutDialog.querySelector("[data-checkout-fields]"),
        mockOutcomeWrap: checkoutDialog.querySelector("[data-mock-outcome-wrap]"),
        simulatedMethodBtn: checkoutDialog.querySelector('[data-choice-method="Simulated"]'),
        busyWrap: checkoutDialog.querySelector("[data-checkout-busy]"),
        busyLabel: checkoutDialog.querySelector("[data-checkout-busy-label]"),
        note: checkoutDialog.querySelector("[data-checkout-note]"),
        submitBtn: checkoutDialog.querySelector("[data-checkout-submit]"),
        closeBtn: checkoutDialog.querySelector("[data-checkout-close]"),
    };

    const renderSelections = () => {
        checkoutDialog.querySelectorAll("[data-choice-provider]").forEach((btn) => {
            btn.classList.toggle("is-selected", btn.getAttribute("data-choice-provider") === state.provider);
            btn.disabled = state.busy;
        });
        if (els.simulatedMethodBtn) {
            els.simulatedMethodBtn.hidden = state.provider !== "Mock";
            if (state.provider !== "Mock" && state.method === "Simulated") {
                state.method = "UPI";
            }
        }
        checkoutDialog.querySelectorAll("[data-choice-method]").forEach((btn) => {
            btn.classList.toggle("is-selected", btn.getAttribute("data-choice-method") === state.method);
            btn.disabled = state.busy;
        });
        if (els.mockOutcomeWrap) {
            els.mockOutcomeWrap.hidden = state.provider !== "Mock";
        }
        checkoutDialog.querySelectorAll("[data-choice-outcome]").forEach((btn) => {
            btn.classList.toggle("is-selected", btn.getAttribute("data-choice-outcome") === state.mockOutcome);
            btn.disabled = state.busy;
        });
        if (els.note) {
            els.note.textContent =
                state.provider === "Razorpay"
                    ? configEl.dataset.labelRazorpayNote
                    : configEl.dataset.labelMockNote;
        }
    };

    const setBusy = (busy, label) => {
        state.busy = busy;
        els.busyWrap.hidden = !busy;
        if (busy) {
            els.busyLabel.textContent = label || "Processing...";
        }
        els.submitBtn.disabled = busy;
        els.closeBtn.disabled = busy;
        els.refetchBtn.disabled = busy;
        renderSelections();
    };

    const showFormMode = () => {
        state.phase = "select";
        els.resultWrap.hidden = true;
        els.fieldsWrap.hidden = false;
        els.submitBtn.hidden = false;
        els.resumeWrap.hidden = !state.activeOrder;
        if (state.activeOrder) {
            els.resumeText.textContent = `${state.activeOrder.order.gatewayOrderId || "#" + state.activeOrder.order.paymentTransactionId}`;
        }
        renderSelections();
    };

    const showResult = ({ tone, title, desc, txResult, allowRetry, allowRefetch, allowSwitchMock }) => {
        els.fieldsWrap.hidden = true;
        els.resumeWrap.hidden = true;
        els.submitBtn.hidden = true;
        els.resultWrap.hidden = false;

        els.resultBox.className = `mdms-payment-result-box tone-${tone || "neutral"}`;
        els.resultTitle.textContent = title;
        els.resultDesc.textContent = desc || "";

        if (txResult && (txResult.receiptNumber || txResult.gatewayPaymentId)) {
            els.resultDl.hidden = false;
            els.receiptNumber.textContent = txResult.receiptNumber || "—";
            els.gatewayRef.textContent = txResult.gatewayPaymentId || "—";
        } else {
            els.resultDl.hidden = true;
        }

        const succeeded = txResult && txResult.status === "Succeeded";
        els.viewReceiptBtn.hidden = !succeeded;
        els.downloadReceiptLink.hidden = !succeeded;
        if (succeeded) {
            els.viewReceiptBtn.dataset.txId = String(txResult.paymentTransactionId);
            els.downloadReceiptLink.href = configEl.dataset.receiptPdfTemplate.replace("{txId}", String(txResult.paymentTransactionId));
            els.statusBadge.textContent = "Paid";
            els.statusBadge.className = "status-badge status-success";
        }

        els.retryBtn.hidden = !allowRetry;
        els.refetchBtn.hidden = !allowRefetch;
        els.switchMockBtn.hidden = !allowSwitchMock;
    };

    const handlePaymentResult = (result) => {
        const billId = state.bill?.billId;
        if (billId) {
            clearStoredOrder(billId);
            state.activeOrder = null;
        }
        document.dispatchEvent(new CustomEvent("mdms:payment-settled", { detail: { billId, result } }));

        if (result.status === "Succeeded") {
            state.phase = "succeeded";
            showResult({
                tone: "success",
                title: configEl.dataset.labelSuccessTitle,
                desc: `Receipt ${result.receiptNumber || "#" + result.paymentTransactionId} is ready.`,
                txResult: result,
            });
            window.mdmsToast?.(configEl.dataset.labelSuccessTitle);
        } else if (result.status === "PendingVerification") {
            state.phase = "pending_verification";
            showResult({
                tone: "warning",
                title: configEl.dataset.labelPendingTitle,
                desc: result.failureReason || configEl.dataset.labelPendingDesc,
                txResult: result,
                allowRefetch: true,
            });
        } else if (result.status === "CapturedUnapplied") {
            state.phase = "captured_unapplied";
            showResult({
                tone: "warning",
                title: configEl.dataset.labelCapturedTitle,
                desc: result.failureReason || "Payment was captured at Razorpay and awaits reconciliation.",
                txResult: result,
                allowRefetch: true,
            });
        } else if (result.status === "Cancelled") {
            state.phase = "cancelled";
            showResult({
                tone: "neutral",
                title: configEl.dataset.labelCancelledTitle,
                desc: result.failureReason || configEl.dataset.labelCancelledDesc,
                allowRetry: true,
            });
        } else if (result.status === "Expired") {
            state.phase = "expired";
            if (billId) state.idempotencyKey = generateIdempotencyKey(billId);
            showResult({
                tone: "warning",
                title: configEl.dataset.labelExpiredTitle,
                desc: result.failureReason || configEl.dataset.labelExpiredDesc,
                allowRetry: true,
            });
        } else {
            state.phase = "failed";
            if (billId) state.idempotencyKey = generateIdempotencyKey(billId);
            showResult({
                tone: "danger",
                title: configEl.dataset.labelFailedTitle,
                desc: result.failureReason || "The payment transaction failed.",
                allowRetry: true,
            });
        }
    };

    const handleFailureError = (error) => {
        const billId = state.bill?.billId;
        const code = error?.errorCode || null;
        if (code === "payment_order_expired" || code === "bill_amount_updated") {
            if (billId) {
                clearStoredOrder(billId);
                state.activeOrder = null;
                state.idempotencyKey = generateIdempotencyKey(billId);
            }
            document.dispatchEvent(new CustomEvent("mdms:payment-settled", { detail: { billId } }));
            showResult({
                tone: "warning",
                title: configEl.dataset.labelExpiredTitle,
                desc: error.message || configEl.dataset.labelExpiredDesc,
                allowRetry: true,
            });
            return;
        }
        if (code === "bill_already_paid") {
            if (billId) clearStoredOrder(billId);
            document.dispatchEvent(new CustomEvent("mdms:payment-settled", { detail: { billId } }));
            showResult({
                tone: "success",
                title: configEl.dataset.labelSuccessTitle,
                desc: error.message,
                allowRefetch: true,
            });
            return;
        }
        if (code === "razorpay_provider_disabled" || code === "razorpay_invalid_configuration") {
            showResult({
                tone: "danger",
                title: configEl.dataset.labelFailedTitle,
                desc: error.message,
                allowRetry: true,
                allowSwitchMock: true,
            });
            return;
        }
        if (code === "active_checkout_exists" && billId) {
            state.idempotencyKey = generateIdempotencyKey(billId);
        }
        showResult({
            tone: "danger",
            title: configEl.dataset.labelFailedTitle,
            desc: error?.message || "Payment could not be processed.",
            allowRetry: true,
            allowRefetch: true,
        });
    };

    const runCheckout = async (reuseExistingOrder) => {
        if (!state.bill || state.busy) return;
        const billId = state.bill.billId;

        setBusy(true, configEl.dataset.labelCreating);
        els.fieldsWrap.hidden = true;
        els.resumeWrap.hidden = true;
        els.resultWrap.hidden = true;

        try {
            const active = reuseExistingOrder ? state.activeOrder : null;
            const order = active
                ? active.order
                : await postJson(configEl.dataset.orderUrlTemplate.replace("{billId}", String(billId)), {
                    provider: state.provider,
                    paymentMethod: state.method,
                    idempotencyKey: state.idempotencyKey,
                });

            if (!active) {
                const stored = { idempotencyKey: state.idempotencyKey, order, paymentMethod: state.method };
                saveStoredOrder(billId, stored);
                state.activeOrder = stored;
            }

            if (state.provider === "Mock") {
                setBusy(true, configEl.dataset.labelProcessingMock);
                const result = await postJson(
                    configEl.dataset.mockUrlTemplate.replace("{billId}", String(billId)),
                    {
                        paymentTransactionId: order.paymentTransactionId,
                        paymentMethod: state.method,
                        simulateOutcome: state.mockOutcome,
                    },
                );
                setBusy(false);
                handlePaymentResult(result);
                return;
            }

            if (!order.razorpayKeyId || !order.gatewayOrderId) {
                throw { errorCode: "razorpay_invalid_configuration", message: "Razorpay checkout key/order missing." };
            }

            setBusy(true, configEl.dataset.labelOpening);
            await loadRazorpaySdk();

            let callbackHandled = false;
            let lastGatewayFailure = null;
            const rzpMethod =
                state.method === "UPI"
                    ? "upi"
                    : state.method === "Card"
                        ? "card"
                        : state.method === "NetBanking"
                            ? "netbanking"
                            : undefined;

            const ensureDialogOpen = () => {
                if (!checkoutDialog.open) {
                    checkoutDialog.showModal();
                }
            };

            const rzp = new window.Razorpay({
                key: order.razorpayKeyId,
                amount: order.amountMinorUnits,
                currency: order.currency,
                name: "MDMS Utility Billing",
                description: `Bill #${billId} · ${state.bill.billingMonthLabel}`,
                order_id: order.gatewayOrderId,
                prefill: {
                    name: configEl.dataset.customerName || undefined,
                    email: configEl.dataset.customerEmail || undefined,
                    method: rzpMethod,
                },
                notes: {
                    billId: String(billId),
                    paymentTransactionId: String(order.paymentTransactionId),
                },
                theme: { color: "#b45309" },
                handler: async (response) => {
                    callbackHandled = true;
                    ensureDialogOpen();
                    setBusy(true, configEl.dataset.labelVerifying);
                    try {
                        const result = await postJson(configEl.dataset.verifyUrl, {
                            paymentTransactionId: order.paymentTransactionId,
                            razorpayOrderId: response.razorpay_order_id,
                            razorpayPaymentId: response.razorpay_payment_id,
                            razorpaySignature: response.razorpay_signature,
                        });
                        setBusy(false);
                        handlePaymentResult(result);
                    } catch (verifyErr) {
                        setBusy(false);
                        handleFailureError(verifyErr);
                    }
                },
                modal: {
                    escape: true,
                    ondismiss: () => {
                        if (callbackHandled) return;
                        ensureDialogOpen();
                        setBusy(false);
                        if (lastGatewayFailure) {
                            showResult({
                                tone: "danger",
                                title: configEl.dataset.labelFailedTitle,
                                desc: lastGatewayFailure.reason,
                                allowRetry: true,
                            });
                            return;
                        }
                        showResult({
                            tone: "neutral",
                            title: configEl.dataset.labelCancelledTitle,
                            desc: configEl.dataset.labelCancelledDesc,
                            allowRetry: true,
                            allowRefetch: true,
                        });
                    },
                },
            });

            rzp.on("payment.failed", (evt) => {
                clearStoredOrder(billId);
                state.activeOrder = null;
                state.idempotencyKey = generateIdempotencyKey(billId);
                lastGatewayFailure = {
                    reason: evt?.error?.description || evt?.error?.reason || "Payment was declined by Razorpay.",
                };
            });

            // Close native <dialog> top-layer overlay so Razorpay Checkout appears on top and receives input.
            if (checkoutDialog.open) {
                checkoutDialog.close();
            }
            rzp.open();
        } catch (err) {
            if (!checkoutDialog.open) {
                checkoutDialog.showModal();
            }
            setBusy(false);
            handleFailureError(err);
        }
    };

    const refetchPaymentStatus = async () => {
        if (!state.bill || state.busy) return;
        const billId = state.bill.billId;
        setBusy(true, configEl.dataset.labelRefetching);
        try {
            const payload = await getJson(
                configEl.dataset.statusUrlTemplate.replace("{billId}", String(billId)),
            );
            setBusy(false);
            document.dispatchEvent(new CustomEvent("mdms:payment-settled", { detail: { billId } }));

            const succeeded = Array.isArray(payload.transactions)
                ? payload.transactions.find((t) => t.status === "Succeeded")
                : null;
            if (succeeded || payload.billStatus === "Paid") {
                clearStoredOrder(billId);
                state.activeOrder = null;
                handlePaymentResult(
                    succeeded || {
                        paymentTransactionId: 0,
                        billId,
                        status: "Succeeded",
                        receiptNumber: null,
                        gatewayPaymentId: null,
                    },
                );
                return;
            }

            const latest = Array.isArray(payload.transactions) ? payload.transactions[0] : null;
            if (latest) {
                handlePaymentResult(latest);
            } else {
                showFormMode();
            }
        } catch (err) {
            setBusy(false);
            handleFailureError(err);
        }
    };

    const openCheckoutForBill = (bill) => {
        state.bill = bill;
        const stored = readStoredOrder(bill.billId);
        state.activeOrder = stored;
        state.idempotencyKey = stored?.idempotencyKey || generateIdempotencyKey(bill.billId);
        state.provider = stored?.order?.provider === "Mock" ? "Mock" : "Razorpay";
        state.method = stored?.paymentMethod || "UPI";
        state.mockOutcome = "Success";

        els.subtitle.textContent = `Bill #${bill.billId} · ${bill.billingMonthLabel} · ${bill.meterNumberLabel || "—"}`;
        els.amount.textContent = bill.amountLabel || formatCurrency(bill.totalAmountValue, bill.currency);
        if (bill.lateFeeLabel) {
            els.lateFee.hidden = false;
            els.lateFee.textContent = bill.lateFeeLabel;
        } else {
            els.lateFee.hidden = true;
        }
        els.statusBadge.textContent = bill.statusLabel || "Pending";
        els.statusBadge.className = `status-badge status-${(bill.statusVariant || "pending").toLowerCase()}`;
        els.due.textContent = bill.dueDateLabel ? `Due: ${bill.dueDateLabel}` : "";
        els.submitBtn.textContent = `${configEl.dataset.labelProceed} (${els.amount.textContent})`;

        setBusy(false);
        showFormMode();
        checkoutDialog.showModal();
    };

    const openReceiptModal = async (txId) => {
        const loadingEl = receiptDialog.querySelector("[data-receipt-loading]");
        const errorEl = receiptDialog.querySelector("[data-receipt-error]");
        const contentEl = receiptDialog.querySelector("[data-receipt-content]");
        const subtitleEl = receiptDialog.querySelector("[data-receipt-subtitle]");
        const downloadEl = receiptDialog.querySelector("[data-receipt-download]");

        loadingEl.hidden = false;
        errorEl.hidden = true;
        contentEl.hidden = true;
        subtitleEl.textContent = "";
        downloadEl.href = configEl.dataset.receiptPdfTemplate.replace("{txId}", String(txId));
        receiptDialog.showModal();

        try {
            const meta = await getJson(
                configEl.dataset.receiptMetaTemplate.replace("{txId}", String(txId)),
            );
            loadingEl.hidden = true;
            contentEl.hidden = false;
            subtitleEl.textContent = `${meta.receiptNumber} · Bill #${meta.billId}`;
            receiptDialog.querySelector("[data-receipt-badge-number]").textContent = meta.receiptNumber;
            receiptDialog.querySelector("[data-receipt-number]").textContent = meta.receiptNumber;
            receiptDialog.querySelector("[data-receipt-amount]").textContent = formatCurrency(meta.amount, meta.currency);
            receiptDialog.querySelector("[data-receipt-customer]").textContent = meta.customerName;
            receiptDialog.querySelector("[data-receipt-meter]").textContent = meta.meterNumber;
            receiptDialog.querySelector("[data-receipt-month]").textContent = meta.billingMonth;
            receiptDialog.querySelector("[data-receipt-method]").textContent = [meta.paymentMethod, meta.provider].filter(Boolean).join(" · ");
            receiptDialog.querySelector("[data-receipt-gateway]").textContent = meta.gatewayPaymentId || "—";
            receiptDialog.querySelector("[data-receipt-paid-at]").textContent = meta.completedAtUtc
                ? new Date(meta.completedAtUtc).toLocaleString()
                : "—";
        } catch (err) {
            loadingEl.hidden = true;
            errorEl.hidden = false;
            errorEl.textContent = err?.message || "Unable to load receipt details.";
        }
    };

    // Wire Checkout Dialog UI events
    checkoutDialog.querySelectorAll("[data-choice-provider]").forEach((btn) => {
        btn.addEventListener("click", () => {
            if (state.busy) return;
            state.provider = btn.getAttribute("data-choice-provider") || "Razorpay";
            renderSelections();
        });
    });

    checkoutDialog.querySelectorAll("[data-choice-method]").forEach((btn) => {
        btn.addEventListener("click", () => {
            if (state.busy) return;
            state.method = btn.getAttribute("data-choice-method") || "UPI";
            renderSelections();
        });
    });

    checkoutDialog.querySelectorAll("[data-choice-outcome]").forEach((btn) => {
        btn.addEventListener("click", () => {
            if (state.busy) return;
            state.mockOutcome = btn.getAttribute("data-choice-outcome") || "Success";
            renderSelections();
        });
    });

    els.submitBtn?.addEventListener("click", () => void runCheckout(false));
    els.resumeBtn?.addEventListener("click", () => void runCheckout(true));
    els.refetchBtn?.addEventListener("click", () => void refetchPaymentStatus());
    els.retryBtn?.addEventListener("click", showFormMode);
    els.switchMockBtn?.addEventListener("click", () => {
        state.provider = "Mock";
        showFormMode();
    });
    els.viewReceiptBtn?.addEventListener("click", () => {
        const txId = Number(els.viewReceiptBtn.dataset.txId);
        checkoutDialog.close();
        if (txId > 0) void openReceiptModal(txId);
    });
    els.closeBtn?.addEventListener("click", () => {
        if (!state.busy) checkoutDialog.close();
    });
    checkoutDialog.addEventListener("cancel", (evt) => {
        if (state.busy) evt.preventDefault();
    });

    // Receipt Dialog events
    receiptDialog.querySelector("[data-receipt-close]")?.addEventListener("click", () => receiptDialog.close());
    receiptDialog.querySelector("[data-receipt-print]")?.addEventListener("click", () => window.print());

    // Delegated page trigger handlers
    document.addEventListener("click", (evt) => {
        if (!(evt.target instanceof Element)) return;
        const payTrigger = evt.target.closest("[data-pay-bill-id]");
        if (payTrigger) {
            const billId = Number(payTrigger.getAttribute("data-pay-bill-id"));
            if (!billId) return;
            openCheckoutForBill({
                billId,
                billingMonthLabel: payTrigger.getAttribute("data-pay-bill-month") || "",
                amountLabel: payTrigger.getAttribute("data-pay-bill-amount") || "",
                lateFeeLabel: payTrigger.getAttribute("data-pay-bill-latefee") || "",
                dueDateLabel: payTrigger.getAttribute("data-pay-bill-due") || "",
                meterNumberLabel: payTrigger.getAttribute("data-pay-bill-meter") || "—",
                statusLabel: payTrigger.getAttribute("data-pay-bill-status") || "Pending",
                statusVariant: payTrigger.getAttribute("data-pay-bill-status-variant") || "pending",
                totalAmountValue: Number(payTrigger.getAttribute("data-pay-bill-raw-amount") || 0),
                currency: payTrigger.getAttribute("data-pay-bill-currency") || "INR",
            });
            return;
        }

        const receiptTrigger = evt.target.closest("[data-view-receipt-id]");
        if (receiptTrigger) {
            const txId = Number(receiptTrigger.getAttribute("data-view-receipt-id"));
            if (txId > 0) {
                void openReceiptModal(txId);
            }
        }
    });

    window.mdmsOpenCheckoutForBill = openCheckoutForBill;
    window.mdmsOpenReceiptModal = openReceiptModal;
})();
