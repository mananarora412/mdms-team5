import { apiClient } from "../../../services/http";
import type { PagedResult } from "../../../shared/types/api";

export type MeterCommandKind = "PingMeter" | "RequestLatestReading";

export interface MeterCommandBatch {
  requestId: number;
  correlationId: string;
  commandType: MeterCommandKind;
  totalCount: number;
  status: string;
  createdAtUtc: string;
  completedAtUtc: string | null;
}

export interface MeterCommandSummary extends MeterCommandBatch {
  pendingCount: number;
  queuedCount: number;
  processingCount: number;
  succeededCount: number;
  failedCount: number;
}

export interface MeterCommandResult {
  commandId: number;
  requestId: number;
  meterId: number;
  meterNumber: string;
  commandType: MeterCommandKind;
  status: string;
  resultSummary: string | null;
  resultPayloadJson: string | null;
  errorMessage: string | null;
  queuedAtUtc: string | null;
  completedAtUtc: string | null;
}

export async function submitZoneMeterCommand(commandType: MeterCommandKind, meterIds: number[], idempotencyKey: string) {
  const { data } = await apiClient.post<MeterCommandBatch>("/api/meter-commands/bulk", {
    commandType,
    meterIds,
    idempotencyKey,
  });
  return data;
}

export async function getZoneMeterCommandHistory(zoneId: number) {
  const { data } = await apiClient.get<PagedResult<MeterCommandBatch>>("/api/meter-commands/paged", {
    params: { zoneId, page: 1, pageSize: 10, sortBy: "createdAtUtc", sortDir: "desc" },
  });
  return data;
}

export async function getZoneMeterCommandSummary(requestId: number) {
  const { data } = await apiClient.get<MeterCommandSummary>(`/api/meter-commands/${requestId}`);
  return data;
}

export async function getZoneMeterCommandResults(requestId: number, page = 1, pageSize = 10) {
  const { data } = await apiClient.get<PagedResult<MeterCommandResult>>(
    `/api/meter-commands/${requestId}/commands`,
    { params: { page, pageSize, sortBy: "meterNumber", sortDir: "asc" } },
  );
  return data;
}
