/**
 * Look-ups for the Trends and Deep Dives tabs over the server's `trends` and `deepDives` sections. They pick, join and
 * align what the server sent; no score, band, average or KPI is computed here (BR-SFR3-002, ruling R14). Pure: no
 * React.
 */
import type {
  Sfr3CohortDto,
  Sfr3KpiSeriesDto,
  Sfr3KpiTeamDto,
  Sfr3PeriodComparisonDto,
  Sfr3PeriodLabelDto,
  Sfr3TeamCardDto,
  Sfr3TeamTrajectoryDto,
  Sfr3TrendsDto,
} from "@features/sfr3/types";

/**
 * The team a picker shows: the user's choice while it still exists, else the server's default, else the first option
 * (a data refresh can drop a team; old `TrendsTab.jsx:149-151`, `DeepDivesTab.jsx:67`).
 *
 * @example
 * pickTeam(["Leasing", "Support"], "Gone", "Support") // → "Support"
 * pickTeam(["Leasing", "Support"], undefined)         // → "Leasing"
 */
export function pickTeam(teams: readonly string[], chosen: string | undefined, fallback?: string): string | undefined {
  if (chosen !== undefined && teams.includes(chosen)) return chosen;
  if (fallback !== undefined && teams.includes(fallback)) return fallback;
  return teams[0];
}

/** The Red-streak cohort of a team (the server's member order: selected-period score, highest first, unscored last). */
export function cohortOf(trends: Sfr3TrendsDto, team: string | undefined): Sfr3CohortDto | undefined {
  return trends.cohorts.find((c) => c.team === team);
}

/**
 * The trajectories with the highlighted team LAST, so its line is drawn on top of the others.
 *
 * @example
 * highlightLast([{ team: "A" }, { team: "B" }, { team: "C" }], "A").map((t) => t.team) // → ["B", "C", "A"]
 */
export function highlightLast<T extends Pick<Sfr3TeamTrajectoryDto, "team">>(rows: readonly T[], team: string | undefined): T[] {
  return [...rows.filter((r) => r.team !== team), ...rows.filter((r) => r.team === team)];
}

export interface ComparisonRow {
  team: string;
  previous?: number;
  current?: number;
  /** The server's team delta (`teams.teams[].delta`, average now minus the previous period's); absent when either is. */
  delta?: number;
}

/**
 * The period-over-period rows in the server's (alphabetical) order, each with the team's delta from the Teams section
 * (same two periods), so the client never subtracts averages itself.
 */
export function comparisonRows(comparison: Sfr3PeriodComparisonDto, cards: readonly Sfr3TeamCardDto[]): ComparisonRow[] {
  const deltas = new Map(cards.map((c) => [c.team, c.delta]));
  return comparison.teams.map((t) => ({ team: t.team, previous: t.previousAverage, current: t.average, delta: deltas.get(t.team) }));
}

/**
 * A KPI's values aligned to the team's periods; a period the KPI was not reported in is a gap (undefined), never 0.
 *
 * @example
 * kpiValues({ label: "PPH", points: [{ period: "2026-06", value: 12 }] }, [{ key: "2026-05" }, { key: "2026-06" }])
 * // → [undefined, 12]
 */
export function kpiValues(series: Pick<Sfr3KpiSeriesDto, "points"> | undefined, periods: readonly Pick<Sfr3PeriodLabelDto, "key">[]): (number | undefined)[] {
  const byPeriod = new Map((series?.points ?? []).map((p) => [p.period, p.value]));
  return periods.map((p) => byPeriod.get(p.key));
}

/** The team's primary KPI series (the server lists it first). */
export function primaryKpi(team: Sfr3KpiTeamDto): Sfr3KpiSeriesDto | undefined {
  return team.kpis.find((k) => k.label === team.primaryKpi);
}

/** The team's latest metric period: members shown at an older one get its label beside their name. */
export function latestKpiPeriod(team: Sfr3KpiTeamDto): string | undefined {
  return team.periods[team.periods.length - 1]?.key;
}
