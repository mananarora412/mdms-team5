import { useEffect, useState } from "react";
import { Link, useParams } from "react-router-dom";
import { ArrowLeft, Printer } from "lucide-react";
import { toast } from "sonner";
import { Button, DataTable, PageHeader, StatusBadge, type Column } from "../../../shared/components";
import { getBill, getBillDays } from "../services/endUserService";
import type { Bill, BillDay } from "../types/endUser";
import { formatCurrency, formatDate, formatMonth } from "../utils";

export default function BillDetailsPage() {
  const { billId = "" } = useParams();
  const [bill, setBill] = useState<Bill | undefined>();
  const [days, setDays] = useState<BillDay[]>([]);
  const [loadedBillId, setLoadedBillId] = useState<string | null>(null);
  const [missingBillId, setMissingBillId] = useState<string | null>(null);
  const loading = loadedBillId !== billId;

  useEffect(() => {
    let cancelled = false;
    getBill(billId).then(async (record) => {
      if (!record) { setMissingBillId(billId); return; }
      const dailyRows = await getBillDays(record.billId);
      if (cancelled) return;
      setBill(record);
      setDays(dailyRows);
    }).catch(() => { if (!cancelled) toast.error("Could not load this bill."); }).finally(() => { if (!cancelled) setLoadedBillId(billId); });
    return () => { cancelled = true; };
  }, [billId]);

  const columns: Column<BillDay>[] = [
    { key: "readingDate", header: "Date", cell: (row) => formatDate(row.readingDate), sortable: true, sortValue: (row) => row.readingDate },
    { key: "meterNumber", header: "Meter", cell: (row) => <span className="font-mono text-xs">{row.meterNumber}</span>, hideBelow: "md" },
    { key: "meterReading", header: "Reading", cell: (row) => <span className="num">{row.meterReading.toFixed(2)} kWh</span>, align: "right" },
    { key: "consumption", header: "Consumption", cell: (row) => <span className="num">{row.consumption.toFixed(2)} kWh</span>, align: "right" },
    { key: "cost", header: "Cost", cell: (row) => <span className="num">{formatCurrency(row.cost)}</span>, align: "right" },
  ];

  if (!loading && missingBillId === billId) return <div className="panel p-8 text-center"><p className="font-medium">Bill not found</p><Link className="mt-3 inline-block text-sm text-primary" to="/user/bills">Return to bills</Link></div>;

  return <div className="space-y-5">
    <PageHeader title="Bill details" subtitle={bill ? `${formatMonth(bill.billingMonth)} statement` : "Your billing breakdown"} actions={<div className="flex flex-wrap items-center gap-2 print:hidden"><Button variant="outline" onClick={() => window.print()}><Printer /> Print</Button><Button variant="outline" disabled title="PDF downloads are not part of Phase 1">Download PDF</Button><Button disabled title="Payments are not part of Phase 1">Pay now</Button></div>} />
    <Link to="/user/bills" className="inline-flex items-center gap-1.5 text-xs text-muted-foreground hover:text-foreground print:hidden"><ArrowLeft className="size-3.5" />All bills</Link>
    {loading ? <div className="panel p-8 text-sm text-muted-foreground">Loading bill…</div> : bill && <>
      <section className="panel grid gap-5 p-5 sm:grid-cols-2 lg:grid-cols-4">
        <Summary label="Billing month" value={formatMonth(bill.billingMonth)} />
        <Summary label="Total amount" value={formatCurrency(bill.totalAmount)} emphasis />
        <Summary label="Due date" value={formatDate(bill.dueDate)} />
        <div><p className="eyebrow mb-2">Status</p><StatusBadge status={bill.status} size="md" /></div>
      </section>
      <section className="space-y-2"><h2 className="text-sm font-semibold text-foreground">Daily consumption and charges</h2><DataTable<BillDay> columns={columns} rows={days} getRowKey={(row) => row.id} loading={loading} empty={<div className="py-5">No daily readings were found for this bill.</div>} footer={<div className="flex justify-between px-5 py-3 text-sm font-medium"><span>Total for {formatMonth(bill.billingMonth)}</span><span className="num">{formatCurrency(bill.totalAmount)}</span></div>} /></section>
    </>}
  </div>;
}

function Summary({ label, value, emphasis = false }: { label: string; value: string; emphasis?: boolean }) {
  return <div><p className="eyebrow mb-2">{label}</p><p className={emphasis ? "num text-xl font-semibold text-foreground" : "text-sm font-medium text-foreground"}>{value}</p></div>;
}
