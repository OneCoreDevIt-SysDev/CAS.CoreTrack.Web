import { useMemo } from "react";
import { IconChevronRight } from "@tabler/icons-react";
import { Button } from "@shared/components/ui/button";
import {
  Dialog, DialogContent, DialogDescription, DialogFooter, DialogHeader, DialogTitle,
} from "@shared/components/ui/dialog";
import { Skeleton } from "@shared/components/ui/skeleton";
import { useDataTable } from "@shared/hooks/useDataTable";
import { cn } from "@shared/lib/cn";
import { LoadError } from "@features/scorecards/components/LoadError";
import { ListPager } from "@features/sfr3/components/imports/ListPager";
import { SFR3_DATA_KINDS } from "@features/sfr3/lib/dataTabs";
import { batchByline } from "@features/sfr3/lib/imports";
import { useSfr3Batches } from "@features/sfr3/queries";
import type { Sfr3ImportBatchDto, Sfr3ImportBatchTableRequest, Sfr3RowType } from "@features/sfr3/types";

interface ImportHistoryDialogProps {
  open: boolean;
  kind: Sfr3RowType;
  onOpenBatch: (batchId: number) => void;
  onClose: () => void;
}

/** Past imports of this tab's file, newest first (GET api/sfr3/imports?importType=), each reopening its result. */
export function ImportHistoryDialog({ open, kind, onOpenBatch, onClose }: ImportHistoryDialogProps) {
  const spec = SFR3_DATA_KINDS[kind];
  return (
    <Dialog open={open} onOpenChange={(next) => !next && onClose()}>
      <DialogContent className="flex max-h-[92dvh] flex-col gap-4 overflow-y-auto sm:max-w-2xl">
        <DialogHeader>
          <DialogTitle>Import history</DialogTitle>
          <DialogDescription>{spec.label} files imported so far, newest first. Open one to see its counts and the rows that failed.</DialogDescription>
        </DialogHeader>
        {open ? <HistoryList kind={kind} onOpenBatch={onOpenBatch} /> : null}
        <DialogFooter>
          <Button type="button" variant="outline" onClick={onClose}>Close</Button>
        </DialogFooter>
      </DialogContent>
    </Dialog>
  );
}

function HistoryList({ kind, onOpenBatch }: Pick<ImportHistoryDialogProps, "kind" | "onOpenBatch">) {
  const table = useDataTable({ defaultSort: "ImportedAt", defaultDirection: "desc", defaultPageSize: 8 });
  const importType = SFR3_DATA_KINDS[kind].importType;
  const request = useMemo<Sfr3ImportBatchTableRequest>(() => ({ ...table.request, importType }), [table.request, importType]);
  const batches = useSfr3Batches(request);

  if (batches.isError) return <LoadError error={batches.error} what="the import history" onRetry={() => void batches.refetch()} />;
  if (batches.isLoading) {
    return <div className="space-y-2" aria-busy="true" aria-label="Loading the import history">{[0, 1, 2].map((i) => <Skeleton key={i} className="h-16 w-full" />)}</div>;
  }
  const rows = batches.data?.data ?? [];
  return (
    <div className="space-y-3">
      {rows.length === 0 ? (
        <p className="rounded-lg border border-dashed px-4 py-6 text-center text-sm text-muted-foreground">No {SFR3_DATA_KINDS[kind].label} file has been imported yet.</p>
      ) : (
        <ul className={cn("divide-y rounded-lg border", batches.isPlaceholderData && "opacity-60")} aria-busy={batches.isPlaceholderData || undefined}>
          {rows.map((batch) => <BatchRow key={batch.id} batch={batch} onOpen={() => onOpenBatch(batch.id)} />)}
        </ul>
      )}
      <ListPager page={table.page} pageSize={table.pageSize} total={batches.data?.recordsFiltered ?? 0} onPageChange={table.onPageChange} noun="imports" />
    </div>
  );
}

function BatchRow({ batch, onOpen }: { batch: Sfr3ImportBatchDto; onOpen: () => void }) {
  const flagged = batch.rowsRejected + batch.rowsUnmatched > 0;
  return (
    <li>
      <button type="button" onClick={onOpen} className="flex w-full items-center gap-3 px-3 py-2.5 text-left text-sm hover:bg-muted/60 focus-visible:bg-muted/60 focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-ring focus-visible:ring-inset">
        <span className="min-w-0 flex-1 space-y-0.5">
          <span className="block font-medium break-words">{batch.fileName}</span>
          <span className="block text-xs text-muted-foreground">{batchByline(batch)}</span>
          <span className="block text-xs tabular-nums">
            {batch.rowsRead} read · {batch.rowsImported} imported · {batch.rowsUpdated} replaced ·{" "}
            <span className={cn(flagged && "font-semibold text-amber-700 dark:text-amber-400")}>{batch.rowsUnmatched} unmatched · {batch.rowsRejected} rejected</span>
          </span>
        </span>
        <IconChevronRight aria-hidden className="size-4 shrink-0 text-muted-foreground" />
      </button>
    </li>
  );
}
