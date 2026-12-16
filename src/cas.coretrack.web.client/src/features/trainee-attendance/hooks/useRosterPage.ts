import { useState } from "react";
import { useDataTable } from "@shared/hooks/useDataTable";
import { useRosterAccess } from "@features/trainee-attendance/hooks/useRosterAccess";
import { manilaToday } from "@features/trainee-attendance/lib/dates";
import {
  DEFAULT_ROSTER_FILTERS, rosterServerFilter, searchRoster, type RosterFilters,
} from "@features/trainee-attendance/lib/roster";
import { sortRows } from "@features/trainee-attendance/lib/tracker";
import {
  useEvrRosterDepartments, useEvrRosterList, useEvrRosterTeams, useInvalidateEvr,
} from "@features/trainee-attendance/queries";

const PAGE_SIZE = 25;

/**
 * State and data behind the Roster page (old Roster.jsx): the active operations employees, view only. Department and
 * team go to the server; search, sort (last name first) and paging happen here. Nothing is requested until the
 * caller's evr.roster is confirmed (ruling R27).
 */
export function useRosterPage() {
  const access = useRosterAccess();
  const invalidate = useInvalidateEvr();
  const table = useDataTable({ defaultSort: "sortName", defaultDirection: "asc", defaultPageSize: PAGE_SIZE });
  const [filters, setFilters] = useState<RosterFilters>(DEFAULT_ROSTER_FILTERS);

  const roster = useEvrRosterList(rosterServerFilter(filters), access.canRoster);
  const departments = useEvrRosterDepartments(access.canRoster);
  const teams = useEvrRosterTeams(access.canRoster);

  const visible = searchRoster(roster.data ?? [], table.request.search ?? "");
  const sorted = sortRows(visible, table.sortColumn, table.sortDirection);
  const start = (table.page - 1) * table.pageSize;

  function changeFilters(next: Partial<RosterFilters>) {
    setFilters((current) => ({ ...current, ...next }));
    table.onPageChange(1);
  }

  /** Clears the filters and the search, then reloads. */
  function refresh() {
    setFilters(DEFAULT_ROSTER_FILTERS);
    table.setSearch("");
    table.onPageChange(1);
    void invalidate();
  }

  const filtered = filters.department !== null || filters.team !== null || Boolean(table.search.trim());

  return {
    access, table, roster, filters, changeFilters, refresh,
    departments: departments.data ?? [],
    teams: (teams.data ?? []).map((team) => ({ id: team.teamId, name: team.teamName })),
    pageRows: sorted.slice(start, start + table.pageSize),
    total: sorted.length,
    today: manilaToday(),
    isLoading: access.checking || roster.isLoading,
    isRefreshing: roster.isFetching && !roster.isLoading,
    emptyMessage: roster.isError ? "Nothing to show until the roster loads." : filtered ? "No employees match these filters." : "No active operations employees to show.",
  };
}
