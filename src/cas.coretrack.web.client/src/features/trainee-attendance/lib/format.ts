/**
 * Display text for Trainee Attendance, as the old portal worded it (utils/evrFormat.js). Pure. Dates use the CoreTrack
 * table format (`MM/dd/yyyy`, shared with Scorecard); date-only values are calendar dates and date-times are Manila
 * wall-clock time, shown as written (ADR 0009).
 */
import { format, isValid, parseISO } from "date-fns";
import type { StatusTone } from "@shared/coretrack/lib/status";
import type { EvrTraineeRowDto } from "@features/trainee-attendance/types";

export { shortDate } from "@features/scorecards/lib/format";

/** "hh:mm AM" of a date-time, or an em dash. @example clockTime("2026-11-03T08:07:00") // → "08:07 AM" */
export function clockTime(value: string | null | undefined): string {
  if (!value) return "—";
  const date = parseISO(value);
  return isValid(date) ? format(date, "hh:mm a") : value;
}

/** "MM/dd/yyyy hh:mm AM". @example dateTime("2026-11-03T08:07:00") // → "11/03/2026 08:07 AM" */
export function dateTime(value: string | null | undefined): string {
  if (!value) return "—";
  const date = parseISO(value);
  return isValid(date) ? format(date, "MM/dd/yyyy hh:mm a") : value;
}

/** "1 day" / "3 days". */
export const plural = (count: number, noun: string) => `${count} ${noun}${count === 1 ? "" : "s"}`;

/** The Tracker shows the stored Excluded status as "Removed" (old TraineeTrackerTable). */
export function trackerStatusLabel(status: string): string {
  return status === "Excluded" ? "Removed" : status;
}

const TRACKER_STATUS_TONE: Record<string, StatusTone> = {
  Active: "info",
  Finalising: "warning",
  Completed: "success",
  Excluded: "neutral",
};

export const trackerStatusTone = (status: string): StatusTone => TRACKER_STATUS_TONE[status] ?? "neutral";

/**
 * The attendance score as the old Tracker showed it: a dash before the first evaluation, the threshold text when the
 * trainee scored below it (no percent), else percent and points.
 *
 * @example
 * formatScore({ hasBeenEvaluated: false })                                         // → "—"
 * formatScore({ hasBeenEvaluated: true, scorePercent: null })                      // → "Below Certification Threshold"
 * formatScore({ hasBeenEvaluated: true, scorePercent: 90, scorePoints: 36 })       // → "90% · 36 pts"
 */
export function formatScore(row: Pick<EvrTraineeRowDto, "hasBeenEvaluated" | "scorePercent" | "scorePoints">): string {
  if (!row.hasBeenEvaluated) return "—";
  if (row.scorePercent === null || row.scorePercent === undefined) return "Below Certification Threshold";
  return `${Number(row.scorePercent)}% · ${Number(row.scorePoints ?? 0)} pts`;
}

/** The Latest EVR column: the EVR when there is one, else the latest level event, else a dash. */
export function latestEvrText(row: EvrTraineeRowDto): string {
  if (row.latestEvrReference) return `${row.latestEvrReference} · L${row.latestEvrLevel ?? 0} · ${row.latestEvrStatus ?? ""}`.trim();
  if (row.latestEventLevel) return `L${row.latestEventLevel} · ${row.latestEventStatus ?? ""}`.trim();
  return "—";
}

/** A training window starts at 90 days (`EvrPeriodRules`); anything above that is extension. */
export const BASE_WINDOW_DAYS = 90;

/** "Day 12 of 90", with "extended by n days" when the window was extended. */
export function dayOfWindow(row: Pick<EvrTraineeRowDto, "dayNumber" | "windowDays">): string {
  const extendedBy = Math.max(0, row.windowDays - BASE_WINDOW_DAYS);
  const base = `Day ${row.dayNumber} of ${row.windowDays}`;
  return extendedBy > 0 ? `${base} · extended by ${plural(extendedBy, "day")}` : base;
}
