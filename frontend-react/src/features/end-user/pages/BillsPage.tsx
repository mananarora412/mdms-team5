import { useCallback, useEffect, useState } from "react";
import { useTranslation } from "react-i18next";
import { useNavigate, useSearchParams } from "react-router-dom";
import { AlertCircle } from "lucide-react";
import { toast } from "sonner";
import {
  DataTable,
  EmptyState,
  PageHeader,
  StatusBadge,
  type Column,
} from "../../../shared/components";
import { Button } from "../../../shared/components/ui/button";
import {
  Select,
  SelectContent,
  SelectItem,
  SelectTrigger,
  SelectValue,
} from "../../../shared/components/ui/select";
import { formatLocalizedNumber } from "../../../shared/i18n/format";
import { RealtimeEventTypes, useRealtimeInvalidation } from "../../../shared/realtime";
import { isApiError, type SortDirection } from "../../../shared/types/api";
import { getBillsPaged } from "../services/endUserService";
import type { Bill, BillStatus } from "../types/endUser";
import { formatCurrency, formatDate, formatMonth } from "../utils";

const PAGE_SIZE = 6;
const VALID_STATUSES = new Set(["All", "Pending", "Paid", "Overdue"]);
const VALID_SORT_COLUMNS = new Set(["billingMonth", "totalAmount", "dueDate", "status"]);

export default function BillsPage() {
  const { t, i18n } = useTranslation();
  const navigate = useNavigate();
  const [searchParams, setSearchParams] = useSearchParams();

  const rawStatus = searchParams.get("status") ?? "All";
  const status = VALID_STATUSES.has(rawStatus) ? rawStatus : "All";
  const rawPage = Number(searchParams.get("page") ?? "1");
  const page = Number.isInteger(rawPage) && rawPage > 0 ? rawPage : 1;
  const rawSortBy = searchParams.get("sortBy") ?? "billingMonth";
  const sortBy = VALID_SORT_COLUMNS.has(rawSortBy) ? rawSortBy : "billingMonth";
  const rawSortDir = searchParams.get("sortDir");
  const sortDir: SortDirection = rawSortDir === "asc" || rawSortDir === "desc" ? rawSortDir : "desc";

  const [rows, setRows] = useState<Bill[]>([]);
  const [total, setTotal] = useState(0);
  const [errorMessage, setErrorMessage] = useState<string | null>(null);
  const queryKey = `${page}:${status}:${sortBy}:${sortDir}`;
  const [loadedQuery, setLoadedQuery] = useState<string | null>(null);
  const loading = loadedQuery !== queryKey;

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

  useEffect(() => {
    const cleanup = loadBills();
    return cleanup;
  }, [loadBills]);

  const refreshBillsSilently = useCallback(async () => {
    const result = await getBillsPaged({ page, pageSize: PAGE_SIZE, status, sortBy, sortDir });
    setErrorMessage(null);
    setRows(result.items);
    setTotal(result.totalCount);
  }, [page, status, sortBy, sortDir]);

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
              variant="outline"
              onClick={() => toast.info(t("endUser.bills.paymentFutureRelease"))}
            >
              {t("endUser.bills.pay")}
            </Button>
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
        actions={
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
        }
      />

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
    </div>
  );
}
