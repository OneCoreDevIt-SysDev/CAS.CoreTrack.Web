/**
 * Violation Reports' filters, options, search and sort (old ViolationReports.jsx). Pure.
 *
 * Status, level, signing state, the created range and "Needs review only" go to the server (`EvrReportFilter`).
 * Search, sanction, department and team are applied here, over the rows the server already scoped: ruling R27 keeps
 * DL/STL/TL off the roster endpoints, so the department and team options come from the loaded rows (the department
 * and team frozen on each EVR), as the Tracker's do. GET api/evr/reports answers every scoped row at once.
 */
import type {
  EvrReportFilter, EvrReportRowDto, EvrReportStatusFilter, EvrSigningState,
} from "@features/trainee-attendance/types";

/** "Open" = no `status` on the request: every status but Cancelled (ruling R11). */
export type ReportStatusChoice = "Open" | EvrReportStatusFilter;

export interface ReportFilters {
  status: ReportStatusChoice;
  level: number | null;
  signingState: EvrSigningState | null;
  /** Created date range, `yyyy-MM-dd` or "". */
  from: string;
  to: string;
  needsReview: boolean;
  sanction: string | null;
  department: string | null;
  team: string | null;
}

export const DEFAULT_REPORT_FILTERS: ReportFilters = {
  status: "Open", level: null, signingState: null, from: "", to: "", needsReview: false, sanction: null, department: null, team: null,
};

/** Cancelled EVRs stay out of the default list; "Cancelled" or "All statuses" shows them (ruling R11). */
export const REPORT_STATUS_OPTIONS: readonly { value: ReportStatusChoice; label: string }[] = [
  { value: "Open", label: "All but cancelled" },
  { value: "Draft Ready", label: "Draft Ready" },
  { value: "Approved", label: "Approved" },
  { value: "Issued", label: "Issued" },
  { value: "Signed", label: "Signed" },
  { value: "Cancelled", label: "Cancelled" },
  { value: "All", label: "All statuses" },
];

export const REPORT_LEVEL_OPTIONS = [1, 2, 3, 4] as const;

export const SIGNING_STATE_OPTIONS: readonly EvrSigningState[] = ["Not sent", "Awaiting head", "Awaiting trainee", "Signed"];

/** The part of the filters the server applies. */
export function serverReportFilter(filters: ReportFilters): EvrReportFilter {
  return {
    status: filters.status === "Open" ? undefined : filters.status,
    level: filters.level ?? undefined,
    signingState: filters.signingState ?? undefined,
    from: filters.from || undefined,
    to: filters.to || undefined,
    needsReview: filters.needsReview || undefined,
  };
}

/** True when anything but the defaults is filtered. */
export function hasReportFilters(filters: ReportFilters): boolean {
  return (Object.keys(DEFAULT_REPORT_FILTERS) as (keyof ReportFilters)[])
    .some((key) => filters[key] !== DEFAULT_REPORT_FILTERS[key]);
}

function names(values: readonly (string | null | undefined)[], chosen: string | null): string[] {
  const set = new Set(values.filter((v): v is string => Boolean(v)));
  if (chosen) set.add(chosen);
  return [...set].sort((a, b) => a.localeCompare(b));
}

/** The sanctions on the loaded EVRs (overrides included), plus the chosen one. */
export const sanctionOptions = (rows: readonly EvrReportRowDto[], chosen: string | null) =>
  names(rows.map((r) => r.effectiveSanction), chosen);

/** The departments on the loaded EVRs, plus the chosen one. */
export const reportDepartmentOptions = (rows: readonly EvrReportRowDto[], chosen: string | null) =>
  names(rows.map((r) => r.departmentName), chosen);

/** The teams on the loaded EVRs (of the chosen department, when one is), plus the chosen team. */
export function reportTeamOptions(rows: readonly EvrReportRowDto[], department: string | null, chosen: string | null): string[] {
  const inDepartment = department ? rows.filter((r) => r.departmentName === department) : rows;
  return names(inDepartment.map((r) => r.teamName), chosen);
}

/** Name, EID or reference contains the term, ignoring case. An empty term matches every row. */
export function matchesReportSearch(row: Pick<EvrReportRowDto, "employeeName" | "eid" | "referenceCode">, term: string): boolean {
  const needle = term.trim().toLowerCase();
  if (!needle) return true;
  return [row.employeeName, row.eid, row.referenceCode].some((value) => value?.toLowerCase().includes(needle));
}

/** Search, sanction, department and team over the loaded rows. */
export function filterReports(rows: readonly EvrReportRowDto[], search: string, filters: ReportFilters): EvrReportRowDto[] {
  return rows.filter((row) => matchesReportSearch(row, search)
    && (!filters.sanction || row.effectiveSanction === filters.sanction)
    && (!filters.department || row.departmentName === filters.department)
    && (!filters.team || row.teamName === filters.team));
}

/** Column id → the row field it sorts by (old EvrReportsTable's sortable columns). */
export const REPORT_SORT_KEYS: Record<string, keyof EvrReportRowDto> = {
  referenceCode: "referenceCode",
  eid: "eid",
  employeeName: "employeeName",
  departmentName: "departmentName",
  teamName: "teamName",
  level: "level",
  effectiveSanction: "effectiveSanction",
  status: "status",
  signingState: "signingState",
};
