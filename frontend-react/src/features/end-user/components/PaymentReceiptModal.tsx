import { useEffect, useState } from "react";
import { useTranslation } from "react-i18next";
import { AlertCircle, CheckCircle2, Download, Loader2, Printer } from "lucide-react";
import { toast } from "sonner";
import {
  Button,
  Dialog,
  DialogContent,
  DialogDescription,
  DialogHeader,
  DialogTitle,
  EmptyState,
  Skeleton,
} from "../../../shared/components";
import { PermissionButton } from "../../../shared/components/PermissionButton";
import { formatLocalizedDateTime } from "../../../shared/i18n/format";
import { isApiError } from "../../../shared/types/api";
import {
  downloadPaymentReceiptPdf,
  getPaymentReceiptMetadata,
} from "../services/endUserService";
import type { PaymentReceiptMetadata } from "../types/endUser";
import { formatCurrency, formatMonth } from "../utils";

export interface PaymentReceiptModalProps {
  transactionId: number | null;
  open: boolean;
  onOpenChange: (open: boolean) => void;
}

export function triggerFileDownload(blob: Blob, fileName: string): void {
  const objectUrl = URL.createObjectURL(blob);
  const anchor = document.createElement("a");
  anchor.href = objectUrl;
  anchor.download = fileName;
  anchor.rel = "noopener";
  document.body.appendChild(anchor);
  anchor.click();
  anchor.remove();
  window.setTimeout(() => URL.revokeObjectURL(objectUrl), 1000);
}

export function PaymentReceiptModal({
  transactionId,
  open,
  onOpenChange,
}: PaymentReceiptModalProps) {
  const { t, i18n } = useTranslation();
  const [receipt, setReceipt] = useState<PaymentReceiptMetadata | null>(null);
  const [loadedTransactionId, setLoadedTransactionId] = useState<number | null>(null);
  const [errorMessage, setErrorMessage] = useState<string | null>(null);
  const [downloading, setDownloading] = useState(false);
  const loading = open && transactionId !== null && loadedTransactionId !== transactionId;

  useEffect(() => {
    if (!open || !transactionId) {
      return;
    }

    let cancelled = false;

    getPaymentReceiptMetadata(transactionId)
      .then((data) => {
        if (!cancelled) {
          setErrorMessage(null);
          setReceipt(data);
        }
      })
      .catch((error: unknown) => {
        if (!cancelled) {
          setReceipt(null);
          setErrorMessage(
            isApiError(error) ? error.message : t("endUser.payments.receiptLoadError"),
          );
        }
      })
      .finally(() => {
        if (!cancelled) {
          setLoadedTransactionId(transactionId);
        }
      });

    return () => {
      cancelled = true;
    };
  }, [open, transactionId, t]);

  const handleDownloadPdf = async () => {
    if (!transactionId || downloading) return;
    setDownloading(true);
    try {
      const file = await downloadPaymentReceiptPdf(transactionId);
      triggerFileDownload(file.blob, file.fileName);
      toast.success(
        t("endUser.payments.receiptDownloadSuccess", { fileName: file.fileName }),
      );
    } catch (error: unknown) {
      toast.error(
        isApiError(error) ? error.message : t("endUser.payments.receiptLoadError"),
      );
    } finally {
      setDownloading(false);
    }
  };

  return (
    <Dialog open={open} onOpenChange={onOpenChange}>
      <DialogContent className="max-w-lg">
        <DialogHeader>
          <DialogTitle>{t("endUser.payments.receiptTitle")}</DialogTitle>
          <DialogDescription>
            {receipt
              ? `${receipt.receiptNumber} · Bill #${receipt.billId}`
              : t("endUser.payments.historySubtitle")}
          </DialogDescription>
        </DialogHeader>

        {loading ? (
          <div className="space-y-3 py-2" role="status" aria-label={t("endUser.payments.receiptLoading")}>
            <Skeleton className="h-12 w-full rounded-lg" />
            <Skeleton className="h-24 w-full rounded-lg" />
          </div>
        ) : errorMessage ? (
          <EmptyState
            icon={AlertCircle}
            title={t("endUser.payments.receiptLoadError")}
            description={errorMessage}
          />
        ) : (
          receipt && (
            <div className="space-y-4">
              <div className="flex items-center gap-2.5 rounded-lg border border-success/30 bg-success-soft px-3.5 py-2.5 text-sm text-success">
                <CheckCircle2 className="size-4 shrink-0" />
                <div>
                  <span className="font-medium">{receipt.receiptNumber}</span>
                  <span className="ml-2 text-xs">
                    ({t("endUser.payments.statusSucceeded")})
                  </span>
                </div>
              </div>

              <dl className="grid gap-3 rounded-xl border border-border bg-surface p-4 text-sm sm:grid-cols-2">
                <div>
                  <dt className="eyebrow">{t("endUser.payments.receiptNumber")}</dt>
                  <dd className="num mt-0.5 font-medium text-foreground">
                    {receipt.receiptNumber}
                  </dd>
                </div>
                <div>
                  <dt className="eyebrow">{t("endUser.billDetails.totalAmount")}</dt>
                  <dd className="num mt-0.5 text-base font-semibold text-foreground">
                    {formatCurrency(receipt.amount, receipt.currency)}
                  </dd>
                </div>
                <div>
                  <dt className="eyebrow">{t("common.fullName")}</dt>
                  <dd className="mt-0.5 font-medium text-foreground">{receipt.customerName}</dd>
                </div>
                <div>
                  <dt className="eyebrow">{t("endUser.bills.meter")}</dt>
                  <dd className="mt-0.5 font-mono text-xs text-foreground">
                    {receipt.meterNumber}
                  </dd>
                </div>
                <div>
                  <dt className="eyebrow">{t("endUser.bills.billingMonth")}</dt>
                  <dd className="mt-0.5 font-medium text-foreground">
                    {formatMonth(receipt.billingMonth)}
                  </dd>
                </div>
                <div>
                  <dt className="eyebrow">{t("endUser.payments.colMethod")}</dt>
                  <dd className="mt-0.5 font-medium text-foreground">
                    {[receipt.paymentMethod, receipt.provider].filter(Boolean).join(" · ")}
                  </dd>
                </div>
                <div>
                  <dt className="eyebrow">{t("endUser.payments.gatewayRef")}</dt>
                  <dd className="mt-0.5 font-mono text-xs text-muted-foreground">
                    {receipt.gatewayPaymentId ?? "—"}
                  </dd>
                </div>
                <div>
                  <dt className="eyebrow">{t("endUser.payments.paidAt")}</dt>
                  <dd className="num mt-0.5 text-xs text-foreground">
                    {formatLocalizedDateTime(receipt.completedAtUtc, undefined, i18n.language)}
                  </dd>
                </div>
              </dl>

              <div className="flex flex-wrap justify-end gap-2 print:hidden">
                <Button type="button" variant="outline" size="sm" onClick={() => window.print()}>
                  <Printer className="size-3.5" />
                  {t("common.print")}
                </Button>
            <PermissionButton permission="payments.receipt.download"
                  type="button"
                  size="sm"
                  onClick={handleDownloadPdf}
                  disabled={downloading}
                >
                  {downloading ? (
                    <Loader2 className="size-3.5 animate-spin" />
                  ) : (
                    <Download className="size-3.5" />
                  )}
                  {t("endUser.payments.downloadReceipt")}
            </PermissionButton>
              </div>
            </div>
          )
        )}
      </DialogContent>
    </Dialog>
  );
}
