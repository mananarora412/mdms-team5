import { Button, Modal, StatusBadge } from "../../../shared/components";
import type { BulkMeterDeactivationResponse } from "../types/meter";

export interface BulkDeactivationResultModalProps {
  result: BulkMeterDeactivationResponse | null;
  onOpenChange: (open: boolean) => void;
}

export function BulkDeactivationResultModal({
  result,
  onOpenChange,
}: BulkDeactivationResultModalProps) {
  return (
    <Modal
      open={Boolean(result)}
      onOpenChange={onOpenChange}
      title="Bulk Deactivation Summary"
      description="Per-meter outcomes reported by the server."
      size="lg"
    >
      {result && (
        <div className="space-y-4">
          <div className="grid grid-cols-2 gap-3 sm:grid-cols-4">
            <div className="rounded-xl border border-border bg-surface p-3">
              <p className="text-[11px] text-muted-foreground">Requested</p>
              <p className="num mt-0.5 text-lg font-semibold text-foreground">
                {result.requestedCount}
              </p>
            </div>
            <div className="rounded-xl border border-border bg-surface p-3">
              <p className="text-[11px] text-muted-foreground">Deactivated</p>
              <p className="num mt-0.5 text-lg font-semibold text-success">
                {result.succeededCount}
              </p>
            </div>
            <div className="rounded-xl border border-border bg-surface p-3">
              <p className="text-[11px] text-muted-foreground">Skipped</p>
              <p className="num mt-0.5 text-lg font-semibold text-muted-foreground">
                {result.skippedCount}
              </p>
            </div>
            <div className="rounded-xl border border-border bg-surface p-3">
              <p className="text-[11px] text-muted-foreground">Failed</p>
              <p className="num mt-0.5 text-lg font-semibold text-destructive">
                {result.failedCount}
              </p>
            </div>
          </div>

          <div className="max-h-72 overflow-auto rounded-xl border border-border">
            <table className="w-full border-collapse text-left text-xs">
              <thead className="sticky top-0 bg-surface text-muted-foreground">
                <tr className="border-b border-border">
                  <th className="px-3 py-2 font-medium">Meter</th>
                  <th className="px-3 py-2 font-medium">Outcome</th>
                  <th className="px-3 py-2 font-medium">Details</th>
                </tr>
              </thead>
              <tbody className="divide-y divide-border bg-card">
                {result.outcomes.map((item) => (
                  <tr key={item.meterId}>
                    <td className="px-3 py-2 font-mono font-medium">
                      {item.meterNumber || `#${item.meterId}`}
                    </td>
                    <td className="px-3 py-2">
                      <StatusBadge status={item.outcome} size="sm" />
                    </td>
                    <td className="px-3 py-2 text-muted-foreground">
                      {item.message || "—"}
                    </td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>

          <div className="flex justify-end">
            <Button type="button" onClick={() => onOpenChange(false)}>
              Done
            </Button>
          </div>
        </div>
      )}
    </Modal>
  );
}
