import { useEffect, useState } from "react";
import { useNavigate } from "react-router-dom";
import { toast } from "sonner";
import { DataTable, EmptyState, PageHeader, StatusBadge, type Column } from "../../../shared/components";
import { Select, SelectContent, SelectItem, SelectTrigger, SelectValue } from "../../../shared/components/ui/select";
import { Button } from "../../../shared/components/ui/button";
import { getBills } from "../services/endUserService";
import type { Bill, BillStatus } from "../types/endUser";
import { formatCurrency, formatDate, formatMonth } from "../utils";

const PAGE_SIZE = 4;

export default function BillsPage() {
  const navigate = useNavigate();
  const [rows, setRows] = useState<Bill[]>([]);
  const [status, setStatus] = useState("All");
  const [page, setPage] = useState(1);
  const [total, setTotal] = useState(0);
  const queryKey = `${page}:${status}`;
  const [loadedQuery, setLoadedQuery] = useState<string | null>(null);
  const loading = loadedQuery !== queryKey;

  useEffect(() => {
    getBills({ page, perPage: PAGE_SIZE, status })
      .then(({ bills, total: count }) => { setRows(bills); setTotal(count); setLoadedQuery(queryKey); })
      .catch(() => { setRows([]); setTotal(0); setLoadedQuery(queryKey); toast.error("Could not load bills. Check that JSON Server is running."); });
  }, [page, status, queryKey]);

  const columns: Column<Bill>[] = [
    { key: "billingMonth", header: "Billing month", cell: (bill) => <span className="font-medium text-foreground">{formatMonth(bill.billingMonth)}</span>, sortable: true, sortValue: (bill) => bill.billingMonth },
    { key: "totalConsumption", header: "Units", cell: (bill) => <span className="num">{bill.totalConsumption.toFixed(0)} kWh</span>, align: "right", hideBelow: "sm", sortable: true, sortValue: (bill) => bill.totalConsumption },
    { key: "totalAmount", header: "Amount", cell: (bill) => <span className="num font-medium text-foreground">{formatCurrency(bill.totalAmount)}</span>, align: "right", sortable: true, sortValue: (bill) => bill.totalAmount },
    { key: "dueDate", header: "Due date", cell: (bill) => <span className="num">{formatDate(bill.dueDate)}</span>, hideBelow: "sm", sortable: true, sortValue: (bill) => bill.dueDate },
    { key: "status", header: "Status", cell: (bill) => <StatusBadge status={bill.status} />, align: "center", sortable: true, sortValue: (bill) => bill.status },
    { key: "action", header: "Action", cell: (bill) => <div className="flex justify-end gap-1"><Button size="sm" variant="ghost" onClick={() => navigate(`/user/bills/${bill.billId}`)}>View</Button>{bill.status !== "Paid" && <Button size="sm" variant="outline" onClick={() => toast.info("Payments are not part of Phase 1.")}>Pay</Button>}</div>, align: "right" },
  ];

  return <div className="space-y-6">
    <PageHeader eyebrow="Account" title="My bills" subtitle="Your monthly electricity statements and payment history." actions={<div className="flex items-center gap-2"><label htmlFor="bill-status" className="text-[12.5px] font-medium text-muted-foreground">Status</label><Select value={status} onValueChange={(value: string) => { setStatus(value as BillStatus | "All"); setPage(1); }}>
        <SelectTrigger id="bill-status" className="w-36 bg-card"><SelectValue /></SelectTrigger>
        <SelectContent><SelectItem value="All">All bills</SelectItem><SelectItem value="Pending">Pending</SelectItem><SelectItem value="Paid">Paid</SelectItem><SelectItem value="Overdue">Overdue</SelectItem></SelectContent>
      </Select></div>} />
    <DataTable<Bill> columns={columns} rows={rows} getRowKey={(bill) => bill.id} loading={loading} currentPage={page} pageSize={PAGE_SIZE} totalRecords={total} onPageChange={setPage} onRowClick={(bill) => navigate(`/user/bills/${bill.billId}`)} empty={<EmptyState title="No bills found" description="No bills match the selected status filter." />} />
    <p className="text-xs text-muted-foreground"><span className="font-semibold text-foreground">Note:</span> Bills are generated on the 1st of every month.</p>
  </div>;
}
