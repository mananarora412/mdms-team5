import { useCallback, useEffect, useState } from "react";
import { useSearchParams } from "react-router-dom";
import { useTranslation } from "react-i18next";
import { Download, Eye, FileText, Search } from "lucide-react";
import {
  Button, Checkbox, DataTable, EmptyState, Input, Label, Modal, PageHeader, Select,
  SelectContent, SelectItem, SelectTrigger, SelectValue, Skeleton, StatusBadge, toast, type Column,
} from "../../../shared/components";
import { PermissionButton } from "../../../shared/components/PermissionButton";
import { formatLocalizedCurrency, formatLocalizedDate, formatLocalizedNumber } from "../../../shared/i18n/format";
import { useRealtimeInvalidation } from "../../../shared/realtime/useRealtimeInvalidation";
import { RealtimeEventTypes } from "../../../shared/types/realtime";
import {
  downloadEnterpriseBillPdf, generateEnterpriseBills, getEnterpriseBillDetails, getEnterpriseBills, searchBillingMeters,
  type BillingMeterOption, type EnterpriseBill, type EnterpriseBillDetails, type GenerateBillsResult,
} from "../services/enterpriseBillingService";

function getLastCompletedBillingMonth(): string {
  const date = new Date();
  date.setDate(1);
  date.setMonth(date.getMonth() - 1);
  return String(date.getFullYear()) + "-" + String(date.getMonth() + 1).padStart(2, "0");
}

export default function EnterpriseBilling() {
  const { t, i18n } = useTranslation();
  const [params, setParams] = useSearchParams();
  const [rows, setRows] = useState<EnterpriseBill[]>([]);
  const [totalCount, setTotalCount] = useState(0);
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState<string | null>(null);
  const [reload, setReload] = useState(0);
  const [detail, setDetail] = useState<EnterpriseBillDetails | null>(null);
  const [detailLoading, setDetailLoading] = useState(false);
  const [detailError, setDetailError] = useState<string | null>(null);
  const [generationOpen, setGenerationOpen] = useState(false);
  const [stage, setStage] = useState<"edit" | "review" | "complete">("edit");
  const [generating, setGenerating] = useState(false);
  const [month, setMonth] = useState(getLastCompletedBillingMonth);
  const [scope, setScope] = useState<"all" | "selected">("all");
  const [meterSearch, setMeterSearch] = useState("");
  const [meters, setMeters] = useState<BillingMeterOption[]>([]);
  const [selectedIds, setSelectedIds] = useState<number[]>([]);
  const [meterNames, setMeterNames] = useState<Record<number, string>>({});
  const [metersLoading, setMetersLoading] = useState(false);
  const [metersError, setMetersError] = useState<string | null>(null);
  const [preview, setPreview] = useState<GenerateBillsResult | null>(null);
  const [result, setResult] = useState<GenerateBillsResult | null>(null);
  const [reviewed, setReviewed] = useState<{ billingMonth: string; meterIds?: number[] } | null>(null);
  const [generationError, setGenerationError] = useState<string | null>(null);

  const search = params.get("search") ?? "";
  const status = params.get("status") ?? "all";
  const from = params.get("from") ?? "";
  const to = params.get("to") ?? "";
  const page = Math.max(1, Number(params.get("page")) || 1);
  const rawPageSize = Number(params.get("pageSize")) || 10;
  const pageSize = [10, 25, 50].includes(rawPageSize) ? rawPageSize : 10;
  const sortBy = params.get("sortBy") ?? "billingMonth";
  const sortDir = params.get("sortDir") === "asc" ? "asc" : "desc";
  const updateParams = useCallback((updates: Record<string, string | null>) => {
    const next = new URLSearchParams(params);
    Object.entries(updates).forEach(([key, value]) => value ? next.set(key, value) : next.delete(key));
    setParams(next);
  }, [params, setParams]);
  const refreshBills = useCallback(() => setReload((value) => value + 1), []);
  useRealtimeInvalidation({ eventTypes: [RealtimeEventTypes.BillGenerated, RealtimeEventTypes.BillOverdue, RealtimeEventTypes.PaymentCompleted], onInvalidate: refreshBills });

  useEffect(() => {
    let active = true;
    void getEnterpriseBills({ page, pageSize, search: search || undefined, status: status === "all" ? undefined : status, from: from || undefined, to: to || undefined, sortBy, sortDir })
      .then((data) => { if (active) { setRows(data.items); setTotalCount(data.totalCount); setError(null); } })
      .catch((err: unknown) => { if (active) setError(err instanceof Error ? err.message : t("enterprise.billing.loadError")); })
      .finally(() => { if (active) setLoading(false); });
    return () => { active = false; };
  }, [page, pageSize, search, status, from, to, sortBy, sortDir, reload, t]);

  useEffect(() => {
    if (!generationOpen || scope !== "selected" || stage !== "edit") return;
    let active = true;
    const timer = window.setTimeout(() => {
      setMetersLoading(true);
      setMetersError(null);
      void searchBillingMeters(meterSearch.trim())
        .then((items) => {
          if (!active) return;
          setMeters(items);
          setMeterNames((current) => ({ ...current, ...Object.fromEntries(items.map((item) => [item.meterId, item.meterNumber])) }));
        })
        .catch((err: unknown) => { if (active) setMetersError(err instanceof Error ? err.message : t("enterprise.billing.metersLoadError")); })
        .finally(() => { if (active) setMetersLoading(false); });
    }, 250);
    return () => { active = false; window.clearTimeout(timer); };
  }, [generationOpen, scope, stage, meterSearch, t]);

  const clearPreview = () => { setPreview(null); setReviewed(null); setGenerationError(null); setStage("edit"); };
  const validMonth = /^\d{4}-(0[1-9]|1[0-2])$/.test(month);
  const selectedRequest = () => ({ billingMonth: month, ...(scope === "selected" ? { meterIds: selectedIds.slice() } : {}) });
  const previewBills = async () => {
    if (!validMonth || (scope === "selected" && selectedIds.length === 0) || generating) return;
    const request = selectedRequest();
    setGenerating(true); setGenerationError(null);
    try {
      const response = await generateEnterpriseBills({ ...request, dryRun: true });
      setPreview(response); setReviewed(request); setStage("review");
    } catch (err) { setGenerationError(err instanceof Error ? err.message : t("enterprise.billing.generateError")); }
    finally { setGenerating(false); }
  };
  const generateBills = async () => {
    if (!preview || !reviewed || preview.generatedCount <= 0 || generating) return;
    setGenerating(true); setGenerationError(null);
    try {
      const response = await generateEnterpriseBills({ ...reviewed, dryRun: false });
      setResult(response); setStage("complete"); refreshBills();
      toast.success(t("enterprise.billing.generationSubmitted", { count: response.generatedCount, skipped: response.skippedCount }));
    } catch (err) { setGenerationError(err instanceof Error ? err.message : t("enterprise.billing.generateError")); }
    finally { setGenerating(false); }
  };
  const closeGeneration = () => {
    if (generating) return;
    setGenerationOpen(false); setStage("edit"); setPreview(null); setResult(null); setReviewed(null); setGenerationError(null);
  };
  const toggleMeter = (id: number, checked: boolean) => {
    setSelectedIds((current) => checked ? current.includes(id) ? current : [...current, id] : current.filter((item) => item !== id));
    clearPreview();
  };
  const loadDetail = async (bill: EnterpriseBill) => {
    setDetailLoading(true); setDetailError(null); setDetail(null);
    try { setDetail(await getEnterpriseBillDetails(bill.billId)); }
    catch (err) { setDetailError(err instanceof Error ? err.message : t("enterprise.billing.detailError")); }
    finally { setDetailLoading(false); }
  };
  const snapshot = (() => {
    if (!detail?.tariffSnapshotJson) return null;
    try { return JSON.stringify(JSON.parse(detail.tariffSnapshotJson) as unknown, null, 2); }
    catch { return detail.tariffSnapshotJson; }
  })();

  const columns: Column<EnterpriseBill>[] = [
    { key: "meterNumber", header: t("enterprise.billing.meter"), sortable: true, cell: (bill) => <span className="font-mono text-xs">{bill.meterNumber ?? "—"}</span> },
    { key: "customerName", header: t("enterprise.billing.consumer"), sortable: true, cell: (bill) => <span className="font-medium">{bill.customerName}</span> },
    { key: "zoneName", header: t("common.zone"), sortable: true, cell: (bill) => bill.zoneName ?? "—" },
    { key: "billingMonth", header: t("enterprise.billing.period"), sortable: true, cell: (bill) => formatLocalizedDate(bill.billingMonth, { month: "short", year: "numeric" }, i18n.language) },
    { key: "totalAmount", header: t("enterprise.billing.amount"), sortable: true, align: "right", cell: (bill) => formatLocalizedCurrency(bill.totalAmount, bill.currency ?? "INR", i18n.language) },
    { key: "dueDate", header: t("enterprise.billing.dueDate"), sortable: true, cell: (bill) => formatLocalizedDate(bill.dueDate, { dateStyle: "medium" }, i18n.language) },
    { key: "status", header: t("common.status"), sortable: true, cell: (bill) => <StatusBadge status={bill.status} /> },
  ];

  return <div className="space-y-6">
    <PageHeader eyebrow={t("roles.enterprise.label")} title={t("enterprise.billing.title")} subtitle={t("enterprise.billing.subtitle")} />
    <div className="flex justify-end"><PermissionButton permission="billing.generate" onClick={() => { setMonth(getLastCompletedBillingMonth()); setScope("all"); setSelectedIds([]); setMeterSearch(""); setGenerationOpen(true); setStage("edit"); setPreview(null); setResult(null); setReviewed(null); setGenerationError(null); }}><FileText className="mr-2 size-4" />{t("enterprise.billing.generateBills")}</PermissionButton></div>
    {error && <div role="alert" className="panel flex flex-wrap items-center justify-between gap-3 border-destructive/30 bg-destructive-soft/30 text-sm text-destructive"><span>{error}</span><Button variant="outline" size="sm" onClick={refreshBills}>{t("common.retry")}</Button></div>}
    <DataTable
      columns={columns} rows={rows} getRowKey={(bill) => String(bill.billId)} loading={loading} dense
      currentPage={page} pageSize={pageSize} totalRecords={totalCount}
      onPageChange={(target) => updateParams({ page: target > 1 ? String(target) : null })}
      sortColumn={sortBy} sortDirection={sortDir}
      onSortChange={(key, direction) => updateParams({ sortBy: direction ? key : null, sortDir: direction, page: null })}
      searchValue={search} searchPlaceholder={t("enterprise.billing.searchPlaceholder")}
      onSearchChange={(value) => updateParams({ search: value || null, page: null })}
      filters={<div className="flex flex-wrap items-end gap-3">
        <div className="w-40 space-y-1"><Label htmlFor="bill-status">{t("common.status")}</Label><Select value={status} onValueChange={(value) => updateParams({ status: value === "all" ? null : value, page: null })}><SelectTrigger id="bill-status"><SelectValue /></SelectTrigger><SelectContent><SelectItem value="all">{t("enterprise.billing.allStatuses")}</SelectItem><SelectItem value="Pending">{t("status.pending")}</SelectItem><SelectItem value="Overdue">{t("status.overdue")}</SelectItem><SelectItem value="Paid">{t("status.paid")}</SelectItem></SelectContent></Select></div>
        <div className="w-40 space-y-1"><Label htmlFor="bill-from">{t("common.from")}</Label><Input id="bill-from" type="date" value={from} onChange={(event) => updateParams({ from: event.target.value || null, page: null })} /></div>
        <div className="w-40 space-y-1"><Label htmlFor="bill-to">{t("common.to")}</Label><Input id="bill-to" type="date" value={to} onChange={(event) => updateParams({ to: event.target.value || null, page: null })} /></div>
        <div className="w-32 space-y-1"><Label htmlFor="bill-page-size">{t("enterprise.billing.rowsPerPage")}</Label><Select value={String(pageSize)} onValueChange={(value) => updateParams({ pageSize: value === "10" ? null : value, page: null })}><SelectTrigger id="bill-page-size"><SelectValue /></SelectTrigger><SelectContent><SelectItem value="10">10</SelectItem><SelectItem value="25">25</SelectItem><SelectItem value="50">50</SelectItem></SelectContent></Select></div>
      </div>}
      rowActions={(bill) => [{ label: t("common.viewDetails"), icon: Eye, onClick: () => void loadDetail(bill) }]}
      empty={<EmptyState icon={FileText} title={t("enterprise.billing.emptyTitle")} description={t("enterprise.billing.emptyDescription")} />}
    />

    <Modal open={generationOpen} onOpenChange={(open) => open ? setGenerationOpen(true) : closeGeneration()}
      title={stage === "complete" ? t("enterprise.billing.generationCompleteTitle") : stage === "review" ? t("enterprise.billing.reviewTitle") : t("enterprise.billing.generateTitle")}
      description={stage === "complete" ? t("enterprise.billing.generationCompleteDescription") : t("enterprise.billing.generateDescription")}
      size="lg" className="max-h-[90vh] overflow-y-auto p-6 sm:p-7"
      footer={stage === "edit" ? <><Button variant="outline" onClick={closeGeneration} disabled={generating}>{t("common.cancel")}</Button><PermissionButton permission="billing.generate" onClick={() => void previewBills()} disabled={generating || !validMonth || (scope === "selected" && selectedIds.length === 0)}>{generating ? t("enterprise.billing.previewing") : t("enterprise.billing.previewGeneration")}</PermissionButton></> : stage === "review" ? <><Button variant="outline" onClick={() => setStage("edit")} disabled={generating}>{t("common.back")}</Button><PermissionButton permission="billing.generate" onClick={() => void generateBills()} disabled={generating || !preview || preview.generatedCount <= 0}>{generating ? t("common.saving") : t("enterprise.billing.confirmGenerate")}</PermissionButton></> : <Button onClick={closeGeneration}>{t("common.done")}</Button>}>
      {stage === "edit" && <div className="space-y-6">
        <div className="space-y-2"><Label htmlFor="billing-month">{t("enterprise.billing.billingMonth")}</Label><Input id="billing-month" type="month" value={month} onChange={(event) => { setMonth(event.target.value); clearPreview(); }} aria-invalid={Boolean(generationError)} /><p className="text-xs text-muted-foreground">{t("enterprise.billing.monthHelp")}</p>{generationError && <p role="alert" className="text-sm text-destructive">{generationError}</p>}</div>
        <fieldset className="space-y-3"><legend className="text-sm font-medium">{t("enterprise.billing.generationScope")}</legend>
          <label className="flex cursor-pointer items-start gap-3 rounded-lg border border-border p-3"><input type="radio" name="billing-scope" checked={scope === "all"} onChange={() => { setScope("all"); clearPreview(); }} /><span><span className="block text-sm font-medium">{t("enterprise.billing.allEligibleMeters")}</span><span className="block text-xs text-muted-foreground">{t("enterprise.billing.allEligibleMetersHelp")}</span></span></label>
          <label className="flex cursor-pointer items-start gap-3 rounded-lg border border-border p-3"><input type="radio" name="billing-scope" checked={scope === "selected"} onChange={() => { setScope("selected"); clearPreview(); }} /><span><span className="block text-sm font-medium">{t("enterprise.billing.selectedMeters")}</span><span className="block text-xs text-muted-foreground">{t("enterprise.billing.selectedMetersHelp")}</span></span></label>
        </fieldset>
        {scope === "selected" && <div className="space-y-3 rounded-lg border border-border p-4"><Label htmlFor="billing-meter-search">{t("enterprise.billing.searchMeters")}</Label><div className="relative"><Search className="pointer-events-none absolute left-3 top-1/2 size-4 -translate-y-1/2 text-muted-foreground" /><Input id="billing-meter-search" value={meterSearch} onChange={(event) => setMeterSearch(event.target.value)} placeholder={t("enterprise.billing.meterSearchPlaceholder")} className="pl-9" /></div><p className="text-xs text-muted-foreground">{t("enterprise.billing.selectedMeterCount", { count: selectedIds.length })}</p>{metersError && <p role="alert" className="text-sm text-destructive">{metersError}</p>}<div className="max-h-64 space-y-1 overflow-y-auto" aria-busy={metersLoading}>{metersLoading ? <div className="space-y-2 p-2"><Skeleton className="h-11 w-full" /><Skeleton className="h-11 w-full" /></div> : meters.length === 0 ? <p className="p-3 text-sm text-muted-foreground">{t("enterprise.billing.noMetersFound")}</p> : meters.map((meter) => <label key={meter.meterId} className="flex cursor-pointer items-center gap-3 rounded-md px-2 py-2 hover:bg-muted/50"><Checkbox checked={selectedIds.includes(meter.meterId)} onCheckedChange={(checked) => toggleMeter(meter.meterId, checked === true)} aria-label={meter.meterNumber + ", " + meter.ownerName + ", " + meter.zoneName} /><span className="min-w-0"><span className="block truncate text-sm font-medium">{meter.meterNumber}</span><span className="block truncate text-xs text-muted-foreground">{meter.ownerName} · {meter.zoneName}</span></span></label>)}</div>{selectedIds.length > 0 && <div className="flex flex-wrap gap-2">{selectedIds.map((id) => <span key={id} className="rounded-full bg-muted px-2.5 py-1 text-xs text-muted-foreground">{meterNames[id] ?? t("enterprise.billing.selectedMeter")}</span>)}</div>}</div>}
      </div>}
      {stage === "review" && preview && <div className="space-y-5"><div className="rounded-lg bg-muted/40 p-4"><p className="text-sm font-semibold">{formatLocalizedDate(preview.billingMonth + "-01", { month: "long", year: "numeric" }, i18n.language)}</p><p className="mt-1 text-sm text-muted-foreground">{scope === "all" ? t("enterprise.billing.allEligibleMeters") : t("enterprise.billing.selectedMeterCount", { count: reviewed?.meterIds?.length ?? 0 })}</p></div><div className="grid gap-3 sm:grid-cols-2"><div className="rounded-lg border border-border p-4"><p className="text-xs text-muted-foreground">{t("enterprise.billing.eligibleMeters")}</p><p className="mt-1 text-2xl font-semibold">{formatLocalizedNumber(preview.generatedCount, undefined, i18n.language)}</p></div><div className="rounded-lg border border-border p-4"><p className="text-xs text-muted-foreground">{t("enterprise.billing.skippedMeters")}</p><p className="mt-1 text-2xl font-semibold">{formatLocalizedNumber(preview.skippedCount, undefined, i18n.language)}</p></div></div>{preview.generatedCount === 0 && <p role="status" className="rounded-lg bg-warning-soft/30 p-3 text-sm text-warning">{t("enterprise.billing.noEligibleMeters")}</p>}{preview.skippedItems.length > 0 && <div className="space-y-2"><h3 className="text-sm font-semibold">{t("enterprise.billing.skipReasons")}</h3><ul className="max-h-40 space-y-2 overflow-y-auto rounded-lg border border-border p-3 text-sm">{preview.skippedItems.map((item) => <li key={String(item.meterId) + item.reason} className="flex justify-between gap-3"><span>{item.meterNumber}</span><span className="text-right text-muted-foreground">{item.reason}</span></li>)}</ul></div>}{generationError && <p role="alert" className="text-sm text-destructive">{generationError}</p>}</div>}
      {stage === "complete" && result && <div className="space-y-4"><div className="rounded-lg border border-success/30 bg-success-soft/20 p-4"><p className="text-sm text-muted-foreground">{formatLocalizedDate(result.billingMonth + "-01", { month: "long", year: "numeric" }, i18n.language)} · {result.tariffMode}</p><p className="mt-2 text-lg font-semibold">{t("enterprise.billing.resultSummary", { generated: result.generatedCount, skipped: result.skippedCount })}</p></div>{result.skippedItems.length > 0 && <ul className="max-h-40 space-y-2 overflow-y-auto rounded-lg border border-border p-3 text-sm">{result.skippedItems.map((item) => <li key={String(item.meterId) + item.reason} className="flex justify-between gap-3"><span>{item.meterNumber}</span><span className="text-right text-muted-foreground">{item.reason}</span></li>)}</ul>}</div>}
    </Modal>

    <Modal open={detailLoading || Boolean(detail) || Boolean(detailError)} onOpenChange={(open) => { if (!open) { setDetail(null); setDetailError(null); } }} title={t("enterprise.billing.billDetails")} description={detail ? detail.customerName + " · " + (detail.meterNumber ?? detail.meterNumbers.join(", ")) : undefined} size="lg">
      {detailLoading ? <div className="space-y-3 p-1"><Skeleton className="h-6 w-48" /><Skeleton className="h-32 w-full" /><Skeleton className="h-24 w-full" /></div> : detailError ? <div role="alert" className="text-sm text-destructive">{detailError}</div> : detail && <div className="max-h-[65vh] space-y-5 overflow-y-auto pr-1">
        <section className="grid gap-3 rounded-lg bg-muted/40 p-4 sm:grid-cols-2"><p><span className="block text-xs text-muted-foreground">{t("enterprise.billing.consumer")}</span>{detail.customerName}</p><p><span className="block text-xs text-muted-foreground">{t("enterprise.billing.meter")}</span>{detail.meterNumber ?? detail.meterNumbers.join(", ")}</p><p><span className="block text-xs text-muted-foreground">{t("common.zone")}</span>{detail.zoneName ?? "—"}</p><p><span className="block text-xs text-muted-foreground">{t("enterprise.billing.period")}</span>{formatLocalizedDate(detail.billingPeriodStart ?? detail.billingMonth, { dateStyle: "medium" }, i18n.language)} – {formatLocalizedDate(detail.billingPeriodEnd ?? detail.billingMonth, { dateStyle: "medium" }, i18n.language)}</p><p><span className="block text-xs text-muted-foreground">{t("enterprise.billing.generatedDate")}</span>{detail.generatedAtUtc ? formatLocalizedDate(detail.generatedAtUtc, { dateStyle: "medium" }, i18n.language) : "—"}</p><p><span className="block text-xs text-muted-foreground">{t("enterprise.billing.dueDate")}</span>{formatLocalizedDate(detail.dueDate, { dateStyle: "medium" }, i18n.language)}</p><p><span className="block text-xs text-muted-foreground">{t("enterprise.billing.consumption")}</span>{formatLocalizedNumber(detail.totalConsumptionKwh, { maximumFractionDigits: 2 }, i18n.language)} kWh</p><p><span className="block text-xs text-muted-foreground">{t("enterprise.billing.paymentStatus")}</span><StatusBadge status={detail.status} />{detail.paidOn && <span className="ml-2 text-xs text-muted-foreground">{t("enterprise.billing.paidOn", { date: formatLocalizedDate(detail.paidOn, { dateStyle: "medium" }, i18n.language) })}</span>}</p></section>
        <section className="rounded-lg border border-border p-4"><h3 className="mb-3 text-sm font-semibold">{t("enterprise.billing.storedTariff", { mode: detail.tariffMode ?? t("enterprise.billing.unknownTariff") })}</h3><div className="grid gap-2 text-sm sm:grid-cols-2"><p>{t("enterprise.billing.energyCharge")}: {formatLocalizedCurrency(detail.energyCharge ?? 0, detail.currency, i18n.language)}</p><p>{t("enterprise.billing.fixedCharge")}: {formatLocalizedCurrency(detail.fixedCharge ?? 0, detail.currency, i18n.language)}</p><p>{t("enterprise.billing.taxAmount")}: {formatLocalizedCurrency(detail.taxAmount ?? 0, detail.currency, i18n.language)}</p><p>{t("enterprise.billing.lateFee")}: {formatLocalizedCurrency(detail.lateFee ?? 0, detail.currency, i18n.language)}</p><p className="font-semibold">{t("enterprise.billing.total")}: {formatLocalizedCurrency(detail.totalAmount, detail.currency, i18n.language)}</p></div></section>
        {detail.tariffSnapshotJson && <details className="rounded-lg border border-border p-4"><summary className="cursor-pointer text-sm font-medium">{t("enterprise.billing.tariffSnapshot")}</summary><pre className="mt-3 overflow-x-auto whitespace-pre-wrap text-xs text-muted-foreground">{snapshot}</pre></details>}
        {detail.billDays.length > 0 && <details className="rounded-lg border border-border p-4"><summary className="cursor-pointer text-sm font-medium">{t("enterprise.billing.dailyBreakdown", { count: detail.billDays.length })}</summary><div className="mt-3 space-y-2">{detail.billDays.map((day) => <div key={day.billDayId} className="grid grid-cols-3 gap-2 border-b border-border py-2 text-xs"><span>{formatLocalizedDate(day.readingDate, { dateStyle: "medium" }, i18n.language)}</span><span>{formatLocalizedNumber(day.consumption, { maximumFractionDigits: 2 }, i18n.language)} kWh</span><span>{formatLocalizedCurrency(day.cost, detail.currency, i18n.language)}</span></div>)}</div></details>}
        <div className="flex justify-end"><PermissionButton permission="reports.export" variant="outline" onClick={() => void downloadEnterpriseBillPdf(detail.billId)}><Download className="mr-2 size-4" />{t("enterprise.billing.downloadPdf")}</PermissionButton></div>
      </div>}
    </Modal>
  </div>;
}
