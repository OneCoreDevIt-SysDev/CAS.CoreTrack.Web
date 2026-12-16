import { useState } from "react";
import { useDataTable } from "@shared/hooks/useDataTable";
import { useRosterAccess } from "@features/trainee-attendance/hooks/useRosterAccess";
import {
  DEFAULT_EMPLOYEE_FILTERS, employeeDepartmentOptions, employeeLeadOptions, filterEmployees, filterTeams, isAssigned,
  type EmployeeRosterFilters,
} from "@features/trainee-attendance/lib/teamRoster";
import { sortRows } from "@features/trainee-attendance/lib/tracker";
import { useEvrEmployeeRosters, useEvrRosterTeams, useInvalidateEvr } from "@features/trainee-attendance/queries";
import type { EvrEmployeeRosterDto, EvrRosterTeamDto } from "@features/trainee-attendance/types";

const PAGE_SIZE = 25;

export type TeamRosterTab = "employees" | "teams";

/** A page of rows, sorted and paged here: both lists arrive whole. */
function pageOf<T extends object>(rows: readonly T[], table: ReturnType<typeof useDataTable>) {
  const sorted = sortRows(rows, table.sortColumn, table.sortDirection);
  const start = (table.page - 1) * table.pageSize;
  return { rows: sorted.slice(start, start + table.pageSize), total: sorted.length };
}

/** The Employees tab: every operations employee with their team and lead, unassigned ones included. */
function useEmployeesTab(enabled: boolean, teams: readonly EvrRosterTeamDto[]) {
  const table = useDataTable({ defaultSort: "employeeName", defaultDirection: "asc", defaultPageSize: PAGE_SIZE });
  const [filters, setFilters] = useState<EmployeeRosterFilters>(DEFAULT_EMPLOYEE_FILTERS);
  const query = useEvrEmployeeRosters(enabled);
  const all = query.data ?? [];
  const page = pageOf(filterEmployees(all, table.request.search ?? "", filters), table);
  const filtered = filters.department !== null || filters.team !== null || filters.lead !== null || Boolean(table.search.trim());

  return {
    table, query, filters, ...page,
    changeFilters: (next: Partial<EmployeeRosterFilters>) => { setFilters((current) => ({ ...current, ...next })); table.onPageChange(1); },
    clear: () => { setFilters(DEFAULT_EMPLOYEE_FILTERS); table.setSearch(""); table.onPageChange(1); },
    departments: employeeDepartmentOptions(all, filters.department),
    leads: employeeLeadOptions(all, filters.lead),
    teamOptions: teams.map((team) => ({ id: team.teamId, name: team.teamName })),
    assigned: all.filter(isAssigned).length,
    count: all.length,
    emptyMessage: query.isError ? "Nothing to show until the list loads." : filtered ? "No employees match these filters." : "No operations employees to show.",
  };
}

/** The Teams tab: every active team with its department, default lead and member count. */
function useTeamsTab(enabled: boolean) {
  const table = useDataTable({ defaultSort: "teamName", defaultDirection: "asc", defaultPageSize: PAGE_SIZE });
  const query = useEvrRosterTeams(enabled);
  const all = query.data ?? [];
  const page = pageOf(filterTeams(all, table.request.search ?? ""), table);

  return {
    table, query, all, ...page,
    clear: () => { table.setSearch(""); table.onPageChange(1); },
    emptyMessage: query.isError ? "Nothing to show until the list loads." : table.search.trim() ? "No teams match this search." : "No teams yet. Add one with New team.",
  };
}

/**
 * State behind the Team Roster (old TeamRoster.jsx): the two tabs, and which dialog is open. Nothing is requested until
 * the caller's evr.roster is confirmed (ruling R27); the writes are offered only in a writable view (`access.canWrite`).
 */
export function useTeamRosterPage() {
  const access = useRosterAccess();
  const invalidate = useInvalidateEvr();
  const [tab, setTab] = useState<TeamRosterTab>("employees");
  const teams = useTeamsTab(access.canRoster);
  const employees = useEmployeesTab(access.canRoster, teams.all);
  const [assigning, setAssigning] = useState<EvrEmployeeRosterDto | null>(null);
  const [removing, setRemoving] = useState<EvrEmployeeRosterDto | null>(null);
  /** The team form: `undefined` closed, `null` a new team, a team to edit it. */
  const [editingTeam, setEditingTeam] = useState<EvrRosterTeamDto | null | undefined>(undefined);
  const [deletingTeam, setDeletingTeam] = useState<EvrRosterTeamDto | null>(null);

  /** Clears the active tab's filters and search, then reloads both lists. */
  function refresh() {
    (tab === "employees" ? employees : teams).clear();
    void invalidate();
  }

  return {
    access, tab, setTab, employees, teams, refresh,
    isRefreshing: (employees.query.isFetching && !employees.query.isLoading) || (teams.query.isFetching && !teams.query.isLoading),
    assigning, setAssigning, removing, setRemoving, editingTeam, setEditingTeam, deletingTeam, setDeletingTeam,
  };
}

export type TeamRosterPage = ReturnType<typeof useTeamRosterPage>;
export type EmployeesTab = TeamRosterPage["employees"];
export type TeamsTab = TeamRosterPage["teams"];
