import { useCallback, useEffect, useState } from "react";
import { useTranslation } from "react-i18next";
import { useNavigate, useSearchParams } from "react-router-dom";
import { AlertCircle, Download, Receipt, Search } from "lucide-react";
import { toast } from "sonner";
import { useAuth } from "../../auth/context/useAuth";
import {
  DataTable,
  EmptyState,
  Input,
  PageHeader,
  StatusBadge,
  Tabs,
  TabsContent,
  TabsList,
  TabsTrigger,
  type Column,
} from "../../../shared/components";
import { Button } from "../../../shared/components/ui/button";
import { PermissionButton } from "../../../shared/components/PermissionButton";
import {
  Select,
  SelectContent,
  SelectItem,
  SelectTrigger,
  SelectValue,
} from "../../../shared/components/ui/select";
import { formatLocalizedDateTime, formatLocalizedNumber } from "../../../shared/i18n/format";
import { RealtimeEventTypes, useRealtimeInvalidation } from "../../../shared/realtime";
import { isApiError, type SortDirection } from "../../../shared/types/api";
import {
  PaymentCheckoutModal,
  type CheckoutBillSummary,
} from "../components/PaymentCheckoutModal";
import { PaymentReceiptModal, triggerFileDownload } from "../components/PaymentReceiptModal";
import {
  downloadPaymentReceiptPdf,
  getBillsPaged,
  getPaymentsPaged,
} from "../services/endUserService";
import type { Bill, BillStatus, PaymentTransaction } from "../types/endUser";
import { formatCurrency, formatDate, formatMonth } from "../utils";

const PAGE_SIZE = 6;
const HISTORY_PAGE_SIZE = 8;
const VALID_STATUSES = new Set(["All", "Pending", "Paid", "Overdue"]);
const VALID_SORT_COLUMNS = new Set(["billingMonth", "totalAmount", "dueDate", "status"]);
const VALID_HISTORY_STATUSES = new Set([
  "All",
  "Succeeded",
  "Created",
  "PendingVerification",
  "CapturedUnapplied",
  "Failed",
  "Cancelled",
  "Expired",
]);
const VALID_HISTORY_PROVIDERS = new Set(["All", "Razorpay", "Mock"]);
const VALID_HISTORY_SORT_COLUMNS = new Set([
  "createdAtUtc",
  "completedAtUtc",
  "amount",
  "status",
  "provider",
]);

function translatePaymentStatusLabel(
  status: string,
  t: (key: string) => string,
): string {
  switch (status) {
    case "Succeeded":
      return t("endUser.payments.statusSucceeded");
    case "Created":
      return t("endUser.payments.statusCreated");
    case "PendingVerification":
      return t("endUser.payments.statusPendingVerification");
    case "CapturedUnapplied":
      return t("endUser.payments.statusCapturedUnapplied");
    case "Failed":
      return t("endUser.payments.statusFailed");
    case "Cancelled":
      return t("endUser.payments.statusCancelled");
    case "Expired":
      return t("endUser.payments.statusExpired");
    default:
      return status;
  }
}

export default function BillsPage() {
  const { t, i18n } = useTranslation();
  const { user } = useAuth();
  const canViewPaymentHistory = user?.effectivePermissions?.["payments.history.view"] === true;
  const navigate = useNavigate();
  const [searchParams, setSearchParams] = useSearchParams();

  const activeTab = searchParams.get("tab") === "history" ? "history" : "bills";
  const rawStatus = searchParams.get("status") ?? "All";
  const status = VALID_STATUSES.has(rawStatus) ? rawStatus : "All";
  const rawPage = Number(searchParams.get("page") ?? "1");
  const page = Number.isInteger(rawPage) && rawPage > 0 ? rawPage : 1;
  const rawSortBy = searchParams.get("sortBy") ?? "billingMonth";
  const sortBy = VALID_SORT_COLUMNS.has(rawSortBy) ? rawSortBy : "billingMonth";
  const rawSortDir = searchParams.get("sortDir");
  const sortDir: SortDirection = rawSortDir === "asc" || rawSortDir === "desc" ? rawSortDir : "desc";

  const rawHistoryStatus = searchParams.get("historyStatus") ?? "All";
  const historyStatus = VALID_HISTORY_STATUSES.has(rawHistoryStatus) ? rawHistoryStatus : "All";
  const rawHistoryProvider = searchParams.get("historyProvider") ?? "All";
  const historyProvider = VALID_HISTORY_PROVIDERS.has(rawHistoryProvider) ? rawHistoryProvider : "All";
  const historySearch = searchParams.get("search") ?? "";
  const rawHistoryPage = Number(searchParams.get("historyPage") ?? "1");
  const historyPage = Number.isInteger(rawHistoryPage) && rawHistoryPage > 0 ? rawHistoryPage : 1;
  const rawHistorySortBy = searchParams.get("historySortBy") ?? "createdAtUtc";
  const historySortBy = VALID_HISTORY_SORT_COLUMNS.has(rawHistorySortBy)
    ? rawHistorySortBy
    : "createdAtUtc";
  const rawHistorySortDir = searchParams.get("historySortDir");
  const historySortDir: SortDirection =
    rawHistorySortDir === "asc" || rawHistorySortDir === "desc" ? rawHistorySortDir : "desc";

  const [rows, setRows] = useState<Bill[]>([]);
  const [total, setTotal] = useState(0);
  const [errorMessage, setErrorMessage] = useState<string | null>(null);
  const queryKey = `${page}:${status}:${sortBy}:${sortDir}`;
  const [loadedQuery, setLoadedQuery] = useState<string | null>(null);
  const loading = loadedQuery !== queryKey;

  const [historyRows, setHistoryRows] = useState<PaymentTransaction[]>([]);
  const [historyTotal, setHistoryTotal] = useState(0);
  const [historyErrorMessage, setHistoryErrorMessage] = useState<string | null>(null);
  const historyQueryKey = `${historyPage}:${historyStatus}:${historyProvider}:${historySearch}:${historySortBy}:${historySortDir}`;
  const [loadedHistoryQuery, setLoadedHistoryQuery] = useState<string | null>(null);
  const historyLoading = activeTab === "history" && loadedHistoryQuery !== historyQueryKey;
  const [searchInput, setSearchInput] = useState(historySearch);

  const [checkoutBill, setCheckoutBill] = useState<CheckoutBillSummary | null>(null);
  const [receiptTransactionId, setReceiptTransactionId] = useState<number | null>(null);
  const [downloadingReceiptId, setDownloadingReceiptId] = useState<number | null>(null);

  const updateParams = useCallback(
    (updates: Record<string, string | number | null>) => {
      const next = new URLSearchParams(searchParams);
      for (const [key, value] of Object.entries(updates)) {
        if (value === null || value === "" || value === "All") {
          next.delete(key);
        } else {
          next.set(key, String(value));
        }
      }
      setSearchParams(next, { replace: true });
    },
    [searchParams, setSearchParams],
  );

  useEffect(() => {
    if (activeTab !== "history" || !canViewPaymentHistory) return;
    const trimmed = searchInput.trim();
    if (trimmed === historySearch) return;
    const handle = window.setTimeout(() => {
      updateParams({ search: trimmed || null, historyPage: 1 });
    }, 300);
    return () => window.clearTimeout(handle);
  }, [activeTab, canViewPaymentHistory, historySearch, searchInput, updateParams]);

  const loadBills = useCallback(() => {
    let cancelled = false;
    getBillsPaged({ page, pageSize: PAGE_SIZE, status, sortBy, sortDir })
      .then((result) => {
        if (cancelled) return;
        setErrorMessage(null);
        setRows(result.items);
        setTotal(result.totalCount);
        setLoadedQuery(queryKey);
      })
      .catch((error: unknown) => {
        if (cancelled) return;
        const msg = isApiError(error) ? error.message : t("endUser.bills.loadError");
        setRows([]);
        setTotal(0);
        setErrorMessage(msg);
        setLoadedQuery(queryKey);
        toast.error(msg);
      });
    return () => {
      cancelled = true;
    };
  }, [page, status, sortBy, sortDir, queryKey, t]);

  const loadHistory = useCallback(() => {
    let cancelled = false;
    getPaymentsPaged({
      page: historyPage,
      pageSize: HISTORY_PAGE_SIZE,
      status: historyStatus,
      provider: historyProvider,
      search: historySearch,
      sortBy: historySortBy,
      sortDir: historySortDir,
    })
      .then((result) => {
        if (cancelled) return;
        setHistoryErrorMessage(null);
        setHistoryRows(result.items);
        setHistoryTotal(result.totalCount);
        setLoadedHistoryQuery(historyQueryKey);
      })
      .catch((error: unknown) => {
        if (cancelled) return;
        const msg = isApiError(error) ? error.message : t("endUser.payments.receiptLoadError");
        setHistoryRows([]);
        setHistoryTotal(0);
        setHistoryErrorMessage(msg);
        setLoadedHistoryQuery(historyQueryKey);
        toast.error(msg);
      });
    return () => {
      cancelled = true;
    };
  }, [
    historyPage,
    historyStatus,
    historyProvider,
    historySearch,
    historySortBy,
    historySortDir,
    historyQueryKey,
    t,
  ]);

  useEffect(() => {
    const cleanup = loadBills();
    return cleanup;
  }, [loadBills]);

  useEffect(() => {
    if (activeTab !== "history") return;
    if (!canViewPaymentHistory) return;
    const cleanup = loadHistory();
    return cleanup;
  }, [activeTab, canViewPaymentHistory, historyQueryKey, loadHistory]);

  const refreshBillsSilently = useCallback(async () => {
    const billsPromise = getBillsPaged({
      page,
      pageSize: PAGE_SIZE,
      status,
      sortBy,
      sortDir,
    }).then((result) => {
      setErrorMessage(null);
      setRows(result.items);
      setTotal(result.totalCount);
      setLoadedQuery(queryKey);
    });

    if (activeTab === "history" && canViewPaymentHistory) {
      await Promise.all([
        billsPromise,
        getPaymentsPaged({
          page: historyPage,
          pageSize: HISTORY_PAGE_SIZE,
          status: historyStatus,
          provider: historyProvider,
          search: historySearch,
          sortBy: historySortBy,
          sortDir: historySortDir,
        }).then((result) => {
          setHistoryErrorMessage(null);
          setHistoryRows(result.items);
          setHistoryTotal(result.totalCount);
          setLoadedHistoryQuery(historyQueryKey);
        }),
      ]);
    } else {
      await billsPromise;
    }
  }, [
    activeTab,
    page,
    status,
    sortBy,
    sortDir,
    queryKey,
    historyPage,
    historyStatus,
    historyProvider,
    historySearch,
    historySortBy,
    historySortDir,
    historyQueryKey,
    canViewPaymentHistory,
  ]);

  useRealtimeInvalidation({
    eventTypes: [
      RealtimeEventTypes.BillGenerated,
      RealtimeEventTypes.BillOverdue,
      RealtimeEventTypes.PaymentCompleted,
      RealtimeEventTypes.PaymentFailed,
    ],
    onInvalidate: refreshBillsSilently,
    debounceMs: 500,
    pollIntervalMs: 15_000,
  });

  const handleSortChange = (columnKey: string, direction: "asc" | "desc" | null) => {
    if (!direction) {
      updateParams({ sortBy: "billingMonth", sortDir: "desc", page: 1 });
      return;
    }
    updateParams({ sortBy: columnKey, sortDir: direction, page: 1 });
  };

  const handleHistorySortChange = (columnKey: string, direction: "asc" | "desc" | null) => {
    if (!direction) {
      updateParams({ historySortBy: "createdAtUtc", historySortDir: "desc", historyPage: 1 });
      return;
    }
    updateParams({ historySortBy: columnKey, historySortDir: direction, historyPage: 1 });
  };

  const handleDownloadReceiptPdf = async (paymentTransactionId: number) => {
    if (downloadingReceiptId !== null) return;
    setDownloadingReceiptId(paymentTransactionId);
    try {
      const file = await downloadPaymentReceiptPdf(paymentTransactionId);
      triggerFileDownload(file.blob, file.fileName);
      toast.success(
        t("endUser.payments.receiptDownloadSuccess", { fileName: file.fileName }),
      );
    } catch (error: unknown) {
      toast.error(
        isApiError(error) ? error.message : t("endUser.payments.receiptLoadError"),
      );
    } finally {
      setDownloadingReceiptId(null);
    }
  };

  const columns: Column<Bill>[] = [
    {
      key: "billingMonth",
      header: t("endUser.bills.billingMonth"),
      cell: (bill) => (
        <span className="font-medium text-foreground">{formatMonth(bill.billingMonth)}</span>
      ),
      sortable: true,
    },
    {
      key: "meterNumber",
      header: t("endUser.bills.meter"),
      cell: (bill) => (
        <span className="font-mono text-xs text-muted-foreground">
          {bill.meterNumber ?? "—"}
        </span>
      ),
      hideBelow: "md",
    },
    {
      key: "totalConsumptionKwh",
      header: t("endUser.bills.units"),
      cell: (bill) => (
        <span className="num">
          {formatLocalizedNumber(
            bill.totalConsumptionKwh,
            { minimumFractionDigits: 1, maximumFractionDigits: 1 },
            i18n.language,
          )}{" "}
          {t("meters.unitKwh")}
        </span>
      ),
      align: "right",
      hideBelow: "sm",
    },
    {
      key: "totalAmount",
      header: t("endUser.bills.amount"),
      cell: (bill) => {
        const currency = bill.currency ?? undefined;
        const lateFee = bill.lateFee ?? 0;
        return (
          <div className="text-right">
            <span className="num font-medium text-foreground">
              {formatCurrency(bill.totalAmount, currency)}
            </span>
            {lateFee > 0 && (
              <p className="num text-[11px] font-medium text-warning">
                {t("endUser.bills.lateFeeIncluded", {
                  fee: formatCurrency(lateFee, currency),
                })}
              </p>
            )}
          </div>
        );
      },
      align: "right",
      sortable: true,
    },
    {
      key: "dueDate",
      header: t("endUser.bills.dueDate"),
      cell: (bill) => <span className="num">{formatDate(bill.dueDate)}</span>,
      hideBelow: "sm",
      sortable: true,
    },
    {
      key: "status",
      header: t("common.status"),
      cell: (bill) => <StatusBadge status={bill.status} />,
      align: "center",
      sortable: true,
    },
    {
      key: "action",
      header: t("endUser.bills.action"),
      cell: (bill) => (
        <div
          className="flex justify-end gap-1"
          onClick={(event) => event.stopPropagation()}
        >
          <Button
            size="sm"
            variant="ghost"
            onClick={() => navigate(`/user/bills/${bill.billId}`)}
          >
            {t("common.view")}
          </Button>
          {bill.status !== "Paid" && (
            <Button
              size="sm"
              onClick={() =>
                setCheckoutBill({
                  billId: bill.billId,
                  billingMonth: bill.billingMonth,
                  totalAmount: bill.totalAmount,
                  lateFee: bill.lateFee ?? null,
                  currency: bill.currency,
                  dueDate: bill.dueDate,
                  status: bill.status,
                  meterNumber: bill.meterNumber,
                })
              }
            >
              {t("endUser.bills.pay")}
            </Button>
          )}
        </div>
      ),
      align: "right",
    },
  ];

  const historyColumns: Column<PaymentTransaction>[] = [
    {
      key: "createdAtUtc",
      header: t("endUser.payments.colTimestamp"),
      cell: (tx) => (
        <span className="num text-xs text-muted-foreground">
          {formatLocalizedDateTime(tx.completedAtUtc ?? tx.createdAtUtc, undefined, i18n.language)}
        </span>
      ),
      sortable: true,
    },
    {
      key: "billingMonth",
      header: t("endUser.payments.colBill"),
      cell: (tx) => (
        <div>
          <span className="font-medium text-foreground">{formatMonth(tx.billingMonth)}</span>
          <p className="font-mono text-[11px] text-muted-foreground">{tx.meterNumber}</p>
        </div>
      ),
    },
    {
      key: "provider",
      header: t("endUser.payments.colMethod"),
      cell: (tx) => (
        <div>
          <span className="text-xs font-medium text-foreground">
            {tx.paymentMethod ?? "—"}
          </span>
          <p className="text-[11px] text-muted-foreground">{tx.provider}</p>
        </div>
      ),
      hideBelow: "sm",
      sortable: true,
    },
    {
      key: "amount",
      header: t("endUser.bills.amount"),
      cell: (tx) => (
        <span className="num font-medium text-foreground">
          {formatCurrency(tx.amount, tx.currency)}
        </span>
      ),
      align: "right",
      sortable: true,
    },
    {
      key: "status",
      header: t("common.status"),
      cell: (tx) => (
        <StatusBadge status={tx.status}>
          {translatePaymentStatusLabel(tx.status, t)}
        </StatusBadge>
      ),
      align: "center",
      sortable: true,
    },
    {
      key: "reference",
      header: t("endUser.payments.colReference"),
      cell: (tx) => (
        <span className="font-mono text-xs text-muted-foreground">
          {tx.receiptNumber ?? tx.gatewayPaymentId ?? tx.gatewayOrderId ?? "—"}
        </span>
      ),
      hideBelow: "md",
    },
    {
      key: "action",
      header: t("endUser.bills.action"),
      cell: (tx) => (
        <div
          className="flex justify-end gap-1"
          onClick={(event) => event.stopPropagation()}
        >
          <Button
            size="sm"
            variant="ghost"
            onClick={() => navigate(`/user/bills/${tx.billId}`)}
          >
            {t("common.view")}
          </Button>
          {tx.status === "Succeeded" && (
            <>
              <PermissionButton permission="payments.receipt.download"
                size="sm"
                variant="outline"
                onClick={() => setReceiptTransactionId(tx.paymentTransactionId)}
              >
                <Receipt /> {t("endUser.payments.viewReceipt")}
              </PermissionButton>
              <PermissionButton permission="payments.receipt.download"
                size="sm"
                variant="ghost"
                disabled={downloadingReceiptId === tx.paymentTransactionId}
                onClick={() => void handleDownloadReceiptPdf(tx.paymentTransactionId)}
                aria-label={t("endUser.payments.downloadReceipt")}
              >
                <Download />
              </PermissionButton>
            </>
          )}
        </div>
      ),
      align: "right",
    },
  ];

  return (
    <div className="space-y-6">
      <PageHeader
        eyebrow={t("endUser.bills.eyebrow")}
        title={t("endUser.bills.title")}
        subtitle={t("endUser.bills.subtitle")}
      />

      <Tabs
        value={activeTab}
        onValueChange={(nextTab) => updateParams({ tab: nextTab === "history" ? "history" : null })}
      >
        <div className="flex flex-wrap items-center justify-between gap-3">
          <TabsList>
            <TabsTrigger value="bills">{t("endUser.payments.tabBills")}</TabsTrigger>
        <span title={canViewPaymentHistory ? undefined : t("common.permissionDenied")} tabIndex={canViewPaymentHistory ? undefined : 0}>
          <TabsTrigger value="history" disabled={user?.effectivePermissions?.["payments.history.view"] !== true}>{t("endUser.payments.tabHistory")}</TabsTrigger>
        </span>
          </TabsList>

          {activeTab === "bills" && (
            <div className="flex items-center gap-2">
              <label htmlFor="bill-status" className="text-[12.5px] font-medium text-muted-foreground">
                {t("common.status")}
              </label>
              <Select
                value={status}
                onValueChange={(value: string) =>
                  updateParams({ status: value as BillStatus | "All", page: 1 })
                }
              >
                <SelectTrigger id="bill-status" className="w-36 bg-card">
                  <SelectValue />
                </SelectTrigger>
                <SelectContent>
                  <SelectItem value="All">{t("endUser.bills.allBills")}</SelectItem>
                  <SelectItem value="Pending">{t("status.pending")}</SelectItem>
                  <SelectItem value="Paid">{t("status.paid")}</SelectItem>
                  <SelectItem value="Overdue">{t("status.overdue")}</SelectItem>
                </SelectContent>
              </Select>
            </div>
          )}
        </div>

        <TabsContent value="bills" className="space-y-4">
          {errorMessage ? (
            <div className="panel">
              <EmptyState
                icon={AlertCircle}
                title={t("endUser.bills.loadError")}
                description={errorMessage}
                action={
                  <Button type="button" variant="outline" size="sm" onClick={loadBills}>
                    {t("common.retry")}
                  </Button>
                }
              />
            </div>
          ) : (
            <DataTable<Bill>
              columns={columns}
              rows={rows}
              getRowKey={(bill) => String(bill.billId)}
              loading={loading}
              sortColumn={sortBy}
              sortDirection={sortDir}
              onSortChange={handleSortChange}
              currentPage={page}
              pageSize={PAGE_SIZE}
              totalRecords={total}
              onPageChange={(nextPage) => updateParams({ page: nextPage })}
              onRowClick={(bill) => navigate(`/user/bills/${bill.billId}`)}
              empty={
                <EmptyState
                  title={t("endUser.bills.emptyTitle")}
                  description={t("endUser.bills.emptyDesc")}
                />
              }
            />
          )}

          <p className="text-xs text-muted-foreground">
            <span className="font-semibold text-foreground">{t("endUser.bills.noteLabel")}</span>{" "}
            {t("endUser.bills.noteText")}
          </p>
        </TabsContent>

        <TabsContent value="history" className="space-y-4">
          { !canViewPaymentHistory ? <p role="status" className="rounded-lg border border-border p-4 text-sm text-muted-foreground">{t("common.permissionDenied")}</p> : <>
          <div className="panel flex flex-wrap items-center justify-between gap-3 p-4">
            <div className="relative min-w-[220px] flex-1">
              <Search
                aria-hidden="true"
                className="pointer-events-none absolute left-3 top-1/2 size-4 -translate-y-1/2 text-muted-foreground"
              />
              <Input
                value={searchInput}
                onChange={(event) => setSearchInput(event.target.value)}
                placeholder={t("endUser.payments.searchPlaceholder")}
                className="pl-9"
              />
            </div>

            <div className="flex flex-wrap items-center gap-3">
              <div className="flex items-center gap-2">
                <label
                  htmlFor="payment-history-status"
                  className="text-[12.5px] font-medium text-muted-foreground"
                >
                  {t("common.status")}
                </label>
                <Select
                  value={historyStatus}
                  onValueChange={(value: string) =>
                    updateParams({ historyStatus: value, historyPage: 1 })
                  }
                >
                  <SelectTrigger id="payment-history-status" className="w-44 bg-card">
                    <SelectValue />
                  </SelectTrigger>
                  <SelectContent>
                    <SelectItem value="All">{t("endUser.payments.allStatuses")}</SelectItem>
                    <SelectItem value="Succeeded">{t("endUser.payments.statusSucceeded")}</SelectItem>
                    <SelectItem value="Created">{t("endUser.payments.statusCreated")}</SelectItem>
                    <SelectItem value="PendingVerification">
                      {t("endUser.payments.statusPendingVerification")}
                    </SelectItem>
                    <SelectItem value="CapturedUnapplied">
                      {t("endUser.payments.statusCapturedUnapplied")}
                    </SelectItem>
                    <SelectItem value="Failed">{t("endUser.payments.statusFailed")}</SelectItem>
                    <SelectItem value="Cancelled">{t("endUser.payments.statusCancelled")}</SelectItem>
                    <SelectItem value="Expired">{t("endUser.payments.statusExpired")}</SelectItem>
                  </SelectContent>
                </Select>
              </div>

              <div className="flex items-center gap-2">
                <label
                  htmlFor="payment-history-provider"
                  className="text-[12.5px] font-medium text-muted-foreground"
                >
                  {t("endUser.payments.providerFilterLabel")}
                </label>
                <Select
                  value={historyProvider}
                  onValueChange={(value: string) =>
                    updateParams({ historyProvider: value, historyPage: 1 })
                  }
                >
                  <SelectTrigger id="payment-history-provider" className="w-36 bg-card">
                    <SelectValue />
                  </SelectTrigger>
                  <SelectContent>
                    <SelectItem value="All">{t("endUser.payments.allProviders")}</SelectItem>
                    <SelectItem value="Razorpay">Razorpay</SelectItem>
                    <SelectItem value="Mock">Mock</SelectItem>
                  </SelectContent>
                </Select>
              </div>
            </div>
          </div>

          {historyErrorMessage ? (
            <div className="panel">
              <EmptyState
                icon={AlertCircle}
                title={t("endUser.payments.receiptLoadError")}
                description={historyErrorMessage}
                action={
                  <Button type="button" variant="outline" size="sm" onClick={loadHistory}>
                    {t("common.retry")}
                  </Button>
                }
              />
            </div>
          ) : (
            <DataTable<PaymentTransaction>
              columns={historyColumns}
              rows={historyRows}
              getRowKey={(tx) => String(tx.paymentTransactionId)}
              loading={historyLoading}
              sortColumn={historySortBy}
              sortDirection={historySortDir}
              onSortChange={handleHistorySortChange}
              currentPage={historyPage}
              pageSize={HISTORY_PAGE_SIZE}
              totalRecords={historyTotal}
              onPageChange={(nextPage) => updateParams({ historyPage: nextPage })}
              onRowClick={(tx) =>
                tx.status === "Succeeded"
                  ? setReceiptTransactionId(tx.paymentTransactionId)
                  : navigate(`/user/bills/${tx.billId}`)
              }
              empty={
                <EmptyState
                  title={t("endUser.payments.noHistoryTitle")}
                  description={t("endUser.payments.noHistoryDesc")}
                />
              }
            />
          )}
          </>}
        </TabsContent>
      </Tabs>

      <PaymentCheckoutModal
        bill={checkoutBill}
        open={checkoutBill !== null}
        onOpenChange={(nextOpen) => {
          if (!nextOpen) {
            setCheckoutBill(null);
          }
        }}
        customerName={user?.fullName}
        customerEmail={user?.email}
        onSettled={() => void refreshBillsSilently()}
        onViewReceipt={(transactionId) => {
          setCheckoutBill(null);
          setReceiptTransactionId(transactionId);
        }}
      />

      <PaymentReceiptModal
        transactionId={receiptTransactionId}
        open={receiptTransactionId !== null}
        onOpenChange={(nextOpen) => {
          if (!nextOpen) {
            setReceiptTransactionId(null);
          }
        }}
      />
    </div>
  );
}
