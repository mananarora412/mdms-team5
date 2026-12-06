import { Flame } from "lucide-react";
import { useState, type CSSProperties } from "react";
import { useTranslation } from "react-i18next";

import {
  ChartCard,
  EmptyState,
  Skeleton,
  TimeRangeToggle,
} from "../../../shared/components";
import type {
  EnterpriseHeatmapCellDto,
  EnterpriseHeatmapColumnDto,
  EnterpriseHeatmapDto,
} from "../services/enterpriseDashboardService";

export type HeatmapPeriod = "Month" | "Year";

export interface EnterpriseConsumptionHeatmapProps {
  period: HeatmapPeriod;
  onPeriodChange: (period: HeatmapPeriod) => void;
  heatmap: EnterpriseHeatmapDto | null;
  loading?: boolean;
  error?: string | null;
}

interface HoveredCellState {
  zoneName: string;
  columnLabel: string;
  cell: EnterpriseHeatmapCellDto;
}

const NUMBER_FORMATTER = new Intl.NumberFormat("en-IN", {
  minimumFractionDigits: 2,
  maximumFractionDigits: 2,
});

function getCellStyle(
  cell: EnterpriseHeatmapCellDto,
  maxKwh: number,
): CSSProperties {
  if (cell.state === "future") {
    return {
      backgroundColor: "var(--muted)",
      opacity: 0.42,
      borderStyle: "dashed",
      borderColor: "var(--border)",
    };
  }

  if (cell.state === "missing") {
    return {
      backgroundImage:
        "repeating-linear-gradient(135deg, transparent, transparent 4px, color-mix(in srgb, var(--muted-foreground) 14%, transparent) 4px, color-mix(in srgb, var(--muted-foreground) 14%, transparent) 8px)",
      backgroundColor: "var(--surface)",
      borderColor: "var(--border)",
    };
  }

  if (cell.state === "zero" || (cell.consumptionKwh ?? 0) <= 0 || maxKwh <= 0) {
    return {
      backgroundColor: "var(--surface)",
      borderColor: "var(--border)",
    };
  }

  const ratio = Math.max(0.08, Math.min(1, (cell.consumptionKwh ?? 0) / maxKwh));
  const bgMix = Math.round(14 + ratio * 78);
  const borderMix = Math.round(28 + ratio * 65);

  return {
    backgroundColor: `color-mix(in srgb, var(--primary) ${bgMix}%, var(--card))`,
    borderColor: `color-mix(in srgb, var(--primary) ${borderMix}%, var(--border))`,
  };
}

function formatCellTooltipText(
  cell: EnterpriseHeatmapCellDto,
  unit: string,
  t: (key: string) => string,
): string {
  switch (cell.state) {
    case "future":
      return t("heatmap.futurePeriod");
    case "missing":
      return t("heatmap.missingData");
    case "zero":
      return `0.00 ${unit} (${t("heatmap.zeroConsumption")})`;
    case "data":
      return `${NUMBER_FORMATTER.format(cell.consumptionKwh ?? 0)} ${unit}`;
  }
}

export function EnterpriseConsumptionHeatmap({
  period,
  onPeriodChange,
  heatmap,
  loading = false,
  error = null,
}: EnterpriseConsumptionHeatmapProps) {
  const { t } = useTranslation();
  const [hovered, setHovered] = useState<HoveredCellState | null>(null);

  const columns: EnterpriseHeatmapColumnDto[] = heatmap?.columns ?? [];
  const rows = heatmap?.rows ?? [];
  const unit = heatmap?.unit ?? "kWh";
  const maxKwh = heatmap?.maxConsumptionKwh ?? 0;

  const description = heatmap?.periodLabel
    ? `${t("heatmap.descriptionEmpty")} · ${heatmap.periodLabel}`
    : t("heatmap.descriptionEmpty");

  return (
    <ChartCard
      title={t("heatmap.title")}
      description={description}
      controls={
        <TimeRangeToggle<HeatmapPeriod>
          options={["Month", "Year"]}
          value={period}
          onChange={onPeriodChange}
          label={t("common.period")}
        />
      }
    >
      {loading ? (
        <div className="space-y-3">
          <Skeleton className="h-44 w-full rounded-xl" />
          <Skeleton className="h-5 w-64 rounded" />
        </div>
      ) : error ? (
        <EmptyState
          icon={Flame}
          title={t("common.errorTitle")}
          description={error}
        />
      ) : rows.length === 0 || columns.length === 0 || !heatmap?.hasData ? (
        <EmptyState
          icon={Flame}
          title={t("heatmap.noDataTitle")}
          description={t("heatmap.noDataDesc")}
        />
      ) : (
        <div className="space-y-3">
          <div className="flex min-h-[28px] flex-wrap items-center justify-between gap-2 rounded-lg border border-border bg-surface/60 px-3 py-1.5 text-xs">
            {hovered ? (
              <>
                <span className="font-medium text-foreground">
                  {hovered.zoneName} ·{" "}
                  <span className="text-muted-foreground">
                    {hovered.columnLabel}
                  </span>
                </span>
                <span className="num font-semibold text-foreground">
                  {formatCellTooltipText(hovered.cell, unit, t)}
                </span>
              </>
            ) : (
              <span className="text-muted-foreground">
                {t("heatmap.hoverHint")}
              </span>
            )}
          </div>

          <div className="flex items-start gap-2">
            <div className="w-[128px] shrink-0 space-y-1 sm:w-[144px]">
              <div className="flex h-6 items-center pr-2 text-[11px] font-medium uppercase tracking-wider text-muted-foreground">
                {t("common.zone")}
              </div>
              {rows.map((row) => (
                <div
                  key={row.zoneId}
                  className="flex h-7 items-center pr-2"
                  title={`${row.zoneName} (${NUMBER_FORMATTER.format(row.totalConsumptionKwh)} ${unit})`}
                >
                  <span className="truncate text-[12.5px] font-medium text-foreground">
                    {row.zoneName}
                  </span>
                </div>
              ))}
            </div>

            <div className="min-w-0 flex-1 overflow-x-auto pb-1">
              <div
                role="grid"
                aria-label={t("heatmap.title")}
                className="grid items-center gap-1"
                style={{
                  gridTemplateColumns: `repeat(${columns.length}, minmax(${period === "Month" ? "26px" : "46px"}, 1fr))`,
                }}
              >
                {columns.map((col) => (
                  <div
                    key={col.key}
                    title={col.fullLabel}
                    className={`flex h-6 items-center justify-center text-[11px] font-medium ${
                      col.isFuture
                        ? "text-muted-foreground/50"
                        : "text-muted-foreground"
                    }`}
                  >
                    {col.label}
                  </div>
                ))}

                {rows.map((row) =>
                  row.cells.map((cell, idx) => {
                    const col = columns[idx];
                    const tooltipLabel = `${row.zoneName} — ${col?.fullLabel ?? cell.columnKey}: ${formatCellTooltipText(cell, unit, t)}`;
                    return (
                      <button
                        key={`${row.zoneId}-${cell.columnKey}`}
                        type="button"
                        aria-label={tooltipLabel}
                        title={tooltipLabel}
                        onMouseEnter={() =>
                          setHovered({
                            zoneName: row.zoneName,
                            columnLabel: col?.fullLabel ?? cell.columnKey,
                            cell,
                          })
                        }
                        onFocus={() =>
                          setHovered({
                            zoneName: row.zoneName,
                            columnLabel: col?.fullLabel ?? cell.columnKey,
                            cell,
                          })
                        }
                        onMouseLeave={() => setHovered(null)}
                        onBlur={() => setHovered(null)}
                        className="h-7 w-full cursor-default rounded-[5px] border transition-transform duration-100 hover:z-10 hover:scale-105 focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-ring"
                        style={getCellStyle(cell, maxKwh)}
                      />
                    );
                  }),
                )}
              </div>
            </div>
          </div>

          <div className="flex flex-wrap items-center justify-between gap-3 border-t border-border pt-3 text-[11.5px] text-muted-foreground">
            <div className="flex flex-wrap items-center gap-3">
              <div className="flex items-center gap-1.5">
                <span className="num">0 {unit}</span>
                <div
                  className="h-2.5 w-28 rounded-full border border-border"
                  style={{
                    background:
                      "linear-gradient(90deg, color-mix(in srgb, var(--primary) 14%, var(--card)) 0%, color-mix(in srgb, var(--primary) 55%, var(--card)) 50%, color-mix(in srgb, var(--primary) 92%, var(--card)) 100%)",
                  }}
                  aria-hidden="true"
                />
                <span className="num">
                  {NUMBER_FORMATTER.format(maxKwh)} {unit}
                </span>
              </div>
            </div>

            <div className="flex flex-wrap items-center gap-3">
              <span className="inline-flex items-center gap-1.5">
                <span
                  className="inline-block size-3 rounded-[3px] border border-border bg-surface"
                  aria-hidden="true"
                />
                {t("heatmap.zeroConsumption")}
              </span>
              <span className="inline-flex items-center gap-1.5">
                <span
                  className="inline-block size-3 rounded-[3px] border border-border"
                  style={{
                    backgroundImage:
                      "repeating-linear-gradient(135deg, transparent, transparent 2px, color-mix(in srgb, var(--muted-foreground) 25%, transparent) 2px, color-mix(in srgb, var(--muted-foreground) 25%, transparent) 4px)",
                    backgroundColor: "var(--surface)",
                  }}
                  aria-hidden="true"
                />
                {t("heatmap.missingData")}
              </span>
              <span className="inline-flex items-center gap-1.5">
                <span
                  className="inline-block size-3 rounded-[3px] border border-dashed border-border bg-muted opacity-45"
                  aria-hidden="true"
                />
                {t("heatmap.futurePeriod")}
              </span>
            </div>
          </div>
        </div>
      )}
    </ChartCard>
  );
}
