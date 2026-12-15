import type { Sfr3AggregateRowDto, Sfr3ImportBatchDetailDto, Sfr3MetricRowDto } from "@features/sfr3/types";

/**
 * SFR3 mock fixtures: the CURRENT Scorecard Aggregate and Performance Metric rows the handlers in `sfr3.ts` serve, and
 * the import batches. Shaped to exercise the dashboard: all four bands (a score of exactly 80 is Green, 79.999 Yellow,
 * a row without a score Grey), a watchlist entry with all three triggers, one with the drop only, one Red-now only, a
 * three-period Red streak, a person Red last month with no row this month (not listed), a team with nobody scored in
 * the latest month, and data ending in Oct 2026 so Q4 2026 and the year 2026 are partial ("1 of 3 months",
 * "10 of 12 months"). Names are invented.
 */

/** A stored row as the mock keeps it: the list DTO plus the IsCurrent flag (BR-SFR3-005). */
export type MockAggregate = Sfr3AggregateRowDto & { isCurrent: boolean };
export type MockMetric = Sfr3MetricRowDto & { isCurrent: boolean };

/** Months with data, oldest first. */
const MONTHS = [
  "2025-11", "2025-12", "2026-01", "2026-02", "2026-03", "2026-04",
  "2026-05", "2026-06", "2026-07", "2026-08", "2026-09", "2026-10",
] as const;

interface Person {
  name: string;
  team: string;
  subTeam?: string;
  base: number;
  swing: number;
  /** null = unmatched (no roster match). */
  employeeId: number | null;
  /** First month with a row (index into MONTHS). */
  from?: number;
  /** Month → score (null = a row with no score); `"none"` = no row that month. */
  overrides?: Record<string, number | null | "none">;
}

const PEOPLE: Person[] = [
  // Red now, two Red months running and a drop of 13 (every BR-SFR3-003 trigger).
  { name: "Ana Reyes", team: "Leasing", subTeam: "Leasing A", base: 76, swing: 4, employeeId: 2101, from: 2, overrides: { "2026-08": 72, "2026-09": 58, "2026-10": 45 } },
  { name: "Paolo Garcia", team: "Leasing", subTeam: "Leasing A", base: 86, swing: 3, employeeId: 2102 },
  { name: "Grace Villanueva", team: "Leasing", subTeam: "Leasing B", base: 74, swing: 5, employeeId: 2103 },
  { name: "Mark Bautista", team: "Leasing", subTeam: "Leasing B", base: 68, swing: 6, employeeId: 2104 },
  // Yellow with a drop of 12 (the drop trigger only).
  { name: "Ben Torres", team: "Renewals", base: 79, swing: 3, employeeId: 2201, overrides: { "2026-09": 77, "2026-10": 65 } },
  { name: "Liza Ramos", team: "Renewals", base: 91, swing: 2, employeeId: 2202 },
  { name: "Noel Aquino", team: "Renewals", base: 63, swing: 4, employeeId: 2203 },
  { name: "Jessa Flores", team: "Renewals", base: 82, swing: 4, employeeId: 2204 },
  // A row with no score this month (Grey; never on the watchlist).
  { name: "Eva Santos", team: "Move-In", subTeam: "Day shift", base: 70, swing: 5, employeeId: 2301, overrides: { "2026-10": null } },
  { name: "Ramon Dizon", team: "Move-In", subTeam: "Day shift", base: 77, swing: 4, employeeId: 2302 },
  // Exactly 80 (Green) and 79.999 (Yellow, never rounded up): BR-SFR3-002.
  { name: "Kim Navarro", team: "Move-In", subTeam: "Night shift", base: 81, swing: 2, employeeId: 2303, overrides: { "2026-10": 80 } },
  { name: "Joy Castillo", team: "Move-In", subTeam: "Night shift", base: 78, swing: 2, employeeId: null, from: 4, overrides: { "2026-10": 79.999 } },
  // Red now only (delta -4).
  { name: "Carla Mendoza", team: "Collections", base: 66, swing: 4, employeeId: 2401, overrides: { "2026-09": 61, "2026-10": 57 } },
  { name: "Leo Pascual", team: "Collections", base: 60, swing: 6, employeeId: 2402 },
  { name: "Mia Herrera", team: "Collections", base: 66, swing: 5, employeeId: 2403 },
  { name: "Rico Valdez", team: "Collections", base: 88, swing: 3, employeeId: 2404 },
  // A three-month Red streak.
  { name: "Dan Lim", team: "Support", base: 62, swing: 3, employeeId: 2501, overrides: { "2026-07": 55, "2026-08": 52, "2026-09": 50, "2026-10": 49 } },
  { name: "Tess Morales", team: "Support", base: 71, swing: 4, employeeId: 2502 },
  { name: "Vince Ocampo", team: "Support", base: 84, swing: 3, employeeId: 2503 },
  // Red last month, no row this month: not listed (BR-SFR3-003). Unmatched: two roster rows share the name.
  { name: "Hugo Salazar", team: "Support", base: 64, swing: 4, employeeId: null, overrides: { "2026-09": 54, "2026-10": "none" } },
  // A team with nobody scored in the latest two months (unscored: ranked last, off the bar chart).
  { name: "Faye Cruz", team: "Onboarding", base: 73, swing: 3, employeeId: 2601, from: 5, overrides: { "2026-09": null, "2026-10": null } },
];

function scoreFor(person: Person, monthIndex: number, phase: number): number {
  const raw = person.base + person.swing * Math.sin((monthIndex + phase) * 0.9);
  return Math.round(Math.min(100, Math.max(0, raw)) * 10) / 10;
}

/** The imported Color as the old export wrote it; one deliberate mismatch shows ruling R9 (the band ignores it). */
function colorFor(score: number | null): string | undefined {
  if (score === null) return "Gray";
  return score >= 80 ? "Green" : score >= 60 ? "Yellow" : "Red";
}

let nextAggregateId = 1;
export const AGGREGATES: MockAggregate[] = PEOPLE.flatMap((person, p) =>
  MONTHS.flatMap((month, i) => {
    if (i < (person.from ?? 0)) return [];
    const override = person.overrides?.[month];
    if (override === "none") return [];
    const score = override === undefined ? scoreFor(person, i, p) : override;
    return [{
      id: nextAggregateId++,
      employeeId: person.employeeId ?? undefined,
      systemName: person.name,
      month: `${month}-01`,
      team: person.team,
      subTeam: person.subTeam,
      color: person.name === "Carla Mendoza" && month === "2026-10" ? "Green" : colorFor(score),
      performanceScore: score ?? undefined,
      scorecardCadence: "Monthly",
      importBatchId: 2,
      isCurrent: true,
    }];
  }));

/** Notes KPIs ("Key: value" pairs) for two teams; the other teams report none (Deep Dives' "N of M teams"). */
const NOTES: Record<string, (i: number, p: number) => string> = {
  Leasing: (i, p) => `PPH: ${(11 + ((i + p) % 4) * 0.6).toFixed(1)} | Points: ${28 + ((i * 3 + p) % 7)} | Hours: ${36 + (i % 3)}`,
  Collections: (i, p) => `Win Rate: ${38 + ((i + p) % 6)}% | Calls: ${200 + ((i * 7 + p) % 40)}`,
};

/**
 * People with Performance Metric rows but no Scorecard Aggregate rows: Iris Gomez, last reported in Aug 2026 (Deep Dives
 * lists her as a plain row, `hasScoreHistory` false, "as of Aug 2026"), and an unmatched spelling of Leo Pascual.
 */
const METRIC_ONLY: (Person & { months: readonly string[] })[] = [
  { name: "Iris Gomez", team: "Leasing", subTeam: "Leasing B", base: 70, swing: 3, employeeId: 2105, months: ["2026-06", "2026-07", "2026-08"] },
  // The metrics export spells the name differently from the roster: unmatched (BR-SFR3-004), linkable from the panel.
  { name: "Leo Pascual Jr.", team: "Collections", base: 61, swing: 4, employeeId: null, months: ["2026-09", "2026-10"] },
];

let nextMetricId = 1;
export const METRICS: MockMetric[] = [...PEOPLE.flatMap((person, p) => {
  const notes = NOTES[person.team];
  if (!notes) return [];
  return MONTHS.slice(6).flatMap((month, j) => {
    const i = j + 6;
    const score = scoreFor(person, i, p);
    const monthly: MockMetric = {
      id: nextMetricId++, employeeId: person.employeeId ?? undefined, systemName: person.name, startOfPeriod: `${month}-01`,
      cadence: "Monthly", performanceScore: score, team: person.team, subTeam: person.subTeam, notes: notes(i, p),
      importBatchId: 1, isCurrent: true,
    };
    // One weekly row per person in the latest month, so the list shows both cadences.
    const weekly: MockMetric[] = month === "2026-10" ? [{
      ...monthly, id: nextMetricId++, startOfPeriod: "2026-10-05", cadence: "Weekly", notes: notes(i + 1, p),
    }] : [];
    return [monthly, ...weekly];
  });
}), ...METRIC_ONLY.flatMap((person, p) => person.months.map((month): MockMetric => {
  const i = MONTHS.indexOf(month as (typeof MONTHS)[number]);
  return {
    id: nextMetricId++, employeeId: person.employeeId ?? undefined, systemName: person.name, startOfPeriod: `${month}-01`,
    cadence: "Monthly", performanceScore: scoreFor(person, i, p), team: person.team, subTeam: person.subTeam,
    notes: NOTES[person.team](i, p + 7), importBatchId: 1, isCurrent: true,
  };
}))];

/** A batch as written here, before its issue counts (the server stores at most 1,000 issues plus the counts, R26). */
export type BatchWithoutIssueCounts = Omit<Sfr3ImportBatchDetailDto, "issueCount" | "issueCountsByKind" | "issuesTruncated">;

/** The issue counts the server answers next to the (capped) issue list; the mocks never exceed the cap. */
export function withIssueCounts(batch: BatchWithoutIssueCounts): Sfr3ImportBatchDetailDto {
  const issueCountsByKind: Record<string, number> = {};
  for (const issue of batch.issues) issueCountsByKind[issue.kind] = (issueCountsByKind[issue.kind] ?? 0) + 1;
  return { ...batch, issueCount: batch.issues.length, issueCountsByKind, issuesTruncated: false };
}

/** The two batches the fixtures came from (BR-SFR3-006 counts; RowsRead = imported + rejected). */
export const BATCHES: Sfr3ImportBatchDetailDto[] = ([
  {
    id: 1, importType: "PERFORMANCE_METRICS", fileName: "sfr3_performance_metrics_oct.xlsx",
    rowsRead: METRICS.length + 1, rowsImported: METRICS.length, rowsUpdated: 0,
    rowsUnmatched: METRICS.filter((m) => m.employeeId === undefined).length, rowsRejected: 1,
    importedBy: 1001, importedByName: "Template Developer", importedAt: "2026-11-03T09:14:00",
    issues: [{ row: 14, field: "START_OF_PERIOD", message: "START_OF_PERIOD 'abc' is not a date.", kind: "Rejected" }],
  },
  {
    id: 2, importType: "SCORECARD_AGGREGATES", fileName: "sfr3_scorecard_aggregate_oct.xlsx",
    rowsRead: AGGREGATES.length + 2, rowsImported: AGGREGATES.length, rowsUpdated: 21,
    rowsUnmatched: AGGREGATES.filter((a) => a.employeeId === undefined).length, rowsRejected: 2,
    importedBy: 1001, importedByName: "Template Developer", importedAt: "2026-11-03T09:20:00",
    issues: [
      { row: 7, field: "TEAM", message: "TEAM is required.", kind: "Rejected" },
      { row: 12, field: "NAME", message: "Duplicate in this file: row 40 has the same NAME, MONTH and SCORECARD_CADENCE, so row 40 was imported and this row was not.", kind: "Duplicate" },
      { row: 31, field: "NAME", message: "'Hugo Salazar' matches 2 employees on the active Team Roster, so the row was imported without an employee. Link it from the unmatched list.", kind: "Ambiguous" },
    ],
  },
] satisfies BatchWithoutIssueCounts[]).map(withIssueCounts);

/** An active Team Roster row as the link's pickers list it (ruling R18): the roster team is the Business Unit. */
export interface MockRosterMember { employeeId: number; name: string; team: string }

/** The roster teams' department (the pickers' first step). */
export const ROSTER_DEPARTMENT = { id: 19, name: "SFR3 Operations" } as const;

/** The roster teams (Business Units), with ids. */
export const ROSTER_TEAMS = ["Collections", "Leasing", "Move-In", "Onboarding", "Renewals", "Support"].map((name, i) => ({ id: 501 + i, name }));

/**
 * The active Team Roster: everyone matched above, two people both called Hugo Salazar (why his rows are unmatched), the
 * roster spelling of Joy Castillo's name, and the signed-in mock user (1001), whom the picker never lists (BR-ACC-004).
 */
export const ROSTER: readonly MockRosterMember[] = [
  ...PEOPLE.flatMap((p) => (p.employeeId ? [{ employeeId: p.employeeId, name: p.name, team: p.team }] : [])),
  { employeeId: 2701, name: "Hugo Salazar", team: "Support" },
  { employeeId: 2702, name: "Hugo Salazar", team: "Support" },
  { employeeId: 2703, name: "Joy Castillo-Reyes", team: "Move-In" },
  { employeeId: 1001, name: "Template Developer", team: "Support" },
].filter((member, index, all) => all.findIndex((m) => m.employeeId === member.employeeId) === index);

/** Employees on the active Team Roster that a link may name (BR-SFR3-004); anyone else answers 409. */
export const ROSTER_EMPLOYEE_IDS: ReadonlySet<number> = new Set(ROSTER.map((member) => member.employeeId));
