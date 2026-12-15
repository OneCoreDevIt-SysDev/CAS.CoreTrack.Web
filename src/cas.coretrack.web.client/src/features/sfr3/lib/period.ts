/**
 * Reporting-period helpers over the server's period list. The server picks the period, the previous period and the
 * coverage; these only look things up. Pure: no React.
 */
import type { Sfr3DashboardDto, Sfr3PeriodLabelDto, Sfr3PeriodOptionDto } from "@features/sfr3/types";

/** The dropdown's order: newest first (the server sends oldest first; old `PeriodFilter.jsx:61`). */
export function periodsNewestFirst(periods: readonly Sfr3PeriodOptionDto[]): Sfr3PeriodOptionDto[] {
  return [...periods].reverse();
}

/** Period key → its labels, for heatmap columns and chart axes. */
export function periodLabelMap(periods: readonly Sfr3PeriodLabelDto[]): ReadonlyMap<string, Sfr3PeriodLabelDto> {
  return new Map(periods.map((p) => [p.key, p]));
}

/**
 * The `period` to send with a new grain: the last month WITH DATA of the period on screen, so the new grain lands on
 * the period holding it (old anchor month, `AnalyticDashboard.jsx:101-105`). Undefined = let the server default.
 *
 * @example
 * anchorForGrainChange({ period: "2026-Q4", periods: [{ key: "2026-Q4", lastMonthWithData: "2026-10", … }], … })
 * // → "2026-10"
 */
export function anchorForGrainChange(dashboard: Pick<Sfr3DashboardDto, "period" | "periods"> | undefined): string | undefined {
  if (!dashboard?.period) return undefined;
  return dashboard.periods.find((p) => p.key === dashboard.period)?.lastMonthWithData;
}
