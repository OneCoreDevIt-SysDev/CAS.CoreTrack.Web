import { evrApi } from "@features/trainee-attendance/api";
import { toastMessage } from "@features/trainee-attendance/hooks/useReportCommands";
import type { ReasonKind } from "@features/trainee-attendance/hooks/useReportDialogs";
import { useEvrReasonMove } from "@features/trainee-attendance/queries";
import { EVR_REPORT_LIMITS } from "@features/trainee-attendance/schema";
import type { EvrReasonRequest, EvrReportRowDto } from "@features/trainee-attendance/types";
import { ReasonDialog } from "@features/trainee-attendance/components/dialogs/ReasonDialog";

interface ReasonConfig {
  title: (code: string) => string;
  description: string;
  submitLabel: string;
  pendingLabel: string;
  destructive: boolean;
  done: string;
  fallback: string;
  move: (id: number, body: EvrReasonRequest) => Promise<string>;
}

/** The old portal's reason dialogs (ViolationReports.jsx `reasonConfig`), on CoreTrack's moves (BR-EVR-002/003/004). */
const CONFIG: Record<ReasonKind, ReasonConfig> = {
  revert: {
    title: (code) => `Revert ${code} to draft`,
    description: "Removes the approval signature and the memo, and voids any signing request with the signatures it gathered. The EVR number is kept.",
    submitLabel: "Revert to Draft", pendingLabel: "Reverting…", destructive: false,
    done: "EVR returned to Draft Ready.", fallback: "The EVR could not be reverted. Please try again.",
    move: evrApi.revert,
  },
  cancel: {
    title: (code) => `Cancel ${code}`,
    description: "Cancelled EVRs are final: this EVR will no longer be available for approval, issue or signing. The level stays counted and is not drafted again.",
    submitLabel: "Cancel EVR", pendingLabel: "Cancelling…", destructive: true,
    done: "EVR cancelled.", fallback: "The EVR could not be cancelled. Please try again.",
    move: evrApi.cancel,
  },
  void: {
    title: (code) => `Void the signing request for ${code}`,
    description: "Removes the head and trainee signatures taken for this request. The EVR stays issued and can be sent again.",
    submitLabel: "Void Request", pendingLabel: "Voiding…", destructive: true,
    done: "Signing request voided.", fallback: "The signing request could not be voided. Please try again.",
    move: evrApi.voidSigning,
  },
  review: {
    title: (code) => `Mark ${code} reviewed`,
    description: "Clears the needs-review flag. It returns only if a later correction changes the trainee's level again.",
    submitLabel: "Mark Reviewed", pendingLabel: "Saving…", destructive: false,
    done: "EVR marked reviewed.", fallback: "The EVR could not be marked reviewed. Please try again.",
    move: evrApi.markReviewed,
  },
};

/**
 * Revert to Draft, Cancel EVR, Void Signing Request and Mark Reviewed: a required reason of at most 500 characters
 * (`EvrReasonRequest`). A 400 lands on the field; the server's 409 (the EVR moved meanwhile) or 404 shows in the
 * dialog and refreshes the lists.
 */
export function ReportReasonDialog({ kind, row, onClose }: { kind: ReasonKind; row: EvrReportRowDto; onClose: () => void }) {
  const config = CONFIG[kind];
  const move = useEvrReasonMove(config.move);

  return (
    <ReasonDialog
      title={config.title(row.referenceCode)}
      description={config.description}
      maxLength={EVR_REPORT_LIMITS.reason}
      submitLabel={config.submitLabel}
      pendingLabel={config.pendingLabel}
      destructive={config.destructive}
      fallback={config.fallback}
      onConfirm={async (reason) => toastMessage(await move.mutateAsync({ id: row.reportId, body: { reason } }), config.done)}
      onClose={onClose}
    />
  );
}
