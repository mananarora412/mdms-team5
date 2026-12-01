import { ChartTooltipCard } from "../../../shared/components";
import type { TooltipContentProps } from "recharts";

type EnterpriseConsumptionTooltipProps = Partial<
  Pick<TooltipContentProps, "active" | "payload" | "label">
>;

/** Tooltip for the enterprise dashboard's current and previous consumption chart. */
export function EnterpriseConsumptionTooltip({
  active,
  payload,
  label,
}: EnterpriseConsumptionTooltipProps) {
  if (!active || !payload?.length) return null;

  const current = Number(
    payload.find((item) => item.dataKey === "current")?.value ?? 0,
  );
  const previous = Number(
    payload.find((item) => item.dataKey === "previous")?.value ?? 0,
  );
  const change = previous ? ((current - previous) / previous) * 100 : 0;

  return (
    <ChartTooltipCard
      title={String(label)}
      rows={[
        {
          label: "This period",
          value: `${current} kWh`,
          color: "var(--chart-2)",
        },
        {
          label: "Previous",
          value: `${previous} kWh`,
          color: "var(--chart-5)",
        },
        {
          label: "Change",
          value: `${change >= 0 ? "+" : ""}${change.toFixed(1)}%`,
          color: "transparent",
        },
      ]}
    />
  );
}
