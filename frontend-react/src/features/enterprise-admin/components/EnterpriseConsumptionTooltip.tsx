import { useTranslation } from "react-i18next";
import type { TooltipContentProps } from "recharts";

import { ChartTooltipCard } from "../../../shared/components";
import { formatLocalizedNumber } from "../../../shared/i18n/format";

type EnterpriseConsumptionTooltipProps = Partial<
  Pick<TooltipContentProps, "active" | "payload" | "label">
> & {
  periodLabel?: string;
};

/** Tooltip for the enterprise dashboard's current and previous consumption chart. */
export function EnterpriseConsumptionTooltip({
  active,
  payload,
  label,
  periodLabel,
}: EnterpriseConsumptionTooltipProps) {
  const { t, i18n } = useTranslation();
  if (!active || !payload?.length) return null;

  const current = Number(
    payload.find((item) => item.dataKey === "current")?.value ?? 0,
  );
  const previous = Number(
    payload.find((item) => item.dataKey === "previous")?.value ?? 0,
  );
  const change = previous ? ((current - previous) / previous) * 100 : 0;
  const unit = t("meters.unitKwh");

  return (
    <ChartTooltipCard
      title={String(label)}
      rows={[
        {
          label: t("enterprise.dashboard.thisPeriod", {
            period: periodLabel ?? t("common.month").toLowerCase(),
          }),
          value: `${formatLocalizedNumber(current, undefined, i18n.language)} ${unit}`,
          color: "var(--chart-2)",
        },
        {
          label: t("common.previous"),
          value: `${formatLocalizedNumber(previous, undefined, i18n.language)} ${unit}`,
          color: "var(--chart-5)",
        },
        {
          label: t("enterprise.dashboard.change"),
          value: `${change >= 0 ? "+" : ""}${formatLocalizedNumber(change, { minimumFractionDigits: 1, maximumFractionDigits: 1 }, i18n.language)}%`,
          color: "transparent",
        },
      ]}
    />
  );
}
