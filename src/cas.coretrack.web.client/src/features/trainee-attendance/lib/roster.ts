/**
 * The Roster page's filters, search and text (old Roster.jsx / RosterTable.jsx). Pure.
 *
 * Department (HRIS) and team (Team Roster) go to the server (`EvrRosterFilter`); the search is applied here on name or
 * EID, the same match the server makes, so typing never waits on a request.
 */
import type { DropDownDto } from "@shared/types/api.types";
import { shortDate } from "@features/trainee-attendance/lib/format";
import type { EvrRosterFilter, EvrRosterRowDto } from "@features/trainee-attendance/types";

export interface RosterFilters {
  department: DropDownDto | null;
  team: DropDownDto | null;
}

export const DEFAULT_ROSTER_FILTERS: RosterFilters = { department: null, team: null };

export function rosterServerFilter(filters: RosterFilters): EvrRosterFilter {
  return { departmentId: filters.department?.id, teamId: filters.team?.id };
}

/** Name or EID contains the term, ignoring case. */
export function searchRoster(rows: readonly EvrRosterRowDto[], term: string): EvrRosterRowDto[] {
  const needle = term.trim().toLowerCase();
  return needle ? rows.filter((row) => [row.name, row.eid].some((value) => value?.toLowerCase().includes(needle))) : [...rows];
}

/**
 * HRIS Recruitment sets the hire date plus six months for a probationary hire, so a future date is only expected (old
 * RosterTable). The server already hides placeholder dates.
 *
 * @example regularizationText("2027-01-15", "2026-12-16") // → "01/15/2027 (expected)"
 */
export function regularizationText(value: string | null | undefined, today: string): string {
  if (!value) return "—";
  return value > today ? `${shortDate(value)} (expected)` : shortDate(value);
}

/** Column id → the row field it sorts by. Name sorts by "Last, First", as the server orders the list. */
export const ROSTER_SORT_KEYS: Record<string, keyof EvrRosterRowDto> = {
  eid: "eid",
  name: "sortName",
  position: "position",
  departmentName: "departmentName",
  teamName: "teamName",
  dateHired: "dateHired",
  regularizationDate: "regularizationDate",
};
