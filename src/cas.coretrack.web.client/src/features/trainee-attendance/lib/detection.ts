/**
 * Run detection's defaults and its result view (old RunDetectionDialog). Pure. Ruling R26: every run answers 200 with
 * the run, so the result is read from `run.status` (Completed, CompletedWithErrors with `errors`, Failed); a 409 (a run
 * in progress, no rule set) never reaches this file.
 */
import type { StatusTone } from "@shared/coretrack/lib/status";
import { addDays, monthStart } from "@features/trainee-attendance/lib/dates";
import type { EvrDetectionRunDto } from "@features/trainee-attendance/types";

/**
 * The last day a run evaluates: today minus the active rule set's settlement days (HR gets that long to process
 * attendance; the server clamps a later end to it). Unknown settlement days → today (the server still clamps).
 *
 * @example lastSettledDay("2026-12-16", 2) // → "2026-12-14"
 */
export function lastSettledDay(today: string, settlementDays: number | undefined): string {
  return settlementDays === undefined ? today : addDays(today, -settlementDays);
}

/** The month so far, up to the last settled day. @example detectionDefaults("2026-12-14") // → { rangeStart: "2026-12-01", rangeEnd: "2026-12-14", … } */
export function detectionDefaults(lastSettled: string) {
  return { rangeStart: monthStart(lastSettled), rangeEnd: lastSettled, departmentId: 0, teamId: 0 };
}

export interface DetectionOutcome {
  tone: Extract<StatusTone, "success" | "warning" | "danger">;
  title: string;
  /** Show the counters (a Failed run's are partial at best). */
  showCounts: boolean;
}

/** The headline of a finished run. */
export function detectionOutcome(run: Pick<EvrDetectionRunDto, "status">): DetectionOutcome {
  switch (run.status) {
    case "Completed":
      return { tone: "success", title: "Detection completed.", showCounts: true };
    case "CompletedWithErrors":
      return { tone: "warning", title: "Detection completed with errors. The trainees listed below were not updated.", showCounts: true };
    case "Failed":
      return { tone: "danger", title: "Detection run failed.", showCounts: false };
    default:
      return { tone: "warning", title: `Detection is ${run.status.toLowerCase()}.`, showCounts: true };
  }
}

/** The run's counters in the old dialog's order and wording (CWD rows dropped, ruling R2). */
export function detectionCounts(run: EvrDetectionRunDto): { label: string; value: number }[] {
  return [
    { label: "Trainees processed", value: run.traineesProcessed },
    { label: "New level events", value: run.eventsCreated },
    { label: "Flagged for review", value: run.eventsFlagged },
    { label: "Withdrawn", value: run.eventsWithdrawn },
    { label: "Drafts created", value: run.draftsCreated },
    { label: "Drafts updated", value: run.draftsUpdated },
    // The column keeps its old name; detection cancels these drafts, it never deletes them (ruling R11).
    { label: "Drafts cancelled", value: run.draftsRemoved },
    { label: "Drafts superseded", value: run.draftsSuperseded },
    { label: "Trainees finalised", value: run.traineesFinalised },
  ];
}

/** A request that got no answer: the browser gave up while the run carries on server-side (old isNoResponse). */
export const STILL_RUNNING_MESSAGE = "Detection is still running on the server. Refresh this page in a few minutes.";
