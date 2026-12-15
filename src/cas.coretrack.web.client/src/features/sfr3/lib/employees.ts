/**
 * The Employees tab's search and team filter (old `EmployeesTab.jsx:139-176`). The server sends the FULL ranking and
 * mover lists as well as the sliced ones, so a filter is applied FIRST and the slice after (a team filter ranks within
 * the team instead of intersecting the organisation's top 10). With no filter the server's own slices are used. No
 * band, score or trigger is decided here. Pure: no React.
 */
import type { Sfr3ConsistencyPointDto, Sfr3EmployeeRankDto, Sfr3EmployeesDto, Sfr3WatchlistEntryDto } from "@features/sfr3/types";

/** Old list sizes (`Sfr3DashboardSections.TopPerformerCount`, `MoverCount`). */
export const TOP_PERFORMER_COUNT = 10;
export const MOVER_COUNT = 5;

/**
 * BR-SFR3-003 thresholds, as `Sfr3WatchTriggers` on the server (old WATCHLIST_RED_STREAK / WATCHLIST_DROP). For the
 * hint text and the streak colour only: the server decides who is listed and why.
 */
export const WATCHLIST_RED_STREAK = 2;
export const WATCHLIST_DROP_POINTS = 10;

/** "All teams" in the team filter. */
export const ALL_TEAMS = "all";

export interface EmployeeFilter {
  query: string;
  team: string;
}

export interface FilteredEmployees {
  watchlist: Sfr3WatchlistEntryDto[];
  topPerformers: Sfr3EmployeeRankDto[];
  mostImproved: Sfr3EmployeeRankDto[];
  steepestDeclines: Sfr3EmployeeRankDto[];
  consistencyMap: Sfr3ConsistencyPointDto[];
}

/**
 * True when a row passes the search (name, case-insensitive) and the team filter.
 *
 * @example
 * matchesEmployee({ name: "Ana Reyes", team: "Leasing" }, { query: "rey", team: "all" }) // → true
 */
export function matchesEmployee(row: { name: string; team: string }, filter: EmployeeFilter): boolean {
  const query = filter.query.trim().toLowerCase();
  return (query === "" || row.name.toLowerCase().includes(query)) && (filter.team === ALL_TEAMS || row.team === filter.team);
}

/** The five lists of the tab under a filter: filter first, then slice. */
export function filterEmployees(employees: Sfr3EmployeesDto, filter: EmployeeFilter): FilteredEmployees {
  if (filter.query.trim() === "" && filter.team === ALL_TEAMS) {
    const { watchlist, topPerformers, mostImproved, steepestDeclines, consistencyMap } = employees;
    return { watchlist, topPerformers, mostImproved, steepestDeclines, consistencyMap };
  }
  const keep = <T extends { name: string; team: string }>(rows: readonly T[]) => rows.filter((r) => matchesEmployee(r, filter));
  const movers = keep(employees.movers);
  return {
    watchlist: keep(employees.watchlist),
    topPerformers: keep(employees.ranking).slice(0, TOP_PERFORMER_COUNT),
    mostImproved: movers.filter((m) => (m.delta ?? 0) > 0).slice(0, MOVER_COUNT),
    // The movers are biggest gain first, so the steepest declines are the LAST negatives, reversed.
    steepestDeclines: movers.filter((m) => (m.delta ?? 0) < 0).slice(-MOVER_COUNT).reverse(),
    consistencyMap: keep(employees.consistencyMap),
  };
}
