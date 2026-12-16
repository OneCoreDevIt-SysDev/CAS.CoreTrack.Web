/**
 * The Team Roster's filters, options, search and sort (old TeamRoster.jsx, EmployeeRostersTable.jsx,
 * RosterTeamsTable.jsx). Pure. Both tabs load every row once (GET api/evr/employee-rosters, GET api/evr/roster-teams)
 * and filter here, as the old page did; the matches are the server's `EvrEmployeeRosterFilter` ones.
 */
import type { DropDownDto } from "@shared/types/api.types";
import type { EvrEmployeeRosterDto, EvrRosterTeamDto } from "@features/trainee-attendance/types";

/** The Employees tab's Team filter: a team, only the unassigned employees, or everyone (null). */
export type TeamChoice = number | "unassigned" | null;

export interface EmployeeRosterFilters {
  department: DropDownDto | null;
  team: TeamChoice;
  /** The assignment's own team lead (not the team default), as the server's `TeamLeadId` filter. */
  lead: DropDownDto | null;
}

export const DEFAULT_EMPLOYEE_FILTERS: EmployeeRosterFilters = { department: null, team: null, lead: null };

export const isAssigned = (row: EvrEmployeeRosterDto) => row.employeeRosterId !== null && row.employeeRosterId !== undefined;

function distinct(pairs: { id: number | null | undefined; name: string | null | undefined }[], keep: DropDownDto | null, unnamed: string): DropDownDto[] {
  const byId = new Map<number, string>();
  for (const { id, name } of pairs) if (id) byId.set(id, name || `${unnamed} #${id}`);
  if (keep) byId.set(keep.id, keep.name);
  return [...byId].map(([id, name]) => ({ id, name })).sort((a, b) => a.name.localeCompare(b.name));
}

/** The departments that have employees in the list (old departmentFilterOptions), plus the chosen one. */
export const employeeDepartmentOptions = (rows: readonly EvrEmployeeRosterDto[], chosen: DropDownDto | null) =>
  distinct(rows.map((r) => ({ id: r.departmentId, name: r.departmentName })), chosen, "Department");

/** Only leads actually set on an assignment (old leadFilterOptions), plus the chosen one. */
export const employeeLeadOptions = (rows: readonly EvrEmployeeRosterDto[], chosen: DropDownDto | null) =>
  distinct(rows.map((r) => ({ id: r.teamLeadId, name: r.teamLeadName })), chosen, "Employee");

/** Part of the employee, department, team, team lead (own or effective) or position name, ignoring case. */
function matchesEmployee(row: EvrEmployeeRosterDto, term: string): boolean {
  const needle = term.trim().toLowerCase();
  if (!needle) return true;
  return [row.employeeName, row.departmentName, row.teamName, row.teamLeadName, row.effectiveTeamLeadName, row.position]
    .some((value) => value?.toLowerCase().includes(needle));
}

export function filterEmployees(
  rows: readonly EvrEmployeeRosterDto[], search: string, filters: EmployeeRosterFilters,
): EvrEmployeeRosterDto[] {
  return rows.filter((row) => matchesEmployee(row, search)
    && (!filters.department || row.departmentId === filters.department.id)
    && (filters.team === null || (filters.team === "unassigned" ? !isAssigned(row) : row.teamId === filters.team))
    && (!filters.lead || row.teamLeadId === filters.lead.id));
}

/** Team name, department or default lead contains the term. */
export function filterTeams(teams: readonly EvrRosterTeamDto[], search: string): EvrRosterTeamDto[] {
  const needle = search.trim().toLowerCase();
  if (!needle) return [...teams];
  return teams.filter((team) => [team.teamName, team.departmentName, team.defaultTeamLeadName]
    .some((value) => value?.toLowerCase().includes(needle)));
}

/** Employees tab: column id → the row field it sorts by. The Team lead column sorts by who reaches the employee. */
export const EMPLOYEE_SORT_KEYS: Record<string, keyof EvrEmployeeRosterDto> = {
  employeeName: "employeeName",
  position: "position",
  departmentName: "departmentName",
  teamName: "teamName",
  teamLeadName: "effectiveTeamLeadName",
};

/** Teams tab: column id → the row field it sorts by. */
export const TEAM_SORT_KEYS: Record<string, keyof EvrRosterTeamDto> = {
  teamName: "teamName",
  departmentName: "departmentName",
  defaultTeamLeadName: "defaultTeamLeadName",
  memberCount: "memberCount",
};

/**
 * The picker's options with the current value kept: the server does not re-check an unchanged value, so a lead or
 * department that has since become inactive must stay selectable rather than be cleared on save.
 */
export function withCurrent(options: readonly DropDownDto[] | undefined, id: number | null | undefined, name: string | null | undefined): DropDownDto[] {
  const list = [...(options ?? [])];
  if (id && !list.some((option) => option.id === id)) list.unshift({ id, name: name || `#${id}` });
  return list;
}
