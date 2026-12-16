import { useState } from "react";
import type { EvrOutcome } from "@features/trainee-attendance/lib/bulk";
import type { EvrTeamReportDto } from "@features/trainee-attendance/types";

/** Which Team Violation Reports dialog is open. */
export type TeamDialog =
  | { kind: "sign"; rows: EvrTeamReportDto[] }
  | { kind: "cancel"; rows: EvrTeamReportDto[] }
  | { kind: "results"; title: string; outcomes: EvrOutcome[] };

/** The open dialog; `close` keeps a result list that an action's dialog has just handed over (as useReportDialogs). */
export function useTeamDialogs() {
  const [dialog, setDialog] = useState<TeamDialog | null>(null);
  return {
    dialog,
    open: (next: TeamDialog) => setDialog(next),
    close: () => setDialog((current) => (current?.kind === "results" ? current : null)),
    dismiss: () => setDialog(null),
    showResults: (title: string, outcomes: EvrOutcome[]) => setDialog({ kind: "results", title, outcomes }),
  };
}

export type TeamDialogs = ReturnType<typeof useTeamDialogs>;
