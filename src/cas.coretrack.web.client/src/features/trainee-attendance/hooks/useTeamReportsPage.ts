import { useState } from "react";
import { useDataTable } from "@shared/hooks/useDataTable";
import { usePermission } from "@shared/hooks/usePermission";
import { useIsReadOnlyView } from "@shared/coretrack/lib/readOnlyView";
import { useTeamDialogs } from "@features/trainee-attendance/hooks/useTeamDialogs";
import { useTeamRowActions } from "@features/trainee-attendance/hooks/useTeamRowActions";
import { useTeamSelection } from "@features/trainee-attendance/hooks/useTeamSelection";
import { EVR_PERMISSIONS } from "@features/trainee-attendance/lib/permissions";
import type { ReportStatusChoice } from "@features/trainee-attendance/lib/reportFilters";
import { filterTeamReports, isTeamActionable, serverTeamFilter, type TeamView } from "@features/trainee-attendance/lib/teamReports";
import { sortRows } from "@features/trainee-attendance/lib/tracker";
import { useEvrTeamReports, useInvalidateEvr } from "@features/trainee-attendance/queries";

const PAGE_SIZE = 10;

/**
 * State and data behind Team Violation Reports (old TeamViolationReports.jsx). The status goes to the server (no status
 * hides Cancelled, ruling R11); the quick views, search, sort and paging work on the loaded rows, newest first.
 *
 * Grants are read from the token (`<Can>`) and the view, not from GET api/evr/trainees/permissions: that read needs
 * evr.view, which a team lead may not hold. The server's per-row `canSign` / `canCancel` decide which row offers what.
 */
export function useTeamReportsPage() {
  const table = useDataTable({ defaultSort: "createdAt", defaultDirection: "desc", defaultPageSize: PAGE_SIZE });
  const [status, setStatus] = useState<ReportStatusChoice>("Open");
  const [view, setView] = useState<TeamView>("all");
  const reports = useEvrTeamReports(serverTeamFilter(status));
  const invalidate = useInvalidateEvr();
  const { has } = usePermission();
  const readOnly = useIsReadOnlyView();
  const dialogs = useTeamDialogs();
  const actionsFor = useTeamRowActions(dialogs);

  const canWrite = has(EVR_PERMISSIONS.team) && !readOnly;
  const rows = reports.data ?? [];
  const visible = filterTeamReports(rows, view, table.request.search ?? "");
  const sorted = sortRows(visible, table.sortColumn, table.sortDirection);
  const start = (table.page - 1) * table.pageSize;
  const selection = useTeamSelection(visible);

  return {
    table, reports, status, view, dialogs, actionsFor, selection, rows,
    canView: has(EVR_PERMISSIONS.view),
    /** Selection mode only for a writable view with something a bulk action applies to. */
    canSelect: canWrite && rows.some(isTeamActionable),
    canSign: canWrite,
    changeStatus: (next: ReportStatusChoice) => { setStatus(next); table.onPageChange(1); },
    changeView: (next: TeamView) => { setView(next); table.onPageChange(1); },
    /** Clears the status, the quick view and the search, then reloads. */
    refresh: () => {
      setStatus("Open");
      setView("all");
      table.setSearch("");
      table.onPageChange(1);
      void invalidate();
    },
    pageRows: sorted.slice(start, start + table.pageSize),
    total: sorted.length,
    isRefreshing: reports.isFetching && !reports.isLoading,
    emptyMessage: reports.isError ? "Nothing to show until the team's EVRs load."
      : rows.length > 0 || status !== "Open" ? "No EVRs match these filters." : "No EVRs for your team yet.",
  };
}

export type TeamReportsPage = ReturnType<typeof useTeamReportsPage>;
