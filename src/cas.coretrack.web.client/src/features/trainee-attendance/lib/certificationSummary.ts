/**
 * The Certification Summary's filters, search and sort (old CertificationSummary.jsx / CertificationTable.jsx). Pure.
 *
 * Date hired, end type, level, stage and the period-end range go to the server (`EvrCertificationFilter`). Department,
 * team and the search are applied here over the rows the server already scoped, with options built from those rows,
 * as on the Tracker (ruling R27: DL/STL/TL never call the roster endpoints). End type, level and score are the
 * server's; nothing here re-derives them.
 */
import type { DropDownDto } from "@shared/types/api.types";
import { DEFAULT_LEVELS, levelLabel } from "@features/trainee-attendance/lib/levels";
import type {
  EvrCertificationFilter, EvrCertificationRowDto, EvrDayStage, EvrEndType,
} from "@features/trainee-attendance/types";

export interface CertificationFilters {
  department: DropDownDto | null;
  team: DropDownDto | null;
  hiredFrom: string;
  hiredTo: string;
  periodEndFrom: string;
  periodEndTo: string;
  endType: EvrEndType | null;
  level: number | null;
  stage: EvrDayStage | null;
}

/**
 * No dates by default. The old page opened on "period end in the last 30 days", but its live rows ignored that range;
 * CoreTrack's server applies it to every row, so a default range would hide everyone still in training.
 */
export const DEFAULT_CERTIFICATION_FILTERS: CertificationFilters = {
  department: null, team: null, hiredFrom: "", hiredTo: "", periodEndFrom: "", periodEndTo: "", endType: null, level: null, stage: null,
};

/** Old END_TYPES. */
export const END_TYPE_OPTIONS: readonly EvrEndType[] = ["Completed", "Ended early", "In training", "Finalising"];

/** Old LEVELS: Clean and Level 1 to 4. */
export const LEVEL_OPTIONS: readonly { value: number; label: string }[] = DEFAULT_LEVELS.map((level) => ({ value: level, label: levelLabel(level) }));

/** The part of the filters the server applies. */
export function certificationServerFilter(filters: CertificationFilters): EvrCertificationFilter {
  return {
    hiredFrom: filters.hiredFrom || undefined,
    hiredTo: filters.hiredTo || undefined,
    periodEndFrom: filters.periodEndFrom || undefined,
    periodEndTo: filters.periodEndTo || undefined,
    endType: filters.endType ?? undefined,
    finalLevel: filters.level ?? undefined,
    stage: filters.stage ?? undefined,
  };
}

/** Name or EID contains the term, ignoring case (the server's `Search`). */
function matches(row: EvrCertificationRowDto, term: string): boolean {
  const needle = term.trim().toLowerCase();
  return !needle || [row.traineeName, row.eid].some((value) => value?.toLowerCase().includes(needle));
}

/** Search, department and team over the loaded rows. */
export function filterCertificationRows(
  rows: readonly EvrCertificationRowDto[], search: string, filters: CertificationFilters,
): EvrCertificationRowDto[] {
  return rows.filter((row) => matches(row, search)
    && (!filters.department || row.departmentId === filters.department.id)
    && (!filters.team || row.teamId === filters.team.id));
}

/** Column id → the row field it sorts by (every column of the old table but the menu). */
export const CERTIFICATION_SORT_KEYS: Record<string, keyof EvrCertificationRowDto> = {
  eid: "eid",
  traineeName: "traineeName",
  departmentName: "departmentName",
  dateHired: "dateHired",
  dayNumber: "dayNumber",
  windowStart: "windowStart",
  periodEnd: "periodEnd",
  endType: "endType",
  finalLevel: "finalLevel",
  scorePercent: "scorePercent",
  absenceCount: "absenceCount",
  lateCount: "lateCount",
  lateMinutesTotal: "lateMinutesTotal",
  evrsIssued: "evrsIssued",
  highestLevelIssued: "highestLevelIssued",
  finalisedAt: "finalisedAt",
};

/** True when anything is filtered (the empty-state wording). */
export function hasCertificationFilters(filters: CertificationFilters): boolean {
  return Object.entries(filters).some(([key, value]) => value !== DEFAULT_CERTIFICATION_FILTERS[key as keyof CertificationFilters]);
}
