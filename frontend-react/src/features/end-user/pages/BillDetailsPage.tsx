import { useCallback, useEffect, useState } from "react";
import { useTranslation } from "react-i18next";
import { Link, useParams } from "react-router-dom";
import { AlertCircle, ArrowLeft, Download, Loader2, Printer } from "lucide-react";
import { toast } from "sonner";
import {
  Button,
  DataTable,
  EmptyState,
  PageHeader,
  StatusBadge,
  type Column,
} from "../../../shared/components";
import { formatLocalizedNumber } from "../../../shared/i18n/format";
import { RealtimeEventTypes, useRealtimeInvalidation } from "../../../shared/realtime";
import { isApiError } from "../../../shared/types/api";
import { downloadBillPdf, getBillDetails } from "../services/endUserService";
import type { BillDay, BillDetail } from "../types/endUser";
import { formatCurrency, formatDate, formatMonth } from "../utils";

export default function BillDetailsPage() {
  const { t, i18n } = useTranslation();
  const { billId = "" } = useParams();
  const parsedBillId = Number(billId);
  const isValidBillId = Number.isInteger(parsedBillId) && parsedBillId > 0;

  const [bill, setBill] = useState<BillDetail | null>(null);
  const [loadedBillId, setLoadedBillId] = useState<string | null>(null);
  const [errorState, setErrorState] = useState<{
    status: number | null;
    message: string;
  } | null>(null);
  const [downloadingPdf, setDownloadingPdf] = useState(false);

  const loading = isValidBillId && loadedBillId !== billId;

  const effectiveErrorState = !isValidBillId
    ? { status: 404, message: t("endUser.billDetails.notFoundMessage") }
    : errorState;

  useEffect(() => {
    if (!isValidBillId) {
      return;
    }

    let cancelled = false;

    getBillDetails(parsedBillId)
      .then((detail) => {
        if (cancelled) return;
        setErrorState(null);
        setBill(detail);
      })
      .catch((error: unknown) => {
        if (cancelled) return;
        setBill(null);
        if (isApiError(error)) {
          setErrorState({ status: error.status, message: error.message });
        } else {
          setErrorState({ status: null, message: t("endUser.billDetails.loadError") });
        }
      })
      .finally(() => {
        if (!cancelled) setLoadedBillId(billId);
      });

    return () => {
      cancelled = true;
    };
  }, [billId, isValidBillId, parsedBillId]);

  const refreshBillDetailSilently = useCallback(async () => {
    if (!isValidBillId) return;
    const detail = await getBillDetails(parsedBillId);
    setErrorState(null);
    setBill(detail);
  }, [isValidBillId, parsedBillId]);

  useRealtimeInvalidation({
    eventTypes: [
      RealtimeEventTypes.BillGenerated,
      RealtimeEventTypes.BillOverdue,
      RealtimeEventTypes.PaymentCompleted,
      RealtimeEventTypes.PaymentFailed,
    ],
    onInvalidate: refreshBillDetailSilently,
    enabled: isValidBillId && !errorState,
    debounceMs: 500,
    pollIntervalMs: 15_000,
  });

  const handleDownloadPdf = async () => {
    if (!bill || downloadingPdf) return;
    setDownloadingPdf(true);
    let objectUrl: string | null = null;
    try {
      const file = await downloadBillPdf(bill.billId);
      objectUrl = URL.createObjectURL(file.blob);
      const anchor = document.createElement("a");
      anchor.href = objectUrl;
      anchor.download = file.fileName;
      anchor.rel = "noopener";
      document.body.appendChild(anchor);
      anchor.click();
      anchor.remove();
      toast.success(t("endUser.billDetails.downloaded", { fileName: file.fileName }));
    } catch (error: unknown) {
      const message = isApiError(error)
        ? error.message
        : t("endUser.billDetails.downloadError");
      toast.error(message);
    } finally {
      if (objectUrl) {
        setTimeout(() => URL.revokeObjectURL(objectUrl!), 1000);
      }
      setDownloadingPdf(false);
    }
  };

  const columns: Column<BillDay>[] = [
    {
      key: "readingDate",
      header: t("endUser.billDetails.date"),
      cell: (row) => <span className="num">{formatDate(row.readingDate)}</span>,
      sortable: true,
      sortValue: (row) => row.readingDate,
    },
    {
      key: "meterReading",
      header: t("endUser.billDetails.reading"),
      cell: (row) => (
        <span className="num">
          {formatLocalizedNumber(row.meterReading, { minimumFractionDigits: 2, maximumFractionDigits: 2 }, i18n.language)}{" "}
          {t("meters.unitKwh")}
        </span>
      ),
      align: "right",
    },
    {
      key: "consumption",
      header: t("endUser.billDetails.consumption"),
      cell: (row) => (
        <span className="num">
          {formatLocalizedNumber(row.consumption, { minimumFractionDigits: 2, maximumFractionDigits: 2 }, i18n.language)}{" "}
          {t("meters.unitKwh")}
        </span>
      ),
      align: "right",
    },
    {
      key: "cost",
      header: t("endUser.billDetails.cost"),
      cell: (row) => <span className="num">{formatCurrency(row.cost, bill?.currency ?? undefined)}</span>,
      align: "right",
    },
  ];

  const currency = bill?.currency ?? undefined;
  const dailyCostSum = bill ? bill.billDays.reduce((sum, day) => sum + day.cost, 0) : 0;
  const dailyConsumptionSum = bill ? bill.billDays.reduce((sum, day) => sum + day.consumption, 0) : 0;
  const hasChargeBreakdown = Boolean(
    bill &&
      (bill.energyCharge != null ||
        bill.fixedCharge != null ||
        bill.taxAmount != null ||
        bill.lateFee != null),
  );
  const meterDisplay = bill
    ? bill.meterNumber || (bill.meterNumbers.length > 0 ? bill.meterNumbers.join(", ") : "—")
    : "—";
  const periodDisplay = bill
    ? bill.billingPeriodStart && bill.billingPeriodEnd
      ? `${formatDate(bill.billingPeriodStart)} – ${formatDate(bill.billingPeriodEnd)}`
      : formatMonth(bill.billingMonth)
    : "—";

  if (!loading && effectiveErrorState) {
    const isNotFound = effectiveErrorState.status === 404;
    const isForbidden = effectiveErrorState.status === 403;
    return (
      <div className="space-y-4">
        <Link
          to="/user/bills"
          className="inline-flex items-center gap-1.5 text-xs text-muted-foreground hover:text-foreground"
        >
          <ArrowLeft className="size-3.5" />
          {t("endUser.bills.allBills")}
        </Link>
        {isNotFound ? (
          <EmptyState
            title={t("endUser.billDetails.notFoundTitle")}
            description={t("endUser.billDetails.notFoundDesc")}
            action={
              <Button asChild variant="outline" size="sm">
                <Link to="/user/bills">{t("endUser.billDetails.returnToBills")}</Link>
              </Button>
            }
          />
        ) : (
          <div className="panel">
            <EmptyState
              icon={AlertCircle}
              title={isForbidden ? t("utility.accessDeniedTitle") : t("endUser.billDetails.loadErrorTitle")}
              description={effectiveErrorState.message}
              action={
                <Button asChild variant="outline" size="sm">
                  <Link to="/user/bills">{t("endUser.billDetails.returnToBills")}</Link>
                </Button>
              }
            />
          </div>
        )}
      </div>
    );
  }

  return (
    <div className="space-y-5">
      {bill && (
        <header className="hidden border-b border-border pb-4 print:block">
          <p className="text-xs font-medium uppercase tracking-wider text-muted-foreground">
            {t("endUser.billDetails.printHeader")}
          </p>
          <h1 className="mt-1 text-xl font-semibold text-foreground">
            {t("endUser.billDetails.printTitle", { month: formatMonth(bill.billingMonth) })}
          </h1>
          <p className="mt-1 text-xs text-muted-foreground">
            {t("endUser.billDetails.printBillMeta", {
              billId: bill.billId,
              name: bill.customerName,
              email: bill.customerEmail,
            })}
            {bill.zoneName ? ` · ${t("endUser.billDetails.zoneLabel", { zone: bill.zoneName })}` : ""}
          </p>
          {bill.meterNumbers.length > 0 && (
            <p className="mt-1 text-xs text-muted-foreground">
              {t("endUser.billDetails.metersInline", { meters: bill.meterNumbers.join(", ") })}
            </p>
          )}
        </header>
      )}

      <PageHeader
        className="print:hidden"
        title={t("endUser.billDetails.title")}
        subtitle={
          bill
            ? t("endUser.billDetails.statementSubtitle", { month: formatMonth(bill.billingMonth) })
            : t("endUser.billDetails.defaultSubtitle")
        }
        actions={
          <div className="flex flex-wrap items-center gap-2 print:hidden">
            <Button
              variant="outline"
              onClick={() => window.print()}
              disabled={loading || !bill}
            >
              <Printer /> {t("common.print")}
            </Button>
            <Button
              variant="outline"
              onClick={handleDownloadPdf}
              disabled={loading || !bill || downloadingPdf}
            >
              {downloadingPdf ? (
                <Loader2 className="animate-spin" />
              ) : (
                <Download />
              )}
              {downloadingPdf ? t("endUser.billDetails.downloading") : t("common.downloadPdf")}
            </Button>
            {bill && bill.status !== "Paid" && (
              <Button
                disabled
                title={t("endUser.bills.paymentFutureRelease")}
              >
                {t("endUser.billDetails.payNow")}
              </Button>
            )}
          </div>
        }
      />

      <Link
        to="/user/bills"
        className="inline-flex items-center gap-1.5 text-xs text-muted-foreground hover:text-foreground print:hidden"
      >
        <ArrowLeft className="size-3.5" />
        {t("endUser.bills.allBills")}
      </Link>

      {loading ? (
        <div className="panel p-8 text-sm text-muted-foreground">{t("endUser.billDetails.loadingBill")}</div>
      ) : (
        bill && (
          <>
            <section className="panel grid gap-5 p-5 sm:grid-cols-2 lg:grid-cols-4">
              <Summary label={t("endUser.bills.billingMonth")} value={formatMonth(bill.billingMonth)} />
              <Summary label={t("endUser.billDetails.totalAmount")} value={formatCurrency(bill.totalAmount, currency)} emphasis />
              <Summary label={t("endUser.bills.dueDate")} value={formatDate(bill.dueDate)} />
              <div>
                <p className="eyebrow mb-2">{t("common.status")}</p>
                <StatusBadge status={bill.status} size="md" />
              </div>
              <Summary
                label={t("endUser.billDetails.billingPeriod")}
                value={periodDisplay}
              />
              <Summary
                label={t("endUser.billDetails.totalConsumption")}
                value={`${formatLocalizedNumber(bill.totalConsumptionKwh, { minimumFractionDigits: 2, maximumFractionDigits: 2 }, i18n.language)} ${t("meters.unitKwh")}`}
              />
              <Summary
                label={t("endUser.billDetails.meters")}
                value={meterDisplay}
              />
              <Summary
                label={t("endUser.billDetails.tariffMode")}
                value={bill.tariffMode ?? "—"}
              />
              <Summary
                label={t("endUser.billDetails.paidOn")}
                value={bill.paidOn ? formatDate(bill.paidOn) : "—"}
              />
              <Summary label={t("common.zone")} value={bill.zoneName ?? "—"} />
            </section>

            {hasChargeBreakdown && (
              <section className="panel p-5" aria-label={t("endUser.billDetails.chargeBreakdownTitle")}>
                <div className="mb-4 flex flex-wrap items-center justify-between gap-2">
                  <h2 className="text-sm font-semibold text-foreground">
                    {t("endUser.billDetails.chargeBreakdownTitle")}
                  </h2>
                  <p className="text-xs text-muted-foreground">
                    {t("endUser.billDetails.reconciledNote")}
                  </p>
                </div>
                <div className="grid gap-4 sm:grid-cols-2 lg:grid-cols-5">
                  <Summary
                    label={t("endUser.billDetails.energyCharge")}
                    value={bill.energyCharge != null ? formatCurrency(bill.energyCharge, currency) : "—"}
                  />
                  <Summary
                    label={t("endUser.billDetails.fixedCharge")}
                    value={bill.fixedCharge != null ? formatCurrency(bill.fixedCharge, currency) : "—"}
                  />
                  <Summary
                    label={t("endUser.billDetails.taxAmount")}
                    value={bill.taxAmount != null ? formatCurrency(bill.taxAmount, currency) : "—"}
                  />
                  <div>
                    <p className="eyebrow mb-2">{t("endUser.billDetails.lateFee")}</p>
                    <p
                      className={`num text-sm font-medium ${
                        (bill.lateFee ?? 0) > 0 ? "text-warning" : "text-foreground"
                      }`}
                    >
                      {bill.lateFee != null ? formatCurrency(bill.lateFee, currency) : "—"}
                    </p>
                  </div>
                  <Summary
                    label={t("endUser.billDetails.totalAmount")}
                    value={formatCurrency(bill.totalAmount, currency)}
                    emphasis
                  />
                </div>
              </section>
            )}

            <section className="space-y-2">
              <h2 className="text-sm font-semibold text-foreground">
                {t("endUser.billDetails.dailyConsumptionTitle")}
              </h2>
              <DataTable<BillDay>
                columns={columns}
                rows={bill.billDays}
                getRowKey={(row) => String(row.billDayId)}
                loading={false}
                showPagination={false}
                empty={
                  <div className="py-5">{t("endUser.billDetails.noDailyReadings")}</div>
                }
                footer={
                  <div className="space-y-1.5 px-5 py-3 text-sm">
                    <div className="flex flex-wrap items-center justify-between gap-2 text-xs text-muted-foreground">
                      <span>
                        {t("endUser.billDetails.dailySubtotalLabel")} (
                        {formatLocalizedNumber(dailyConsumptionSum, { minimumFractionDigits: 2, maximumFractionDigits: 2 }, i18n.language)}{" "}
                        {t("meters.unitKwh")})
                      </span>
                      <span className="num">{formatCurrency(dailyCostSum, currency)}</span>
                    </div>
                    <div className="flex flex-wrap items-center justify-between gap-2 font-medium">
                      <span>{t("endUser.billDetails.totalForMonth", { month: formatMonth(bill.billingMonth) })}</span>
                      <span className="num">{formatCurrency(bill.totalAmount, currency)}</span>
                    </div>
                  </div>
                }
              />
            </section>
          </>
        )
      )}
    </div>
  );
}

function Summary({
  label,
  value,
  emphasis = false,
}: {
  label: string;
  value: string;
  emphasis?: boolean;
}) {
  return (
    <div>
      <p className="eyebrow mb-2">{label}</p>
      <p
        className={
          emphasis
            ? "num text-xl font-semibold text-foreground"
            : "text-sm font-medium text-foreground"
        }
      >
        {value}
      </p>
    </div>
  );
}
