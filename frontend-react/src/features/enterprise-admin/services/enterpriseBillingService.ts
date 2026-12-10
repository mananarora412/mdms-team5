import { apiClient } from "../../../services/http";
import type { PagedResult } from "../../../shared/types/api";

export interface EnterpriseBill {
  billId: number;
  userId: number;
  customerName: string;
  zoneId: number | null;
  zoneName: string | null;
  billingMonth: string;
  totalAmount: number;
  dueDate: string;
  status: string;
  paidOn: string | null;
  createdAt: string | null;
  totalConsumptionKwh: number;
  billDayCount: number;
  meterId: number | null;
  meterNumber: string | null;
  tariffMode: string | null;
  energyCharge: number | null;
  fixedCharge: number | null;
  taxAmount: number | null;
  lateFee: number | null;
  currency: string | null;
}

export interface EnterpriseBillDetails extends EnterpriseBill {
  customerEmail: string;
  customerPhone: string | null;
  currency: string;
  meterNumbers: string[];
  billDays: Array<{ billDayId: number; readingDate: string; meterReading: number; consumption: number; cost: number }>;
  billingPeriodStart: string | null;
  billingPeriodEnd: string | null;
  tariffSnapshotJson: string | null;
  generatedAtUtc: string | null;
}

export interface GenerateBillsResult {
  billingMonth: string;
  tariffMode: string;
  dryRun: boolean;
  generatedCount: number;
  skippedCount: number;
  skippedItems: Array<{ meterId: number; meterNumber: string; reason: string }>;
}

export interface BillingMeterOption {
  meterId: number;
  meterNumber: string;
  ownerName: string;
  zoneName: string;
}

export interface EnterpriseBillsQuery {
  page: number;
  pageSize: number;
  search?: string;
  status?: string;
  from?: string;
  to?: string;
  sortBy?: string;
  sortDir?: "asc" | "desc";
}

export async function getEnterpriseBills(query: EnterpriseBillsQuery) {
  const { data } = await apiClient.get<PagedResult<EnterpriseBill>>("/api/bills/paged", { params: query });
  return data;
}

export async function searchBillingMeters(search: string): Promise<BillingMeterOption[]> {
  const { data } = await apiClient.get<PagedResult<BillingMeterOption>>("/api/meters/paged", {
    params: { page: 1, pageSize: 50, search: search || undefined, sortBy: "meterNumber", sortDir: "asc" },
  });
  return data.items;
}

export async function getEnterpriseBillDetails(billId: number) {
  const { data } = await apiClient.get<EnterpriseBillDetails>(`/api/bills/${billId}/details`);
  return data;
}

export async function generateEnterpriseBills(request: { billingMonth: string; meterIds?: number[]; dryRun: boolean }) {
  const { data } = await apiClient.post<GenerateBillsResult>("/api/billing/generate", request);
  return data;
}

export async function downloadEnterpriseBillPdf(billId: number) {
  const response = await apiClient.get<Blob>(`/api/bills/${billId}/pdf`, { responseType: "blob" });
  const href = URL.createObjectURL(response.data);
  const anchor = document.createElement("a");
  anchor.href = href;
  anchor.download = `bill-${billId}.pdf`;
  anchor.click();
  URL.revokeObjectURL(href);
}
