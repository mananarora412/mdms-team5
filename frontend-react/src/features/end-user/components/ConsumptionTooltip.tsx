import { useTranslation } from "react-i18next";

import { ChartTooltipCard } from "../../../shared/components";
import { formatLocalizedNumber } from "../../../shared/i18n/format";
import type { ConsumptionPoint } from "../types/endUser";

interface ConsumptionTooltipProps {
  active?: boolean;
  payload?: Array<{
    payload?: ConsumptionPoint;
  }>;
  currentLabel?: string;
  previousLabel?: string;
}

/** Shared Recharts tooltip for end-user consumption charts using ChartTooltipCard. */
export function ConsumptionTooltip({
  active,
  payload,
  currentLabel,
  previousLabel,
}: ConsumptionTooltipProps) {
  const { t, i18n } = useTranslation();
  if (!active || !payload || payload.length === 0) {
    return null;
  }

  const point = payload[0]?.payload;
  if (!point) {
    return null;
  }

  const unit = t("meters.unitKwh");

  return (
    <ChartTooltipCard
      title={point.label}
      rows={[
        {
          label: currentLabel ?? t("common.current"),
          value: `${formatLocalizedNumber(point.currentKwh, { minimumFractionDigits: 2, maximumFractionDigits: 2 }, i18n.language)} ${unit}`,
          color: "var(--chart-1)",
        },
        {
          label: previousLabel ?? t("common.previous"),
          value: `${formatLocalizedNumber(point.previousKwh, { minimumFractionDigits: 2, maximumFractionDigits: 2 }, i18n.language)} ${unit}`,
          color: "var(--chart-4)",
          dashed: true,
        },
      ]}
    />
  );
}
