import { useRef } from "react";
import { toast } from "sonner";
import { SignatureDialog } from "@shared/coretrack/components/SignatureDialog";
import { useApproveAndIssue } from "@features/trainee-attendance/hooks/useApproveAndIssue";
import type { EvrOutcome } from "@features/trainee-attendance/lib/bulk";
import type { EvrReportRowDto } from "@features/trainee-attendance/types";

interface ApproveIssueDialogProps {
  rows: EvrReportRowDto[];
  onClose: () => void;
  /** Receives every EVR's outcome when there is more than one EVR or anything needs attention. */
  onResults: (title: string, outcomes: EvrOutcome[]) => void;
}

const LISTED = 4;

/**
 * Approve & issue with the Approver signature (prototype: "approve with signature"), through the shared signature
 * dialog (Draw / Saved). One clean success is a toast; anything else opens the per-EVR result list. Closing is
 * refused while the run is in progress.
 */
export function ApproveIssueDialog({ rows, onClose, onResults }: ApproveIssueDialogProps) {
  const run = useApproveAndIssue();
  const running = useRef(false);
  const many = rows.length > 1;
  const listed = rows.slice(0, LISTED).map((r) => r.referenceCode).join(", ");
  const more = rows.length > LISTED ? ` and ${rows.length - LISTED} more` : "";

  async function sign(signature: string) {
    running.current = true;
    try {
      const outcomes = await run.mutateAsync({ rows, signature });
      const [only] = outcomes;
      if (!many && only?.tone === "success") toast.success(only.text);
      else onResults(many ? `Approve & issue: ${rows.length} EVRs` : "Approve & issue", outcomes);
    } finally {
      running.current = false;
    }
  }

  return (
    <SignatureDialog
      open
      onOpenChange={(open) => !open && !running.current && onClose()}
      title={many ? `Approve and issue ${rows.length} EVRs` : `Approve and issue ${rows[0]?.referenceCode ?? "EVR"}`}
      description={
        <>
          Your signature approves {many ? `${listed}${more}` : "this EVR"} as the approver. The first approval assigns the
          EVR number and prepares the memo; each approved EVR is then issued.
        </>
      }
      confirmLabel="Sign, approve & issue"
      onSign={sign}
    />
  );
}
