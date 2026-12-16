import { useState } from "react";
import type { EvrOutcome } from "@features/trainee-attendance/lib/bulk";
import type { EvrReportRowDto } from "@features/trainee-attendance/types";

/** The reason dialogs (each needs a reason of at most 500 characters). */
export type ReasonKind = "revert" | "cancel" | "void" | "review";

/** Which EVR dialog is open on Violation Reports or the EVR detail. */
export type ReportDialog =
  | { kind: "approve"; rows: EvrReportRowDto[] }
  | { kind: "send"; rows: EvrReportRowDto[] }
  | { kind: ReasonKind; row: EvrReportRowDto }
  | { kind: "note"; row: EvrReportRowDto }
  | { kind: "override"; row: EvrReportRowDto }
  | { kind: "results"; title: string; outcomes: EvrOutcome[] };

/**
 * The open dialog. `close` closes anything but a result list: an action's own dialog closes itself right after it
 * hands its per-EVR results over (`showResults`), and that must not wipe them. `dismiss` closes everything.
 */
export function useReportDialogs() {
  const [dialog, setDialog] = useState<ReportDialog | null>(null);
  return {
    dialog,
    open: (next: ReportDialog) => setDialog(next),
    close: () => setDialog((current) => (current?.kind === "results" ? current : null)),
    dismiss: () => setDialog(null),
    showResults: (title: string, outcomes: EvrOutcome[]) => setDialog({ kind: "results", title, outcomes }),
  };
}

export type ReportDialogs = ReturnType<typeof useReportDialogs>;
