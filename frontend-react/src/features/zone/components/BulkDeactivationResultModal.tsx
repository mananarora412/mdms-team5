import { useTranslation } from "react-i18next";

import { Button, Modal, StatusBadge } from "../../../shared/components";
import { formatLocalizedNumber } from "../../../shared/i18n/format";
import type { BulkMeterDeactivationResponse } from "../types/meter";

export interface BulkDeactivationResultModalProps {
  result: BulkMeterDeactivationResponse | null;
  onOpenChange: (open: boolean) => void;
}

export function BulkDeactivationResultModal({
  result,
  onOpenChange,
}: BulkDeactivationResultModalProps) {
  const { t, i18n } = useTranslation();
  return (
    <Modal
      open={Boolean(result)}
      onOpenChange={onOpenChange}
      title={t("zone.modals.bulkDeactivationTitle")}
      description={t("zone.modals.bulkDeactivationDesc")}
      size="lg"
    >
      {result && (
        <div className="space-y-4">
          <div className="grid grid-cols-2 gap-3 sm:grid-cols-4">
            <div className="rounded-xl border border-border bg-surface p-3">
              <p className="text-[11px] text-muted-foreground">{t("zone.modals.requested")}</p>
              <p className="num mt-0.5 text-lg font-semibold text-foreground">
                {formatLocalizedNumber(result.requestedCount, undefined, i18n.language)}
              </p>
            </div>
            <div className="rounded-xl border border-border bg-surface p-3">
              <p className="text-[11px] text-muted-foreground">{t("status.deactivated")}</p>
              <p className="num mt-0.5 text-lg font-semibold text-success">
                {formatLocalizedNumber(result.succeededCount, undefined, i18n.language)}
              </p>
            </div>
            <div className="rounded-xl border border-border bg-surface p-3">
              <p className="text-[11px] text-muted-foreground">{t("zone.modals.skipped")}</p>
              <p className="num mt-0.5 text-lg font-semibold text-muted-foreground">
                {formatLocalizedNumber(result.skippedCount, undefined, i18n.language)}
              </p>
            </div>
            <div className="rounded-xl border border-border bg-surface p-3">
              <p className="text-[11px] text-muted-foreground">{t("status.failed")}</p>
              <p className="num mt-0.5 text-lg font-semibold text-destructive">
                {formatLocalizedNumber(result.failedCount, undefined, i18n.language)}
              </p>
            </div>
          </div>

          <div className="max-h-72 overflow-auto rounded-xl border border-border">
            <table className="w-full border-collapse text-left text-xs">
              <thead className="sticky top-0 bg-surface text-muted-foreground">
                <tr className="border-b border-border">
                  <th className="px-3 py-2 font-medium">{t("endUser.meterData.meter")}</th>
                  <th className="px-3 py-2 font-medium">{t("zone.modals.outcome")}</th>
                  <th className="px-3 py-2 font-medium">{t("zone.modals.details")}</th>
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
              {t("zone.modals.done")}
            </Button>
          </div>
        </div>
      )}
    </Modal>
  );
}
