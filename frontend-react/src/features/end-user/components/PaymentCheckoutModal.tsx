import { useRef, useState } from "react";
import { useTranslation } from "react-i18next";
import {
  AlertCircle,
  CheckCircle2,
  Clock,
  CreditCard,
  Download,
  Loader2,
  RefreshCw,
  ShieldCheck,
  XCircle,
} from "lucide-react";
import { toast } from "sonner";
import {
  Button,
  Dialog,
  DialogContent,
  DialogDescription,
  DialogHeader,
  DialogTitle,
  StatusBadge,
} from "../../../shared/components";
import { PermissionButton } from "../../../shared/components/PermissionButton";
import { isApiError } from "../../../shared/types/api";
import {
  createPaymentOrder,
  downloadPaymentReceiptPdf,
  executeMockPayment,
  getBillDetails,
  getPaymentsPaged,
  verifyRazorpayPayment,
} from "../services/endUserService";
import type {
  MockSimulateOutcome,
  PaymentMethod,
  PaymentOrderResponse,
  PaymentProvider,
  PaymentResult,
} from "../types/endUser";
import { formatCurrency, formatDate, formatMonth } from "../utils";
import { loadRazorpayCheckout } from "../utils/razorpayLoader";
import { triggerFileDownload } from "./PaymentReceiptModal";

export interface CheckoutBillSummary {
  billId: number;
  billingMonth: string;
  totalAmount: number;
  lateFee?: number | null;
  currency?: string | null;
  dueDate: string;
  status: string;
  meterNumber?: string | null;
  meterNumbers?: string[];
}

export interface PaymentCheckoutModalProps {
  bill: CheckoutBillSummary | null;
  open: boolean;
  onOpenChange: (open: boolean) => void;
  customerName?: string;
  customerEmail?: string;
  onSettled: () => void;
  onViewReceipt?: (paymentTransactionId: number) => void;
}

interface StoredPendingOrder {
  idempotencyKey: string;
  order: PaymentOrderResponse;
  paymentMethod: PaymentMethod;
}

type CheckoutPhase =
  | "select"
  | "creating_order"
  | "opening_razorpay"
  | "verifying"
  | "processing_mock"
  | "succeeded"
  | "pending_verification"
  | "captured_unapplied"
  | "failed"
  | "cancelled"
  | "expired";

function generateIdempotencyKey(billId: number): string {
  const random =
    typeof crypto !== "undefined" && typeof crypto.randomUUID === "function"
      ? crypto.randomUUID().replace(/-/g, "").slice(0, 16)
      : `${Date.now().toString(36)}-${Math.random().toString(36).slice(2, 10)}`;
  return `mdms-b${billId}-${random}`;
}

function getStorageKey(billId: number): string {
  return `mdms.checkout.pending.${billId}`;
}

function readStoredOrder(billId: number): StoredPendingOrder | null {
  try {
    const raw = sessionStorage.getItem(getStorageKey(billId));
    if (!raw) return null;
    const parsed = JSON.parse(raw) as StoredPendingOrder;
    if (!parsed?.order?.expiresAtUtc) return parsed;
    if (Date.parse(parsed.order.expiresAtUtc) <= Date.now()) {
      sessionStorage.removeItem(getStorageKey(billId));
      return null;
    }
    return parsed;
  } catch {
    return null;
  }
}

function writeStoredOrder(billId: number, value: StoredPendingOrder): void {
  try {
    sessionStorage.setItem(getStorageKey(billId), JSON.stringify(value));
  } catch {
    // Ignore storage errors in restricted browsing modes.
  }
}

function clearStoredOrder(billId: number): void {
  try {
    sessionStorage.removeItem(getStorageKey(billId));
  } catch {
    // Ignore storage errors.
  }
}

export function PaymentCheckoutModal({
  bill,
  open,
  ...props
}: PaymentCheckoutModalProps) {
  if (!open || !bill) {
    return null;
  }

  return <PaymentCheckoutModalContent key={bill.billId} bill={bill} open={open} {...props} />;
}

function PaymentCheckoutModalContent({
  bill,
  open,
  onOpenChange,
  customerName,
  customerEmail,
  onSettled,
  onViewReceipt,
}: Omit<PaymentCheckoutModalProps, "bill"> & { bill: CheckoutBillSummary }) {
  const { t } = useTranslation();
  const [initialStoredOrder] = useState<StoredPendingOrder | null>(() => readStoredOrder(bill.billId));
  const [provider, setProvider] = useState<PaymentProvider>(() =>
    initialStoredOrder?.order.provider === "Mock" ? "Mock" : "Razorpay",
  );
  const [method, setMethod] = useState<PaymentMethod>(
    () => initialStoredOrder?.paymentMethod ?? "UPI",
  );
  const [mockOutcome, setMockOutcome] = useState<MockSimulateOutcome>("Success");
  const [phase, setPhase] = useState<CheckoutPhase>("select");
  const [result, setResult] = useState<PaymentResult | null>(null);
  const [activeOrder, setActiveOrder] = useState<StoredPendingOrder | null>(initialStoredOrder);
  const [errorMessage, setErrorMessage] = useState<string | null>(null);
  const [errorCode, setErrorCode] = useState<string | null>(null);
  const [idempotencyKey, setIdempotencyKey] = useState<string>(
    () => initialStoredOrder?.idempotencyKey ?? generateIdempotencyKey(bill.billId),
  );
  const [downloadingReceipt, setDownloadingReceipt] = useState(false);
  const [refetching, setRefetching] = useState(false);

  const submitLockRef = useRef(false);

  const currency = bill.currency ?? undefined;
  const meterDisplay =
    bill.meterNumber ||
    (bill.meterNumbers && bill.meterNumbers.length > 0 ? bill.meterNumbers.join(", ") : "—");
  const isBusy =
    phase === "creating_order" ||
    phase === "opening_razorpay" ||
    phase === "verifying" ||
    phase === "processing_mock" ||
    refetching;

  const availableMethods: readonly { value: PaymentMethod; label: string }[] =
    provider === "Mock"
      ? [
          { value: "UPI", label: t("endUser.payments.methodUpi") },
          { value: "Card", label: t("endUser.payments.methodCard") },
          { value: "NetBanking", label: t("endUser.payments.methodNetBanking") },
          { value: "Simulated", label: t("endUser.payments.methodSimulated") },
        ]
      : [
          { value: "UPI", label: t("endUser.payments.methodUpi") },
          { value: "Card", label: t("endUser.payments.methodCard") },
          { value: "NetBanking", label: t("endUser.payments.methodNetBanking") },
        ];

  const handleProviderChange = (nextProvider: PaymentProvider) => {
    if (isBusy) return;
    setProvider(nextProvider);
    setErrorMessage(null);
    setErrorCode(null);
    if (nextProvider === "Razorpay" && method === "Simulated") {
      setMethod("UPI");
    }
    if (!activeOrder || activeOrder.order.provider !== nextProvider) {
      setIdempotencyKey(generateIdempotencyKey(bill.billId));
    }
  };

  const applyAuthoritativeResult = (paymentResult: PaymentResult) => {
    setResult(paymentResult);
    switch (paymentResult.status) {
      case "Succeeded":
        clearStoredOrder(bill.billId);
        setActiveOrder(null);
        setPhase("succeeded");
        onSettled();
        toast.success(
          t("endUser.payments.successDesc", {
            receipt: paymentResult.receiptNumber ?? `#${paymentResult.paymentTransactionId}`,
          }),
        );
        break;
      case "PendingVerification":
        setPhase("pending_verification");
        break;
      case "CapturedUnapplied":
        clearStoredOrder(bill.billId);
        setActiveOrder(null);
        setPhase("captured_unapplied");
        onSettled();
        break;
      case "Cancelled":
        clearStoredOrder(bill.billId);
        setActiveOrder(null);
        setPhase("cancelled");
        break;
      case "Expired":
        clearStoredOrder(bill.billId);
        setActiveOrder(null);
        setPhase("expired");
        break;
      default:
        clearStoredOrder(bill.billId);
        setActiveOrder(null);
        setErrorMessage(paymentResult.failureReason ?? t("endUser.payments.failedTitle"));
        setPhase("failed");
        break;
    }
  };

  const openRazorpaySdkCheckout = async (
    order: PaymentOrderResponse,
    selectedMethod: PaymentMethod,
  ) => {
    if (!order.razorpayKeyId) {
      setErrorMessage("Razorpay public test key was not returned by the server.");
      setPhase("failed");
      return;
    }

    setPhase("opening_razorpay");
    const Razorpay = await loadRazorpayCheckout();
    const rzpMethod =
      selectedMethod === "UPI"
        ? "upi"
        : selectedMethod === "Card"
          ? "card"
          : selectedMethod === "NetBanking"
            ? "netbanking"
            : undefined;

    let callbackHandled = false;
    let lastGatewayFailure: { code: string | null; reason: string } | null = null;
    const checkout = new Razorpay({
      key: order.razorpayKeyId,
      amount: order.amountMinorUnits,
      currency: order.currency,
      name: "MDMS Electricity Billing",
      description: `Bill #${bill.billId} · ${formatMonth(bill.billingMonth)}`,
      order_id: order.gatewayOrderId,
      prefill: {
        name: customerName,
        email: customerEmail,
        method: rzpMethod,
      },
      theme: {
        color: "#b45309",
      },
      modal: {
        escape: true,
        ondismiss: () => {
          if (callbackHandled) return;
          if (lastGatewayFailure) {
            setErrorCode(lastGatewayFailure.code);
            setErrorMessage(lastGatewayFailure.reason);
            setPhase("failed");
            return;
          }
          setErrorMessage(t("endUser.payments.cancelledDesc"));
          setPhase("cancelled");
        },
      },
      handler: (response) => {
        callbackHandled = true;
        setPhase("verifying");
        verifyRazorpayPayment({
          paymentTransactionId: order.paymentTransactionId,
          razorpayOrderId: response.razorpay_order_id,
          razorpayPaymentId: response.razorpay_payment_id,
          razorpaySignature: response.razorpay_signature,
        })
          .then((verified) => {
            applyAuthoritativeResult(verified);
          })
          .catch((verifyError: unknown) => {
            if (isApiError(verifyError)) {
              setErrorCode(verifyError.errorCode ?? null);
              setErrorMessage(verifyError.message);
              if (
                verifyError.errorCode === "invalid_razorpay_signature" ||
                verifyError.errorCode === "razorpay_payment_mismatch" ||
                verifyError.errorCode === "payment_transaction_terminal"
              ) {
                clearStoredOrder(bill.billId);
                setActiveOrder(null);
                setPhase("failed");
              } else {
                setPhase("pending_verification");
              }
            } else {
              setErrorMessage(t("endUser.payments.pendingDesc"));
              setPhase("pending_verification");
            }
          });
      },
    });

    checkout.on("payment.failed", (failure) => {
      const reason =
        failure?.error?.description ||
        failure?.error?.reason ||
        t("endUser.payments.failedTitle");
      lastGatewayFailure = {
        code: failure?.error?.code ?? "razorpay_payment_failed",
        reason,
      };
    });

    checkout.open();
  };

  const handleStartPayment = async (resumeExisting = false) => {
    if (submitLockRef.current || isBusy) {
      return;
    }

    submitLockRef.current = true;
    setErrorMessage(null);
    setErrorCode(null);

    try {
      let orderToUse: PaymentOrderResponse;
      let keyToUse = idempotencyKey || generateIdempotencyKey(bill.billId);
      let methodToUse = method;

      if (resumeExisting && activeOrder) {
        keyToUse = activeOrder.idempotencyKey;
        methodToUse = activeOrder.paymentMethod;
        setPhase("creating_order");
        orderToUse = await createPaymentOrder(bill.billId, {
          provider: activeOrder.order.provider === "Mock" ? "Mock" : "Razorpay",
          paymentMethod: methodToUse,
          idempotencyKey: keyToUse,
        });
      } else {
        setPhase("creating_order");
        orderToUse = await createPaymentOrder(bill.billId, {
          provider,
          paymentMethod: methodToUse,
          idempotencyKey: keyToUse,
        });
      }

      const pendingEntry: StoredPendingOrder = {
        idempotencyKey: keyToUse,
        order: orderToUse,
        paymentMethod: methodToUse,
      };
      setActiveOrder(pendingEntry);
      writeStoredOrder(bill.billId, pendingEntry);

      if (orderToUse.provider === "Mock") {
        setPhase("processing_mock");
        const mockResult = await executeMockPayment(bill.billId, {
          paymentTransactionId: orderToUse.paymentTransactionId,
          paymentMethod: methodToUse,
          simulateOutcome: mockOutcome,
        });
        applyAuthoritativeResult(mockResult);
      } else {
        await openRazorpaySdkCheckout(orderToUse, methodToUse);
      }
    } catch (error: unknown) {
      if (isApiError(error)) {
        setErrorCode(error.errorCode ?? null);
        setErrorMessage(error.message);

        if (
          error.errorCode === "payment_order_expired" ||
          error.errorCode === "bill_amount_updated" ||
          error.errorCode === "idempotency_key_already_used" ||
          error.errorCode === "idempotency_key_conflict"
        ) {
          clearStoredOrder(bill.billId);
          setActiveOrder(null);
          setIdempotencyKey(generateIdempotencyKey(bill.billId));
          setPhase("expired");
        } else if (error.errorCode === "bill_already_paid") {
          clearStoredOrder(bill.billId);
          setActiveOrder(null);
          onSettled();
          setPhase("failed");
        } else if (error.errorCode === "active_checkout_exists") {
          setPhase("pending_verification");
        } else {
          setPhase("failed");
        }
      } else {
        setErrorMessage(
          error instanceof Error ? error.message : t("endUser.payments.failedTitle"),
        );
        setPhase("failed");
      }
    } finally {
      submitLockRef.current = false;
    }
  };

  const handleRefetchStatus = async () => {
    if (refetching) return;
    setRefetching(true);
    try {
      const [latestDetail, txPage] = await Promise.all([
        getBillDetails(bill.billId),
        getPaymentsPaged({ billId: bill.billId, page: 1, pageSize: 5 }),
      ]);

      const latestTx = txPage.items[0];
      if (latestDetail.status === "Paid" && latestTx?.status === "Succeeded") {
        applyAuthoritativeResult({
          paymentTransactionId: latestTx.paymentTransactionId,
          billId: latestTx.billId,
          provider: latestTx.provider,
          paymentMethod: latestTx.paymentMethod,
          amount: latestTx.amount,
          currency: latestTx.currency,
          status: "Succeeded",
          gatewayOrderId: latestTx.gatewayOrderId,
          gatewayPaymentId: latestTx.gatewayPaymentId,
          receiptNumber: latestTx.receiptNumber,
          failureCode: null,
          failureReason: null,
          createdAtUtc: latestTx.createdAtUtc,
          verifiedAtUtc: latestTx.completedAtUtc,
          completedAtUtc: latestTx.completedAtUtc,
        });
        return;
      }

      if (latestTx) {
        if (latestTx.status === "Created" || latestTx.status === "PendingVerification") {
          setErrorMessage(
            latestTx.failureReason ?? t("endUser.payments.pendingDesc"),
          );
          setPhase("pending_verification");
        } else if (latestTx.status === "Expired") {
          clearStoredOrder(bill.billId);
          setActiveOrder(null);
          setIdempotencyKey(generateIdempotencyKey(bill.billId));
          setPhase("expired");
        } else if (latestTx.status === "Cancelled") {
          clearStoredOrder(bill.billId);
          setActiveOrder(null);
          setIdempotencyKey(generateIdempotencyKey(bill.billId));
          setPhase("cancelled");
        } else if (latestTx.status === "Failed") {
          clearStoredOrder(bill.billId);
          setActiveOrder(null);
          setIdempotencyKey(generateIdempotencyKey(bill.billId));
          setErrorMessage(latestTx.failureReason ?? t("endUser.payments.failedTitle"));
          setPhase("failed");
        }
      }
      onSettled();
    } catch (error: unknown) {
      toast.error(isApiError(error) ? error.message : t("endUser.billDetails.loadError"));
    } finally {
      setRefetching(false);
    }
  };

  const handleDownloadSuccessReceipt = async () => {
    if (!result || downloadingReceipt) return;
    setDownloadingReceipt(true);
    try {
      const file = await downloadPaymentReceiptPdf(result.paymentTransactionId);
      triggerFileDownload(file.blob, file.fileName);
      toast.success(
        t("endUser.payments.receiptDownloadSuccess", { fileName: file.fileName }),
      );
    } catch (error: unknown) {
      toast.error(isApiError(error) ? error.message : t("endUser.payments.receiptLoadError"));
    } finally {
      setDownloadingReceipt(false);
    }
  };

  const handleResetToForm = () => {
    setErrorMessage(null);
    setErrorCode(null);
    setResult(null);
    setIdempotencyKey(generateIdempotencyKey(bill.billId));
    setPhase("select");
  };

  const isRazorpayDisabledError =
    errorCode === "razorpay_provider_disabled" ||
    errorCode === "razorpay_invalid_configuration";

  return (
    <Dialog
      open={open && phase !== "opening_razorpay"}
      onOpenChange={(nextOpen) => {
        if (!nextOpen && isBusy) return;
        onOpenChange(nextOpen);
      }}
    >
      <DialogContent className="max-w-lg">
        <DialogHeader>
          <DialogTitle className="flex items-center gap-2">
            <CreditCard className="size-4 text-primary" />
            {t("endUser.payments.payBillTitle")}
          </DialogTitle>
          <DialogDescription>
            Bill #{bill.billId} · {formatMonth(bill.billingMonth)} · {meterDisplay}
          </DialogDescription>
        </DialogHeader>

        <div className="rounded-xl border border-border bg-surface p-4">
          <div className="flex flex-wrap items-start justify-between gap-3">
            <div>
              <p className="eyebrow">{t("endUser.payments.payableAmount")}</p>
              <p className="num mt-1 text-2xl font-semibold text-foreground">
                {formatCurrency(bill.totalAmount, currency)}
              </p>
              {(bill.lateFee ?? 0) > 0 && (
                <p className="num mt-0.5 text-xs font-medium text-warning">
                  {t("endUser.payments.lateFeeNotice", {
                    fee: formatCurrency(bill.lateFee!, currency),
                  })}
                </p>
              )}
            </div>
            <div className="text-right">
              <StatusBadge status={phase === "succeeded" ? "Paid" : bill.status} size="md" />
              <p className="num mt-1.5 text-xs text-muted-foreground">
                {t("endUser.bills.dueDate")}: {formatDate(bill.dueDate)}
              </p>
            </div>
          </div>
        </div>

        {phase === "succeeded" && result ? (
          <div className="space-y-4">
            <div className="rounded-xl border border-success/30 bg-success-soft p-4 text-sm">
              <div className="flex items-start gap-2.5 text-success">
                <CheckCircle2 className="mt-0.5 size-4 shrink-0" />
                <div>
                  <p className="font-semibold">{t("endUser.payments.successTitle")}</p>
                  <p className="mt-1 text-xs">
                    {t("endUser.payments.successDesc", {
                      receipt: result.receiptNumber ?? `#${result.paymentTransactionId}`,
                    })}
                  </p>
                </div>
              </div>
              <dl className="mt-3 grid gap-2 border-t border-success/20 pt-3 text-xs sm:grid-cols-2">
                <div>
                  <dt className="text-muted-foreground">{t("endUser.payments.receiptNumber")}</dt>
                  <dd className="num font-medium text-foreground">
                    {result.receiptNumber ?? "—"}
                  </dd>
                </div>
                <div>
                  <dt className="text-muted-foreground">{t("endUser.payments.gatewayRef")}</dt>
                  <dd className="font-mono text-foreground">{result.gatewayPaymentId ?? "—"}</dd>
                </div>
              </dl>
            </div>

            <div className="flex flex-wrap justify-end gap-2">
              {onViewReceipt && (
                <PermissionButton permission="payments.receipt.download"
                  type="button"
                  variant="outline"
                  size="sm"
                  onClick={() => onViewReceipt(result.paymentTransactionId)}
                >
                  {t("endUser.payments.viewReceipt")}
                </PermissionButton>
              )}
              <PermissionButton permission="payments.receipt.download"
                type="button"
                size="sm"
                onClick={handleDownloadSuccessReceipt}
                disabled={downloadingReceipt}
              >
                {downloadingReceipt ? (
                  <Loader2 className="size-3.5 animate-spin" />
                ) : (
                  <Download className="size-3.5" />
                )}
                {t("endUser.payments.downloadReceipt")}
              </PermissionButton>
            </div>
          </div>
        ) : phase === "creating_order" ||
          phase === "opening_razorpay" ||
          phase === "verifying" ||
          phase === "processing_mock" ? (
          <div className="flex flex-col items-center gap-3 rounded-xl border border-border bg-surface px-4 py-8 text-center">
            <Loader2 className="size-6 animate-spin text-primary" />
            <p className="text-sm font-medium text-foreground">
              {phase === "creating_order"
                ? t("endUser.payments.creatingOrder")
                : phase === "opening_razorpay"
                  ? t("endUser.payments.openingCheckout")
                  : phase === "verifying"
                    ? t("endUser.payments.verifyingPayment")
                    : t("endUser.payments.processingMock")}
            </p>
          </div>
        ) : phase === "pending_verification" || phase === "captured_unapplied" ? (
          <div className="space-y-4">
            <div className="rounded-xl border border-warning/30 bg-warning-soft p-4 text-sm">
              <div className="flex items-start gap-2.5 text-warning">
                <Clock className="mt-0.5 size-4 shrink-0" />
                <div>
                  <p className="font-semibold">
                    {phase === "captured_unapplied"
                      ? t("endUser.payments.capturedUnappliedTitle")
                      : t("endUser.payments.pendingTitle")}
                  </p>
                  <p className="mt-1 text-xs text-foreground">
                    {errorMessage ?? result?.failureReason ?? t("endUser.payments.pendingDesc")}
                  </p>
                </div>
              </div>
            </div>
            <div className="flex flex-wrap justify-end gap-2">
              {activeOrder &&
                activeOrder.order.provider === "Razorpay" &&
                phase === "pending_verification" && (
                  <Button
                    type="button"
                    variant="outline"
                    size="sm"
                    onClick={() => handleStartPayment(true)}
                  >
                    {t("endUser.payments.resumeOrder", {
                      orderId: activeOrder.order.gatewayOrderId,
                    })}
                  </Button>
                )}
              <Button
                type="button"
                size="sm"
                onClick={handleRefetchStatus}
                disabled={refetching}
              >
                {refetching ? (
                  <Loader2 className="size-3.5 animate-spin" />
                ) : (
                  <RefreshCw className="size-3.5" />
                )}
                {refetching ? t("endUser.payments.refetchingStatus") : t("endUser.payments.refetchStatus")}
              </Button>
            </div>
          </div>
        ) : phase === "failed" || phase === "cancelled" || phase === "expired" ? (
          <div className="space-y-4">
            <div
              role="alert"
              className={`rounded-xl border p-4 text-sm ${
                phase === "failed"
                  ? "border-destructive/30 bg-destructive-soft"
                  : "border-warning/30 bg-warning-soft"
              }`}
            >
              <div
                className={`flex items-start gap-2.5 ${
                  phase === "failed" ? "text-destructive" : "text-warning"
                }`}
              >
                {phase === "failed" ? (
                  <XCircle className="mt-0.5 size-4 shrink-0" />
                ) : (
                  <AlertCircle className="mt-0.5 size-4 shrink-0" />
                )}
                <div>
                  <p className="font-semibold">
                    {phase === "cancelled"
                      ? t("endUser.payments.cancelledTitle")
                      : phase === "expired"
                        ? t("endUser.payments.expiredTitle")
                        : t("endUser.payments.failedTitle")}
                  </p>
                  <p className="mt-1 text-xs text-foreground">
                    {errorMessage ??
                      (phase === "cancelled"
                        ? t("endUser.payments.cancelledDesc")
                        : t("endUser.payments.expiredDesc"))}
                  </p>
                </div>
              </div>
            </div>

            <div className="flex flex-wrap justify-end gap-2">
              {isRazorpayDisabledError && (
                <Button
                  type="button"
                  variant="outline"
                  size="sm"
                  onClick={() => {
                    setProvider("Mock");
                    handleResetToForm();
                  }}
                >
                  {t("endUser.payments.switchToMock")}
                </Button>
              )}
              {activeOrder &&
                phase === "cancelled" &&
                activeOrder.order.provider === "Razorpay" && (
                  <Button
                    type="button"
                    variant="outline"
                    size="sm"
                    onClick={() => handleStartPayment(true)}
                  >
                    {t("endUser.payments.resumeOrder", {
                      orderId: activeOrder.order.gatewayOrderId,
                    })}
                  </Button>
                )}
              <Button type="button" size="sm" onClick={handleResetToForm}>
                {t("endUser.payments.tryAgain")}
              </Button>
            </div>
          </div>
        ) : (
          <div className="space-y-4">
            {activeOrder && activeOrder.order.provider === "Razorpay" && (
              <div className="flex flex-wrap items-center justify-between gap-2 rounded-lg border border-primary/30 bg-primary-soft px-3 py-2 text-xs text-foreground">
                <span>
                  {t("endUser.payments.resumeOrder", {
                    orderId: activeOrder.order.gatewayOrderId,
                  })}
                </span>
                <Button
                  type="button"
                  variant="outline"
                  size="sm"
                  onClick={() => handleStartPayment(true)}
                >
                  {t("endUser.payments.resumeOrder", {
                    orderId: activeOrder.order.gatewayOrderId,
                  })}
                </Button>
              </div>
            )}

            <div className="space-y-2">
              <p className="text-xs font-medium text-muted-foreground">
                {t("endUser.payments.providerLabel")}
              </p>
              <div className="grid gap-2 sm:grid-cols-2">
                <button
                  type="button"
                  onClick={() => handleProviderChange("Razorpay")}
                  className={`rounded-lg border px-3 py-2.5 text-left text-xs transition-colors ${
                    provider === "Razorpay"
                      ? "border-primary bg-primary-soft font-medium text-foreground"
                      : "border-border bg-card text-muted-foreground hover:bg-surface"
                  }`}
                >
                  <div className="font-semibold text-foreground">
                    {t("endUser.payments.providerRazorpay")}
                  </div>
                  <p className="mt-0.5 text-[11px]">{t("endUser.payments.razorpayNote")}</p>
                </button>
                <button
                  type="button"
                  onClick={() => handleProviderChange("Mock")}
                  className={`rounded-lg border px-3 py-2.5 text-left text-xs transition-colors ${
                    provider === "Mock"
                      ? "border-primary bg-primary-soft font-medium text-foreground"
                      : "border-border bg-card text-muted-foreground hover:bg-surface"
                  }`}
                >
                  <div className="font-semibold text-foreground">
                    {t("endUser.payments.providerMock")}
                  </div>
                  <p className="mt-0.5 text-[11px]">{t("endUser.payments.mockNote")}</p>
                </button>
              </div>
            </div>

            <div className="space-y-2">
              <p className="text-xs font-medium text-muted-foreground">
                {t("endUser.payments.methodLabel")}
              </p>
              <div className="flex flex-wrap gap-2">
                {availableMethods.map((item) => (
                  <button
                    key={item.value}
                    type="button"
                    onClick={() => setMethod(item.value)}
                    className={`rounded-full border px-3 py-1.5 text-xs font-medium transition-colors ${
                      method === item.value
                        ? "border-primary bg-primary text-primary-foreground"
                        : "border-border bg-card text-muted-foreground hover:bg-surface"
                    }`}
                  >
                    {item.label}
                  </button>
                ))}
              </div>
            </div>

            {provider === "Mock" && (
              <div className="space-y-2">
                <p className="text-xs font-medium text-muted-foreground">
                  {t("endUser.payments.mockOutcomeLabel")}
                </p>
                <div className="flex flex-wrap gap-2">
                  {(
                    [
                      { value: "Success", label: t("endUser.payments.outcomeSuccess") },
                      { value: "Failure", label: t("endUser.payments.outcomeFailure") },
                      { value: "Cancelled", label: t("endUser.payments.outcomeCancelled") },
                    ] as const
                  ).map((item) => (
                    <button
                      key={item.value}
                      type="button"
                      onClick={() => setMockOutcome(item.value)}
                      className={`rounded-full border px-3 py-1.5 text-xs font-medium transition-colors ${
                        mockOutcome === item.value
                          ? "border-primary bg-primary-soft text-primary"
                          : "border-border bg-card text-muted-foreground hover:bg-surface"
                      }`}
                    >
                      {item.label}
                    </button>
                  ))}
                </div>
              </div>
            )}

            <div className="flex flex-wrap items-center justify-between gap-3 border-t border-border pt-4">
              <span className="inline-flex items-center gap-1.5 text-[11px] text-muted-foreground">
                <ShieldCheck className="size-3.5 text-primary" />
                {provider === "Razorpay"
                  ? t("endUser.payments.razorpayNote")
                  : t("endUser.payments.mockNote")}
              </span>
              <PermissionButton permission="payments.pay"
                type="button"
                disabled={isBusy}
                onClick={() => handleStartPayment(false)}
              >
                {t("endUser.payments.proceedToPay", {
                  amount: formatCurrency(bill.totalAmount, currency),
                })}
              </PermissionButton>
            </div>
          </div>
        )}
      </DialogContent>
    </Dialog>
  );
}
