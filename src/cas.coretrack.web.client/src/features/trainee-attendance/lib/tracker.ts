/**
 * The Attendance Tracker's filters, options, search and sort (old TraineeTracker.jsx). Pure.
 *
 * Status, stage and the start-date range go to the server (`EvrTrackerFilter`). Department and team are applied here,
 * over the rows the server already scoped, and their options come from those rows: ruling R27 keeps DL/STL/TL off the
 * roster endpoints (evr.roster), and the Tracker answers every scoped row at once, so filtering here gives every role
 * the same lists and the same results as the server's `DepartmentId` / `TeamId` would.
 */
import type { DropDownDto } from "@shared/types/api.types";
import type {
  EvrDayStage, EvrTraineeRowDto, EvrTrackerFilter, EvrTrackerStatus,
} from "@features/trainee-attendance/types";

export interface TrackerFilters {
  status: EvrTrackerStatus;
  stage: EvrDayStage | null;
  startFrom: string;
  startTo: string;
  /** The chosen option is kept whole, so it stays listed when a status change leaves no row in it. */
  department: DropDownDto | null;
  team: DropDownDto | null;
}

export const DEFAULT_TRACKER_FILTERS: TrackerFilters = {
  status: "Active", stage: null, startFrom: "", startTo: "", department: null, team: null,
};

/** Old STATUS_OPTIONS: Excluded reads "Removed". */
export const STATUS_OPTIONS: readonly { value: EvrTrackerStatus; label: string }[] = [
  { value: "Active", label: "Active" },
  { value: "Finalising", label: "Finalising" },
  { value: "Completed", label: "Completed" },
  { value: "Excluded", label: "Removed" },
  { value: "All", label: "All" },
];

/** Old DAY_STAGES; the values are `EvrDayStage` on the server. */
export const STAGE_OPTIONS: readonly { value: EvrDayStage; label: string }[] = [
  { value: "1-30", label: "Day 1–30" },
  { value: "31-60", label: "Day 31–60" },
  { value: "61-90", label: "Day 61–90" },
  { value: "91+", label: "Beyond day 90 (extended)" },
];

/** The part of the filters the server applies. */
export function serverFilter(filters: TrackerFilters): EvrTrackerFilter {
  return {
    status: filters.status,
    stage: filters.stage ?? undefined,
    startFrom: filters.startFrom || undefined,
    startTo: filters.startTo || undefined,
  };
}

/** True when anything but the default status is filtered. */
export function hasTrackerFilters(filters: TrackerFilters): boolean {
  return filters.status !== DEFAULT_TRACKER_FILTERS.status || filters.stage !== null || filters.startFrom !== ""
    || filters.startTo !== "" || filters.department !== null || filters.team !== null;
}

function distinct(pairs: { id: number | null | undefined; name: string | null | undefined }[], keep: DropDownDto | null): DropDownDto[] {
  const byId = new Map<number, string>();
  for (const { id, name } of pairs) if (id && name) byId.set(id, name);
  if (keep) byId.set(keep.id, keep.name);
  return [...byId].map(([id, name]) => ({ id, name })).sort((a, b) => a.name.localeCompare(b.name));
}

/** A row that names its HRIS department and Team Roster team (Tracker, Certification Summary). */
export type OrgRow = Pick<EvrTraineeRowDto, "departmentId" | "departmentName" | "teamId" | "teamName">;

/** The departments of the loaded rows, plus the chosen one. */
export function departmentOptions(rows: readonly OrgRow[], chosen: DropDownDto | null): DropDownDto[] {
  return distinct(rows.map((r) => ({ id: r.departmentId, name: r.departmentName })), chosen);
}

/** The Team Roster teams of the loaded rows (of the chosen department, when one is), plus the chosen team. */
export function teamOptions(rows: readonly OrgRow[], department: DropDownDto | null, chosen: DropDownDto | null): DropDownDto[] {
  const inDepartment = department ? rows.filter((r) => r.departmentId === department.id) : rows;
  return distinct(inDepartment.map((r) => ({ id: r.teamId, name: r.teamName })), chosen);
}

/** Name or EID contains the term, ignoring case (old NameSearch). An empty term matches every row. */
export function matchesSearch(row: Pick<EvrTraineeRowDto, "employeeName" | "eid">, term: string): boolean {
  const needle = term.trim().toLowerCase();
  if (!needle) return true;
  return [row.employeeName, row.eid].some((value) => value?.toLowerCase().includes(needle));
}

/** Search, department and team over the loaded rows. The level tiles count what this leaves. */
export function filterRows(rows: readonly EvrTraineeRowDto[], search: string, filters: TrackerFilters): EvrTraineeRowDto[] {
  return rows.filter((row) => matchesSearch(row, search)
    && (!filters.department || row.departmentId === filters.department.id)
    && (!filters.team || row.teamId === filters.team.id));
}

/** Column id → the row field it sorts by. A column absent here is not sortable (old TraineeTrackerTable). */
export const TRACKER_SORT_KEYS: Record<string, keyof EvrTraineeRowDto> = {
  eid: "eid",
  employeeName: "employeeName",
  departmentName: "departmentName",
  dateHired: "dateHired",
  dayNumber: "dayNumber",
  absenceCount: "absenceCount",
  lateCount: "lateCount",
  lateMinutesTotal: "lateMinutesTotal",
  currentLevel: "currentLevel",
  scorePercent: "scorePercent",
};

/**
 * Sorts by one field; missing values sort last either way, numbers numerically, text by locale.
 *
 * @example sortRows(rows, "absenceCount", "desc") // most absences first
 */
export function sortRows<T extends object>(rows: readonly T[], field: string, direction: "asc" | "desc"): T[] {
  const key = field as keyof T;
  return [...rows].sort((a, b) => {
    const x = a[key] as unknown;
    const y = b[key] as unknown;
    if (x === null || x === undefined) return y === null || y === undefined ? 0 : 1;
    if (y === null || y === undefined) return -1;
    const order = typeof x === "number" && typeof y === "number" ? x - y : String(x).localeCompare(String(y));
    return direction === "asc" ? order : -order;
  });
}
