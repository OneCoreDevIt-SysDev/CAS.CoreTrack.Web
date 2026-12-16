import { useState } from "react";
import { useDataTable } from "@shared/hooks/useDataTable";
import { useReportCommands } from "@features/trainee-attendance/hooks/useReportCommands";
import { useReportDialogs } from "@features/trainee-attendance/hooks/useReportDialogs";
import { useReportGrants, useReportRowActions } from "@features/trainee-attendance/hooks/useReportRowActions";
import { useReportSelection } from "@features/trainee-attendance/hooks/useReportSelection";
import {
  DEFAULT_REPORT_FILTERS, filterReports, hasReportFilters, reportDepartmentOptions, reportTeamOptions, sanctionOptions,
  serverReportFilter, type ReportFilters,
} from "@features/trainee-attendance/lib/reportFilters";
import { sortRows } from "@features/trainee-attendance/lib/tracker";
import { useEvrReports, useInvalidateEvr } from "@features/trainee-attendance/queries";

const PAGE_SIZE = 10;

/**
 * State and data behind Violation Reports (old ViolationReports.jsx). Status, level, signing state, the created range
 * and "Needs review only" are fetched; search, sanction, department and team filter the loaded rows; sorting and
 * paging happen here too, because GET api/evr/reports answers every scoped row at once. Newest reference first.
 */
export function useViolationReportsPage() {
  const table = useDataTable({ defaultSort: "referenceCode", defaultDirection: "desc", defaultPageSize: PAGE_SIZE });
  const [filters, setFilters] = useState<ReportFilters>(DEFAULT_REPORT_FILTERS);
  const reports = useEvrReports(serverReportFilter(filters));
  const invalidate = useInvalidateEvr();
  const grants = useReportGrants();
  const dialogs = useReportDialogs();
  const commands = useReportCommands();
  const actionsFor = useReportRowActions({ dialogs, commands });

  const rows = reports.data ?? [];
  const visible = filterReports(rows, table.request.search ?? "", filters);
  const sorted = sortRows(visible, table.sortColumn, table.sortDirection);
  const start = (table.page - 1) * table.pageSize;
  const selection = useReportSelection(visible, grants);

  function changeFilters(next: Partial<ReportFilters>) {
    setFilters((current) => {
      const merged = { ...current, ...next };
      // A team of another department would empty the table.
      if ("department" in next && next.department !== current.department) merged.team = null;
      return merged;
    });
    table.onPageChange(1);
  }

  /** Clears every filter and the search, then reloads. */
  function refresh() {
    setFilters(DEFAULT_REPORT_FILTERS);
    table.setSearch("");
    table.onPageChange(1);
    void invalidate();
  }

  return {
    table, reports, filters, changeFilters, refresh, grants, dialogs, actionsFor, selection,
    options: {
      sanctions: sanctionOptions(rows, filters.sanction),
      departments: reportDepartmentOptions(rows, filters.department),
      teams: reportTeamOptions(rows, filters.department, filters.team),
    },
    pageRows: sorted.slice(start, start + table.pageSize),
    total: sorted.length,
    isRefreshing: reports.isFetching && !reports.isLoading,
    emptyMessage: rows.length > 0 || hasReportFilters(filters) ? "No violation reports match these filters." : "No violation reports to show.",
  };
}

export type ViolationReportsPage = ReturnType<typeof useViolationReportsPage>;
