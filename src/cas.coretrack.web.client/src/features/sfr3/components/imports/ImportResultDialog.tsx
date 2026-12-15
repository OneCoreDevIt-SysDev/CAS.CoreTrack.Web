import { IconArrowLeft, IconUserQuestion } from "@tabler/icons-react";
import { Button } from "@shared/components/ui/button";
import {
  Dialog, DialogContent, DialogDescription, DialogFooter, DialogHeader, DialogTitle,
} from "@shared/components/ui/dialog";
import { Skeleton } from "@shared/components/ui/skeleton";
import { usePermission } from "@shared/hooks/usePermission";
import { LoadError } from "@features/scorecards/components/LoadError";
import { BatchCounts, IssueList } from "@features/sfr3/components/imports/BatchSummary";
import { batchByline } from "@features/sfr3/lib/imports";
import { SFR3_PERMISSIONS } from "@features/sfr3/lib/permissions";
import { useSfr3Batch } from "@features/sfr3/queries";
import type { Sfr3ImportBatchDetailDto } from "@features/sfr3/types";

interface ImportResultDialogProps {
  open: boolean;
  batchId: number;
  /** The upload's answer; absent when reopened from the history (then GET api/sfr3/imports/{id}). */
  batch?: Sfr3ImportBatchDetailDto;
  /** Back to the history list it was opened from. */
  onBack?: () => void;
  /** Opens the unmatched-names panel (shown when the batch left rows with no employee). */
  onReviewUnmatched: () => void;
  onClose: () => void;
}

/**
 * The import result (BR-SFR3-006): the batch's counts and its failed or noted rows (row, column, message; the first 1,000
 * with a note when there are more, ruling R26), straight
 * after an upload or reopened from the history. Nothing is hidden behind a toggle; the list scrolls with the dialog.
 */
export function ImportResultDialog({ open, batchId, batch, onBack, onReviewUnmatched, onClose }: ImportResultDialogProps) {
  const fetched = useSfr3Batch(open && !batch ? batchId : null);
  const shown = batch ?? fetched.data;
  const { has } = usePermission();

  return (
    <Dialog open={open} onOpenChange={(next) => !next && onClose()}>
      <DialogContent className="flex max-h-[92dvh] flex-col gap-4 overflow-y-auto sm:max-w-2xl">
        <DialogHeader>
          <DialogTitle>Import result</DialogTitle>
          <DialogDescription className="break-words">
            {shown ? <><span className="font-medium text-foreground">{shown.fileName}</span><br />{batchByline(shown)}</> : `Import #${batchId}`}
          </DialogDescription>
        </DialogHeader>

        {shown ? (
          <>
            <BatchCounts batch={shown} />
            {shown.rowsUnmatched > 0 && has(SFR3_PERMISSIONS.create) ? (
              <div className="flex flex-wrap items-center gap-2 rounded-lg border px-3 py-2 text-sm">
                <p className="min-w-0 flex-1 basis-56">
                  {shown.rowsUnmatched} {shown.rowsUnmatched === 1 ? "row was" : "rows were"} imported with no employee. Link them so their scores reach the right person.
                </p>
                <Button type="button" variant="outline" size="sm" onClick={onReviewUnmatched}>
                  <IconUserQuestion aria-hidden />Review unmatched names
                </Button>
              </div>
            ) : null}
            <IssueList batch={shown} />
          </>
        ) : fetched.isError ? (
          <LoadError error={fetched.error} what="the import" onRetry={() => void fetched.refetch()} />
        ) : (
          <div className="space-y-2" aria-busy="true" aria-label="Loading the import">
            <Skeleton className="h-20 w-full" />
            <Skeleton className="h-32 w-full" />
          </div>
        )}

        <DialogFooter>
          {onBack ? <Button type="button" variant="outline" onClick={onBack}><IconArrowLeft aria-hidden />Import history</Button> : null}
          <Button type="button" onClick={onClose}>Close</Button>
        </DialogFooter>
      </DialogContent>
    </Dialog>
  );
}
