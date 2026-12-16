/**
 * The Day by day tab (old TraineeDetail.jsx DAY_FILTERS, TraineeDaysTable, CLASSIFICATION_LABEL). Pure. The tab shows
 * violations by default; "All days" is added so a reviewer can see why a day did not count.
 */
import type { StatusTone } from "@shared/coretrack/lib/status";
import type { EvrTraineeDayDto } from "@features/trainee-attendance/types";

export type DayFilterKey = "violations" | "absences" | "lates" | "all";

export const DAY_FILTERS: readonly { key: DayFilterKey; label: string; empty: string; test: (day: EvrTraineeDayDto) => boolean }[] = [
  {
    key: "violations", label: "Violations", empty: "No absences or lates so far.",
    test: (d) => d.classification === "Absence" || d.classification === "Late",
  },
  { key: "absences", label: "Absences", empty: "No absences so far.", test: (d) => d.classification === "Absence" },
  { key: "lates", label: "Lates", empty: "No lates so far.", test: (d) => d.classification === "Late" },
  { key: "all", label: "All days", empty: "No shift dates in the window yet.", test: () => true },
];

export const CLASSIFICATION_LABEL: Record<string, string> = {
  NoShift: "No shift",
  Excused: "Excused",
  Compliant: "Compliant tag",
  NotCounted: "Not counted",
  Absence: "Absence",
  Late: "Late",
  OnTime: "On time",
};

const CLASSIFICATION_TONE: Record<string, StatusTone> = {
  Absence: "danger",
  Late: "warning",
  Excused: "info",
  Compliant: "info",
  OnTime: "success",
};

export const classificationLabel = (value: string) => CLASSIFICATION_LABEL[value] ?? value;
export const classificationTone = (value: string): StatusTone => CLASSIFICATION_TONE[value] ?? "neutral";

/** The days the filter keeps, newest first, and every filter's count. */
export function filterDays(days: readonly EvrTraineeDayDto[], key: DayFilterKey) {
  const filter = DAY_FILTERS.find((f) => f.key === key) ?? DAY_FILTERS[0];
  const rows = days.filter(filter.test).sort((a, b) => b.shiftDate.localeCompare(a.shiftDate));
  const counts = Object.fromEntries(DAY_FILTERS.map((f) => [f.key, days.filter(f.test).length])) as Record<DayFilterKey, number>;
  return { rows, counts, empty: filter.empty };
}
