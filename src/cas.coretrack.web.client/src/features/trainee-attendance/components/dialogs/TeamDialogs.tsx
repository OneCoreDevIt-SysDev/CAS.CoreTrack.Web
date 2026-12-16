import { useRef } from "react";
import { toast } from "sonner";
import { SignatureDialog } from "@shared/coretrack/components/SignatureDialog";
import { OutcomeDialog } from "@features/trainee-attendance/components/dialogs/OutcomeDialog";
import { ReasonDialog } from "@features/trainee-attendance/components/dialogs/ReasonDialog";
import { useTeamCancel, useTeamSign } from "@features/trainee-attendance/hooks/useTeamBulk";
import type { TeamDialogs } from "@features/trainee-attendance/hooks/useTeamDialogs";
import type { EvrOutcome } from "@features/trainee-attendance/lib/bulk";
import { EVR_REPORT_LIMITS } from "@features/trainee-attendance/schema";
import type { EvrTeamReportDto } from "@features/trainee-attendance/types";

const LISTED = 4;

interface DialogProps {
  rows: EvrTeamReportDto[];
  dialogs: TeamDialogs;
  /** The EVRs the action was applied to (useTeamSelection.deselect). */
  onApplied: (reportIds: number[]) => void;
}
const listOf = (rows: readonly EvrTeamReportDto[]) =>
  rows.slice(0, LISTED).map((r) => r.referenceCode).join(", ") + (rows.length > LISTED ? ` and ${rows.length - LISTED} more` : "");

/**
 * One clean success is a toast; several EVRs, or anything that failed, opens the per-EVR result list. The EVRs the
 * action was applied to (a warning included: the server counts it done) leave the selection; refused ones stay selected.
 */
function report(dialogs: TeamDialogs, title: string, outcomes: EvrOutcome[], onApplied: (reportIds: number[]) => void) {
  onApplied(outcomes.filter((o) => o.tone !== "danger").map((o) => o.reportId));
  const [only] = outcomes;
  if (outcomes.length === 1 && only?.tone === "success") toast.success(only.text);
  else dialogs.showResults(title, outcomes);
}

/** Sign as Immediate Head through the shared signature dialog (Draw / Saved). Closing is refused while signing. */
function TeamSignDialog({ rows, dialogs, onApplied }: DialogProps) {
  const sign = useTeamSign();
  const running = useRef(false);
  const many = rows.length > 1;

  async function submit(signature: string) {
    running.current = true;
    try {
      report(dialogs, many ? `Sign as immediate head: ${rows.length} EVRs` : "Sign as immediate head", await sign.mutateAsync({ rows, signature }), onApplied);
    } finally {
      running.current = false;
    }
  }

  return (
    <SignatureDialog
      open
      onOpenChange={(open) => !open && !running.current && dialogs.close()}
      title={many ? `Sign ${rows.length} EVRs as immediate head` : `Sign ${rows[0]?.referenceCode ?? "EVR"} as immediate head`}
      description={
        <>
          Your signature goes on {many ? listOf(rows) : "this EVR"} as the immediate head. Each trainee is then asked to
          acknowledge their EVR.
        </>
      }
      confirmLabel="Sign"
      onSign={submit}
    />
  );
}

/** Cancel EVR (team leads cancel Issued EVRs only): one required reason, recorded on every EVR. */
function TeamCancelDialog({ rows, dialogs, onApplied }: DialogProps) {
  const cancel = useTeamCancel();
  const many = rows.length > 1;

  return (
    <ReasonDialog
      title={many ? `Cancel ${rows.length} EVRs` : `Cancel ${rows[0]?.referenceCode ?? "EVR"}`}
      description={
        <>
          Cancelled EVRs are final: {many ? listOf(rows) : "this EVR"} will no longer be available for signing, and the
          signing request is voided. The level stays counted. The reason is recorded on every EVR.
        </>
      }
      maxLength={EVR_REPORT_LIMITS.reason}
      submitLabel={many ? `Cancel ${rows.length} EVRs` : "Cancel EVR"}
      pendingLabel="Cancelling…"
      destructive
      fallback="The EVR could not be cancelled. Please try again."
      onConfirm={async (reason) =>
        report(dialogs, many ? `Cancel EVR: ${rows.length} EVRs` : "Cancel EVR", await cancel.mutateAsync({ rows, reason }), onApplied)}
      onClose={dialogs.close}
    />
  );
}

/** Renders the one Team Violation Reports dialog that is open; each is mounted only while open. */
export function TeamDialogsHost({ dialogs, onApplied }: { dialogs: TeamDialogs; onApplied: (reportIds: number[]) => void }) {
  const { dialog } = dialogs;
  if (!dialog) return null;
  switch (dialog.kind) {
    case "sign":
      return <TeamSignDialog rows={dialog.rows} dialogs={dialogs} onApplied={onApplied} />;
    case "cancel":
      return <TeamCancelDialog rows={dialog.rows} dialogs={dialogs} onApplied={onApplied} />;
    default:
      return <OutcomeDialog title={dialog.title} outcomes={dialog.outcomes} onClose={dialogs.dismiss} />;
  }
}
