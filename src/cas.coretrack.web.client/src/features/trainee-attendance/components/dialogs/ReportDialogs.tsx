import type { ReportDialogs as Dialogs } from "@features/trainee-attendance/hooks/useReportDialogs";
import { AddEvrNoteDialog } from "@features/trainee-attendance/components/dialogs/AddEvrNoteDialog";
import { ApproveIssueDialog } from "@features/trainee-attendance/components/dialogs/ApproveIssueDialog";
import { OverrideEvrDialog } from "@features/trainee-attendance/components/dialogs/OverrideEvrDialog";
import { OutcomeDialog } from "@features/trainee-attendance/components/dialogs/OutcomeDialog";
import { ReportReasonDialog } from "@features/trainee-attendance/components/dialogs/ReportReasonDialog";
import { SendForSigningDialog } from "@features/trainee-attendance/components/dialogs/SendForSigningDialog";

/**
 * Renders the one EVR dialog that is open (useReportDialogs), for Violation Reports and the EVR detail alike. Each
 * dialog is mounted only while open, so every opening starts from a fresh form.
 */
export function ReportDialogs({ dialogs }: { dialogs: Dialogs }) {
  const { dialog } = dialogs;
  if (!dialog) return null;

  switch (dialog.kind) {
    case "approve":
      return <ApproveIssueDialog rows={dialog.rows} onClose={dialogs.close} onResults={dialogs.showResults} />;
    case "send":
      return <SendForSigningDialog rows={dialog.rows} onClose={dialogs.close} onResults={dialogs.showResults} />;
    case "note":
      return <AddEvrNoteDialog row={dialog.row} onClose={dialogs.close} />;
    case "override":
      return <OverrideEvrDialog row={dialog.row} onClose={dialogs.close} />;
    case "results":
      return <OutcomeDialog title={dialog.title} outcomes={dialog.outcomes} onClose={dialogs.dismiss} />;
    default:
      return <ReportReasonDialog kind={dialog.kind} row={dialog.row} onClose={dialogs.close} />;
  }
}
