/**
 * The two data tabs (old components/sections/PerformanceMetricSection.jsx and ScorecardAggregateSection.jsx): what
 * differs between them, in one place, so the toolbar, the upload, the history and the unmatched panel are shared.
 * Pure: no React.
 */
import type { Sfr3ImportType, Sfr3RowType } from "@features/sfr3/types";

export interface Sfr3DataKind {
  /** The unmatched list's `type` and the link body's `type`. */
  rowType: Sfr3RowType;
  importType: Sfr3ImportType;
  /** "Performance Metrics", as the tab and the history say it. */
  label: string;
  /** The old upload button and dialog title (Sfr3DashboardTable.jsx:295, ScorecardAggregateTable.jsx:188). */
  uploadLabel: string;
  /** The columns the server reads, required first (Sfr3FileLayout on the server). */
  requiredColumns: readonly string[];
  optionalColumns: readonly string[];
  /** The period column's name in the file and in the unmatched list. */
  periodColumn: string;
  /** The server's default sort (newest period first). */
  defaultSort: string;
}

export const SFR3_DATA_KINDS: Record<Sfr3RowType, Sfr3DataKind> = {
  metrics: {
    rowType: "metrics",
    importType: "PERFORMANCE_METRICS",
    label: "Performance Metrics",
    uploadLabel: "Upload Performance Metric",
    requiredColumns: ["NAME", "START_OF_PERIOD", "CADENCE", "TEAM"],
    optionalColumns: ["PERFORMANCE_SCORE", "SUB_TEAM", "NOTES"],
    periodColumn: "Start Period",
    defaultSort: "StartOfPeriod",
  },
  aggregates: {
    rowType: "aggregates",
    importType: "SCORECARD_AGGREGATES",
    label: "Scorecard Aggregate",
    uploadLabel: "Upload Scorecard Aggregate",
    requiredColumns: ["NAME", "MONTH", "TEAM", "SCORECARD_CADENCE"],
    optionalColumns: ["PERFORMANCE_SCORE", "SUB_TEAM", "COLOR"],
    periodColumn: "Month",
    defaultSort: "Month",
  },
};

/** The import refuses anything but .xlsx (ruling R5); the Sfr3Import file purpose matches. */
export const SFR3_IMPORT_EXTENSIONS = ["xlsx"] as const;

/** Column id → the server's SortableColumns entry (Sfr3RowService MetricOptions). Notes is not sortable there. */
export const METRIC_SORT_KEYS: Record<string, string> = {
  id: "Id",
  employeeId: "EmployeeId",
  systemName: "SystemName",
  startOfPeriod: "StartOfPeriod",
  cadence: "Cadence",
  performanceScore: "PerformanceScore",
  team: "Team",
  subTeam: "SubTeam",
};

/** Column id → the server's SortableColumns entry (Sfr3RowService AggregateOptions). */
export const AGGREGATE_SORT_KEYS: Record<string, string> = {
  id: "Id",
  employeeId: "EmployeeId",
  systemName: "SystemName",
  month: "Month",
  team: "Team",
  subTeam: "SubTeam",
  color: "Color",
  performanceScore: "PerformanceScore",
  scorecardCadence: "ScorecardCadence",
};

/** The old cadence filter's choices (Sfr3DashboardTable.jsx:278-280); the server matches the text exactly. */
export const CADENCE_OPTIONS = ["Weekly", "Monthly"] as const;

export const MONTH_OPTIONS = [
  "January", "February", "March", "April", "May", "June",
  "July", "August", "September", "October", "November", "December",
].map((label, index) => ({ label, value: String(index + 1).padStart(2, "0") }));

/**
 * The old year list: two years either side of this year (ScorecardAggregateTable.jsx:37-38).
 *
 * @example
 * yearOptions(2026) // → ["2024", "2025", "2026", "2027", "2028"]
 */
export function yearOptions(currentYear: number): string[] {
  return Array.from({ length: 5 }, (_, i) => String(currentYear - 2 + i));
}

/** The toolbar filters of a data tab. Empty strings = no filter. */
export interface Sfr3RowFilters {
  /** Performance Metrics: one start-of-period date, `YYYY-MM-DD`. */
  date: string;
  /** Scorecard Aggregate: a year alone, or a month of a year (`01`..`12`, `2026`); a month alone filters nothing. */
  month: string;
  year: string;
  /** Performance Metrics: Weekly or Monthly. */
  cadence: string;
}

export const NO_ROW_FILTERS: Sfr3RowFilters = { date: "", month: "", year: "", cadence: "" };

/**
 * The query-string filters the server takes (`from` / `to` inclusive, `cadence`): one date; the WHOLE chosen month; or a
 * whole year. Ruling R24: a Scorecard Aggregate's MONTH is usually the 1st, but the import keeps the date the file
 * gives, so a row dated 2026-10-31 is October too and the filter must not ask for the 1st only.
 *
 * @example
 * rowFilterParams({ ...NO_ROW_FILTERS, date: "2026-10-05", cadence: "Weekly" }) // → { from: "2026-10-05", to: "2026-10-05", cadence: "Weekly" }
 * rowFilterParams({ ...NO_ROW_FILTERS, month: "10", year: "2026" })             // → { from: "2026-10-01", to: "2026-10-31" }
 * rowFilterParams({ ...NO_ROW_FILTERS, month: "02", year: "2028" })             // → { from: "2028-02-01", to: "2028-02-29" }
 * rowFilterParams({ ...NO_ROW_FILTERS, year: "2026" })                           // → { from: "2026-01-01", to: "2026-12-31" }
 * rowFilterParams({ ...NO_ROW_FILTERS, month: "10" })                           // → {}
 */
export function rowFilterParams(filters: Sfr3RowFilters): { from?: string; to?: string; cadence?: string } {
  const range = filters.date
    ? { from: filters.date, to: filters.date }
    : filters.month && filters.year
      ? monthRange(filters.year, filters.month)
      : filters.year
        ? { from: `${filters.year}-01-01`, to: `${filters.year}-12-31` }
        : {};
  return {
    ...range,
    ...(filters.cadence ? { cadence: filters.cadence } : {}),
  };
}

/**
 * The first and last day of a month (`01`..`12`), as `YYYY-MM-DD`.
 *
 * @example
 * monthRange("2026", "04") // → { from: "2026-04-01", to: "2026-04-30" }
 */
export function monthRange(year: string, month: string): { from: string; to: string } {
  // Day 0 of the next month is the last day of this one (UTC, so no time zone moves it).
  const lastDay = new Date(Date.UTC(Number(year), Number(month), 0)).getUTCDate();
  return { from: `${year}-${month}-01`, to: `${year}-${month}-${String(lastDay).padStart(2, "0")}` };
}

export function hasRowFilters(filters: Sfr3RowFilters): boolean {
  return Object.values(filters).some((value) => value !== "");
}
