import { ChartTooltipCard } from "../../../shared/components";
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
  currentLabel = "Current",
  previousLabel = "Previous",
}: ConsumptionTooltipProps) {
  if (!active || !payload || payload.length === 0) {
    return null;
  }

  const point = payload[0]?.payload;
  if (!point) {
    return null;
  }

  return (
    <ChartTooltipCard
      title={point.label}
      rows={[
        {
          label: currentLabel,
          value: `${point.currentKwh.toFixed(2)} kWh`,
          color: "var(--chart-1)",
        },
        {
          label: previousLabel,
          value: `${point.previousKwh.toFixed(2)} kWh`,
          color: "var(--chart-4)",
          dashed: true,
        },
      ]}
    />
  );
}
