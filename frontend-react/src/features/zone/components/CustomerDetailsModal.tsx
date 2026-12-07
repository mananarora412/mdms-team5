import { useEffect, useState } from "react";
import { useTranslation } from "react-i18next";
import { ArrowUpRight, Gauge, Mail, Phone } from "lucide-react";
import {
  Button,
  EmptyState,
  Modal,
  Skeleton,
  StatusBadge,
} from "../../../shared/components";
import { formatLocalizedNumber } from "../../../shared/i18n/format";
import { getZoneCustomerMeters } from "../services/zoneUserService";
import type { ZoneCustomerRow } from "../types/user";
import type { ZoneMeter } from "../types/zone";

export interface CustomerDetailsModalProps {
  open: boolean;
  onOpenChange: (open: boolean) => void;
  zoneId: number;
  customer: ZoneCustomerRow | null;
  onViewMeter: (meterId: number) => void;
}

export function CustomerDetailsModal({
  open,
  onOpenChange,
  zoneId,
  customer,
  onViewMeter,
}: CustomerDetailsModalProps) {
  const { t, i18n } = useTranslation();
  const [meters, setMeters] = useState<ZoneMeter[]>([]);
  const [error, setError] = useState<string | null>(null);
  const [settledKey, setSettledKey] = useState<string | null>(null);
  const [reloadTick, setReloadTick] = useState(0);

  const requestKey =
    open && customer ? `${zoneId}-${customer.userId}-${reloadTick}` : null;
  const isLoading = requestKey !== null && settledKey !== requestKey;

  useEffect(() => {
    if (!open || !customer || !requestKey) return;
    let active = true;

    getZoneCustomerMeters(zoneId, customer.userId)
      .then((result) => {
        if (!active) return;
        setMeters(result);
        setError(null);
        setSettledKey(requestKey);
      })
      .catch((err: unknown) => {
        if (!active) return;
        setMeters([]);
        setError(
          err instanceof Error
            ? err.message
            : t("zone.modals.loadAssociatedMetersError"),
        );
        setSettledKey(requestKey);
      });

    return () => {
      active = false;
    };
  }, [open, zoneId, customer, requestKey, t]);

  return (
    <Modal
      open={open}
      onOpenChange={onOpenChange}
      title={customer ? customer.fullName : t("zone.modals.customerDetailsTitle")}
      description={
        customer
          ? t("zone.modals.customerDetailsDesc", { id: customer.userId })
          : undefined
      }
      size="lg"
      footer={
        <Button variant="outline" onClick={() => onOpenChange(false)}>
          {t("common.close")}
        </Button>
      }
    >
      {customer && (
        <div className="space-y-5">
          {/* Customer Identity & Contact */}
          <div className="rounded-xl border border-border bg-surface p-4">
            <div className="flex flex-wrap items-start justify-between gap-3">
              <div className="space-y-1">
                <div className="flex items-center gap-2">
                  <span className="font-mono text-xs text-muted-foreground">
                    {t("zone.modals.idNumber", { id: customer.userId })}
                  </span>
                  <StatusBadge status={customer.status} size="sm" />
                </div>
                <p className="text-base font-semibold text-foreground">
                  {customer.fullName}
                </p>
              </div>
              <div className="text-right">
                <p className="text-[11px] font-medium uppercase tracking-wider text-muted-foreground">
                  {t("zone.modals.assignedMeters")}
                </p>
                <p className="num text-lg font-semibold text-foreground">
                  {formatLocalizedNumber(customer.meterCount, undefined, i18n.language)}
                </p>
              </div>
            </div>

            <div className="mt-4 grid grid-cols-1 gap-3 border-t border-border pt-3 text-xs sm:grid-cols-2">
              <div className="flex items-center gap-2 text-muted-foreground">
                <Mail className="size-3.5 shrink-0" />
                <span className="truncate text-foreground">{customer.email}</span>
              </div>
              <div className="flex items-center gap-2 text-muted-foreground">
                <Phone className="size-3.5 shrink-0" />
                <span className="num text-foreground">{customer.phone}</span>
              </div>
            </div>
          </div>

          {/* Associated Meters */}
          <div className="space-y-2.5">
            <h3 className="text-xs font-semibold uppercase tracking-wider text-muted-foreground">
              {t("zone.modals.associatedMeters")}
            </h3>

            {error && (
              <div className="flex flex-wrap items-center justify-between gap-3 rounded-xl border border-destructive/30 bg-destructive-soft/40 p-3">
                <p className="text-xs text-foreground">{error}</p>
                <Button
                  variant="outline"
                  size="sm"
                  onClick={() => setReloadTick((t) => t + 1)}
                >
                  {t("common.retry")}
                </Button>
              </div>
            )}

            {isLoading ? (
              <div className="space-y-2">
                <Skeleton className="h-16 w-full rounded-xl" />
                <Skeleton className="h-16 w-full rounded-xl" />
              </div>
            ) : !error && meters.length === 0 ? (
              <div className="rounded-xl border border-border">
                <EmptyState
                  icon={Gauge}
                  title={t("zone.modals.noAssociatedMetersTitle")}
                  description={t("zone.modals.noAssociatedMetersDesc")}
                  className="py-6"
                />
              </div>
            ) : (
              <ul className="divide-y divide-border rounded-xl border border-border bg-card">
                {meters.map((meter) => (
                  <li
                    key={meter.meterId}
                    className="flex flex-wrap items-center justify-between gap-3 px-4 py-3"
                  >
                    <div className="min-w-0 space-y-0.5">
                      <div className="flex flex-wrap items-center gap-2">
                        <span className="font-mono text-sm font-medium text-foreground">
                          {meter.meterNumber}
                        </span>
                        <StatusBadge status={meter.status} size="sm" />
                        <span className="text-[11px] text-muted-foreground">
                          {meter.tariffCategory}
                        </span>
                      </div>
                      <p className="truncate text-xs text-muted-foreground">
                        {meter.address}
                      </p>
                    </div>

                    <div className="flex items-center gap-3">
                      <div className="text-right">
                        <p className="text-[11px] text-muted-foreground">
                          {t("meters.lastReading")}
                        </p>
                        <p className="num text-xs font-medium text-foreground">
                          {formatLocalizedNumber(
                            meter.lastReading,
                            { minimumFractionDigits: 2, maximumFractionDigits: 2 },
                            i18n.language,
                          )}{" "}
                          {t("meters.unitKwh")}
                        </p>
                      </div>
                      <Button
                        variant="outline"
                        size="sm"
                        onClick={() => onViewMeter(meter.meterId)}
                      >
                        {t("zone.meterDetails.title")}
                        <ArrowUpRight className="ml-1 size-3.5" />
                      </Button>
                    </div>
                  </li>
                ))}
              </ul>
            )}
          </div>
        </div>
      )}
    </Modal>
  );
}
