import { useEffect, useState } from "react";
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
import { isApiError } from "../../../shared/types/api";
import { downloadBillPdf, getBillDetails } from "../services/endUserService";
import type { BillDay, BillDetail } from "../types/endUser";
import { formatCurrency, formatDate, formatMonth } from "../utils";

export default function BillDetailsPage() {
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
    ? { status: 404, message: "The requested bill was not found." }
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
          setErrorState({ status: null, message: "Could not load this bill." });
        }
      })
      .finally(() => {
        if (!cancelled) setLoadedBillId(billId);
      });

    return () => {
      cancelled = true;
    };
  }, [billId, isValidBillId, parsedBillId]);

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
      toast.success(`Downloaded ${file.fileName}`);
    } catch (error: unknown) {
      const message = isApiError(error)
        ? error.message
        : "Could not download the bill PDF.";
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
      header: "Date",
      cell: (row) => <span className="num">{formatDate(row.readingDate)}</span>,
      sortable: true,
      sortValue: (row) => row.readingDate,
    },
    {
      key: "meterReading",
      header: "Reading",
      cell: (row) => <span className="num">{row.meterReading.toFixed(2)} kWh</span>,
      align: "right",
    },
    {
      key: "consumption",
      header: "Consumption",
      cell: (row) => <span className="num">{row.consumption.toFixed(2)} kWh</span>,
      align: "right",
    },
    {
      key: "cost",
      header: "Cost",
      cell: (row) => <span className="num">{formatCurrency(row.cost)}</span>,
      align: "right",
    },
  ];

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
          All bills
        </Link>
        {isNotFound ? (
          <EmptyState
            title="Bill not found"
            description="This bill does not exist or is no longer available."
            action={
              <Button asChild variant="outline" size="sm">
                <Link to="/user/bills">Return to bills</Link>
              </Button>
            }
          />
        ) : (
          <div className="panel">
            <EmptyState
              icon={AlertCircle}
              title={isForbidden ? "Access denied" : "Could not load bill details"}
              description={effectiveErrorState.message}
              action={
                <Button asChild variant="outline" size="sm">
                  <Link to="/user/bills">Return to bills</Link>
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
            MDMS · Meter Data Management System
          </p>
          <h1 className="mt-1 text-xl font-semibold text-foreground">
            Electricity Statement — {formatMonth(bill.billingMonth)}
          </h1>
          <p className="mt-1 text-xs text-muted-foreground">
            Bill #{bill.billId} · {bill.customerName} ({bill.customerEmail})
            {bill.zoneName ? ` · ${bill.zoneName} Zone` : ""}
          </p>
          {bill.meterNumbers.length > 0 && (
            <p className="mt-1 text-xs text-muted-foreground">
              Meters: {bill.meterNumbers.join(", ")}
            </p>
          )}
        </header>
      )}

      <PageHeader
        className="print:hidden"
        title="Bill details"
        subtitle={bill ? `${formatMonth(bill.billingMonth)} statement` : "Your billing breakdown"}
        actions={
          <div className="flex flex-wrap items-center gap-2 print:hidden">
            <Button
              variant="outline"
              onClick={() => window.print()}
              disabled={loading || !bill}
            >
              <Printer /> Print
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
              {downloadingPdf ? "Downloading…" : "Download PDF"}
            </Button>
            {bill && bill.status !== "Paid" && (
              <Button
                disabled
                title="Online payment processing is scheduled for a future release"
              >
                Pay now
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
        All bills
      </Link>

      {loading ? (
        <div className="panel p-8 text-sm text-muted-foreground">Loading bill…</div>
      ) : (
        bill && (
          <>
            <section className="panel grid gap-5 p-5 sm:grid-cols-2 lg:grid-cols-4">
              <Summary label="Billing month" value={formatMonth(bill.billingMonth)} />
              <Summary label="Total amount" value={formatCurrency(bill.totalAmount)} emphasis />
              <Summary label="Due date" value={formatDate(bill.dueDate)} />
              <div>
                <p className="eyebrow mb-2">Status</p>
                <StatusBadge status={bill.status} size="md" />
              </div>
              <Summary
                label="Total consumption"
                value={`${bill.totalConsumptionKwh.toFixed(2)} kWh`}
              />
              <Summary
                label="Meters"
                value={bill.meterNumbers.length > 0 ? bill.meterNumbers.join(", ") : "—"}
              />
              <Summary
                label="Paid on"
                value={bill.paidOn ? formatDate(bill.paidOn) : "—"}
              />
              <Summary label="Zone" value={bill.zoneName ?? "—"} />
            </section>

            <section className="space-y-2">
              <h2 className="text-sm font-semibold text-foreground">
                Daily consumption and charges
              </h2>
              <DataTable<BillDay>
                columns={columns}
                rows={bill.billDays}
                getRowKey={(row) => String(row.billDayId)}
                loading={false}
                showPagination={false}
                empty={
                  <div className="py-5">No daily readings were found for this bill.</div>
                }
                footer={
                  <div className="flex justify-between px-5 py-3 text-sm font-medium">
                    <span>Total for {formatMonth(bill.billingMonth)}</span>
                    <span className="num">{formatCurrency(bill.totalAmount)}</span>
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
