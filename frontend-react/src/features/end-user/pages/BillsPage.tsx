import { useCallback, useEffect, useState } from "react";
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
import { isApiError, type SortDirection } from "../../../shared/types/api";
import { getBillsPaged } from "../services/endUserService";
import type { Bill, BillStatus } from "../types/endUser";
import { formatCurrency, formatDate, formatMonth } from "../utils";

const PAGE_SIZE = 6;
const VALID_STATUSES = new Set(["All", "Pending", "Paid", "Overdue"]);
const VALID_SORT_COLUMNS = new Set(["billingMonth", "totalAmount", "dueDate", "status"]);

export default function BillsPage() {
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
        const msg = isApiError(error) ? error.message : "Could not load bills.";
        setRows([]);
        setTotal(0);
        setErrorMessage(msg);
        setLoadedQuery(queryKey);
        toast.error(msg);
      });
    return () => {
      cancelled = true;
    };
  }, [page, status, sortBy, sortDir, queryKey]);

  useEffect(() => {
    const cleanup = loadBills();
    return cleanup;
  }, [loadBills]);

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
      header: "Billing month",
      cell: (bill) => (
        <span className="font-medium text-foreground">{formatMonth(bill.billingMonth)}</span>
      ),
      sortable: true,
    },
    {
      key: "totalConsumptionKwh",
      header: "Units",
      cell: (bill) => <span className="num">{bill.totalConsumptionKwh.toFixed(1)} kWh</span>,
      align: "right",
      hideBelow: "sm",
    },
    {
      key: "totalAmount",
      header: "Amount",
      cell: (bill) => (
        <span className="num font-medium text-foreground">
          {formatCurrency(bill.totalAmount)}
        </span>
      ),
      align: "right",
      sortable: true,
    },
    {
      key: "dueDate",
      header: "Due date",
      cell: (bill) => <span className="num">{formatDate(bill.dueDate)}</span>,
      hideBelow: "sm",
      sortable: true,
    },
    {
      key: "status",
      header: "Status",
      cell: (bill) => <StatusBadge status={bill.status} />,
      align: "center",
      sortable: true,
    },
    {
      key: "action",
      header: "Action",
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
            View
          </Button>
          {bill.status !== "Paid" && (
            <Button
              size="sm"
              variant="outline"
              onClick={() =>
                toast.info("Online payment processing is scheduled for a future release.")
              }
            >
              Pay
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
        eyebrow="Account"
        title="My bills"
        subtitle="Your monthly electricity statements and payment history."
        actions={
          <div className="flex items-center gap-2">
            <label htmlFor="bill-status" className="text-[12.5px] font-medium text-muted-foreground">
              Status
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
                <SelectItem value="All">All bills</SelectItem>
                <SelectItem value="Pending">Pending</SelectItem>
                <SelectItem value="Paid">Paid</SelectItem>
                <SelectItem value="Overdue">Overdue</SelectItem>
              </SelectContent>
            </Select>
          </div>
        }
      />

      {errorMessage ? (
        <div className="panel">
          <EmptyState
            icon={AlertCircle}
            title="Could not load bills"
            description={errorMessage}
            action={
              <Button type="button" variant="outline" size="sm" onClick={loadBills}>
                Retry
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
              title="No bills found"
              description="No bills match the selected status filter."
            />
          }
        />
      )}

      <p className="text-xs text-muted-foreground">
        <span className="font-semibold text-foreground">Note:</span> Bills are generated on the 1st of every month.
      </p>
    </div>
  );
}
