import { useState } from "react";
import { useDataTable } from "@shared/hooks/useDataTable";
import { useEvrAccess } from "@features/trainee-attendance/hooks/useEvrAccess";
import { levelCounts } from "@features/trainee-attendance/lib/levels";
import { EVR_PERMISSIONS } from "@features/trainee-attendance/lib/permissions";
import {
  DEFAULT_TRACKER_FILTERS, departmentOptions, filterRows, serverFilter, sortRows, teamOptions, type TrackerFilters,
} from "@features/trainee-attendance/lib/tracker";
import { useActiveEvrRuleSet, useEvrTracker, useInvalidateEvr } from "@features/trainee-attendance/queries";
import type { EvrTraineeRowDto } from "@features/trainee-attendance/types";

const PAGE_SIZE = 10;

/**
 * State and data behind the Attendance Tracker (old TraineeTracker.jsx). Status, stage and the start range are
 * fetched; search, department, team and the level tile filter the loaded rows; sorting and paging happen here too,
 * because GET api/evr/trainees answers every scoped row at once. The tiles count what the search and the department /
 * team filters leave, before the tile itself narrows the table (clicking the active tile clears it).
 */
export function useTrackerPage() {
  const access = useEvrAccess();
  const invalidate = useInvalidateEvr();
  const table = useDataTable({ defaultSort: "employeeName", defaultDirection: "asc", defaultPageSize: PAGE_SIZE });
  const [filters, setFilters] = useState<TrackerFilters>(DEFAULT_TRACKER_FILTERS);
  const [level, setLevel] = useState<number | null>(null);
  const [adding, setAdding] = useState(false);
  const [running, setRunning] = useState(false);
  const [removing, setRemoving] = useState<EvrTraineeRowDto | null>(null);

  const tracker = useEvrTracker(serverFilter(filters));
  const canDetect = access.can(EVR_PERMISSIONS.detect);
  // Warm the active rule set for Run detection, so the dialog opens with its settled range at once.
  useActiveEvrRuleSet(canDetect);

  const rows = tracker.data?.rows ?? [];
  const searched = filterRows(rows, table.request.search ?? "", filters);
  const tiles = levelCounts(searched, (tracker.data?.levelTiles ?? []).map((tile) => tile.level));
  const visible = level === null ? searched : searched.filter((row) => (row.currentLevel ?? 0) === level);
  const sorted = sortRows(visible, table.sortColumn, table.sortDirection);
  const start = (table.page - 1) * table.pageSize;

  function changeFilters(next: Partial<TrackerFilters>) {
    setFilters((current) => {
      const merged = { ...current, ...next };
      // A team of another department would empty the table.
      if ("department" in next && next.department?.id !== current.department?.id) merged.team = null;
      return merged;
    });
    table.onPageChange(1);
  }

  function selectLevel(next: number) {
    setLevel((current) => (current === next ? null : next));
    table.onPageChange(1);
  }

  /** Clears every filter, the tile and the search, then reloads. */
  function refresh() {
    setFilters(DEFAULT_TRACKER_FILTERS);
    setLevel(null);
    table.setSearch("");
    table.onPageChange(1);
    void invalidate();
  }

  return {
    access, table, tracker, filters, changeFilters, refresh, level, selectLevel, tiles,
    departments: departmentOptions(rows, filters.department),
    teams: teamOptions(rows, filters.department, filters.team),
    pageRows: sorted.slice(start, start + table.pageSize),
    total: sorted.length,
    isRefreshing: tracker.isFetching && !tracker.isLoading,
    canAdd: access.can(EVR_PERMISSIONS.enrol),
    canDetect,
    canRoster: access.can(EVR_PERMISSIONS.roster, { write: false }),
    adding, setAdding, running, setRunning, removing, setRemoving,
  };
}

export type TrackerPage = ReturnType<typeof useTrackerPage>;
