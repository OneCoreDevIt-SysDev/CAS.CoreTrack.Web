import { usePermission } from "@shared/hooks/usePermission";
import { useIsReadOnlyView } from "@shared/coretrack/lib/readOnlyView";
import { ImportHistoryDialog } from "@features/sfr3/components/imports/ImportHistoryDialog";
import { ImportResultDialog } from "@features/sfr3/components/imports/ImportResultDialog";
import { LinkDialog } from "@features/sfr3/components/imports/LinkDialog";
import { UnmatchedDialog } from "@features/sfr3/components/imports/UnmatchedDialog";
import { UploadDialog } from "@features/sfr3/components/imports/UploadDialog";
import type { Sfr3DataDialogs as Dialogs } from "@features/sfr3/hooks/useSfr3DataDialogs";
import { SFR3_PERMISSIONS } from "@features/sfr3/lib/permissions";
import type { Sfr3RowType } from "@features/sfr3/types";

/**
 * The data tab's dialogs, one open at a time: upload → result; history → result → back; unmatched → link → back.
 * The upload and the link are offered only with `sfr3.create` (the tab's buttons are gated), never in a read-only view.
 */
export function Sfr3DataDialogs({ kind, dialogs }: { kind: Sfr3RowType; dialogs: Dialogs }) {
  const { dialog } = dialogs;
  const readOnly = useIsReadOnlyView();
  const { has } = usePermission();

  return (
    <>
      <UploadDialog open={dialog.name === "upload"} kind={kind} onImported={dialogs.showResult} onClose={dialogs.close} />
      <ImportHistoryDialog open={dialog.name === "history"} kind={kind} onOpenBatch={dialogs.openBatch} onClose={dialogs.close} />
      {dialog.name === "result" ? (
        <ImportResultDialog
          open
          batchId={dialog.batchId}
          batch={dialog.batch}
          onBack={dialog.fromHistory ? dialogs.openHistory : undefined}
          onReviewUnmatched={dialogs.openUnmatched}
          onClose={dialogs.close}
        />
      ) : null}
      <UnmatchedDialog open={dialog.name === "unmatched"} kind={kind} canLink={!readOnly && has(SFR3_PERMISSIONS.create)} onLink={dialogs.openLink} onClose={dialogs.close} />
      <LinkDialog row={dialog.name === "link" ? dialog.row : null} onDone={dialogs.openUnmatched} />
    </>
  );
}
