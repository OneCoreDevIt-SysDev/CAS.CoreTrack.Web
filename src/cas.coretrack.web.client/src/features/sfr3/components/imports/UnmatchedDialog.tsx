import { useMemo } from "react";
import { IconLink } from "@tabler/icons-react";
import { Button } from "@shared/components/ui/button";
import {
  Dialog, DialogContent, DialogDescription, DialogFooter, DialogHeader, DialogTitle,
} from "@shared/components/ui/dialog";
import { Input } from "@shared/components/ui/input";
import { Skeleton } from "@shared/components/ui/skeleton";
import { useDataTable } from "@shared/hooks/useDataTable";
import { cn } from "@shared/lib/cn";
import { LoadError } from "@features/scorecards/components/LoadError";
import { ListPager } from "@features/sfr3/components/imports/ListPager";
import { SFR3_DATA_KINDS } from "@features/sfr3/lib/dataTabs";
import { unmatchedFacts } from "@features/sfr3/lib/imports";
import { useSfr3Unmatched } from "@features/sfr3/queries";
import type { Sfr3RowType, Sfr3UnmatchedRowDto, Sfr3UnmatchedTableRequest } from "@features/sfr3/types";

interface UnmatchedDialogProps {
  open: boolean;
  kind: Sfr3RowType;
  /** False in a read-only view (an Admin preview): the rows show, the Link buttons do not. */
  canLink: boolean;
  onLink: (row: Sfr3UnmatchedRowDto) => void;
  onClose: () => void;
}

/**
 * Unmatched names (BR-SFR3-004): this table's current rows stored with no employee, because the name matched no active
 * Team Roster entry or more than one. Linking sets the employee on that one row only (ruling R11); the roster is not
 * changed. A re-upload of the same row (name, period, cadence) keeps the link (ruling R23); the same name in another
 * period comes in unmatched again until the roster holds it.
 */
export function UnmatchedDialog({ open, kind, canLink, onLink, onClose }: UnmatchedDialogProps) {
  return (
    <Dialog open={open} onOpenChange={(next) => !next && onClose()}>
      <DialogContent className="flex max-h-[92dvh] flex-col gap-4 overflow-y-auto sm:max-w-2xl">
        <DialogHeader>
          <DialogTitle>Unmatched names</DialogTitle>
          <DialogDescription>
            {SFR3_DATA_KINDS[kind].label} rows imported with no employee: the name matched no one on the active Team
            Roster, or more than one person. Linking a row sets its employee on that row only. Uploading the same row again
            keeps the link; the name in another period is matched only once the Team Roster holds it.
          </DialogDescription>
        </DialogHeader>
        {open ? <UnmatchedList kind={kind} canLink={canLink} onLink={onLink} /> : null}
        <DialogFooter>
          <Button type="button" variant="outline" onClick={onClose}>Close</Button>
        </DialogFooter>
      </DialogContent>
    </Dialog>
  );
}

function UnmatchedList({ kind, canLink, onLink }: Pick<UnmatchedDialogProps, "kind" | "canLink" | "onLink">) {
  const table = useDataTable({ defaultSort: "Period", defaultDirection: "desc", defaultPageSize: 8 });
  const request = useMemo<Sfr3UnmatchedTableRequest>(() => ({ ...table.request, type: kind }), [table.request, kind]);
  const rows = useSfr3Unmatched(request);
  const data = rows.data?.data ?? [];

  return (
    <div className="min-w-0 space-y-3">
      <Input
        value={table.search} placeholder="Search…" aria-label="Search unmatched names" className="max-w-xs"
        onChange={(event) => { table.setSearch(event.target.value); table.onPageChange(1); }}
      />
      {rows.isError ? (
        <LoadError error={rows.error} what="the unmatched names" onRetry={() => void rows.refetch()} />
      ) : rows.isLoading ? (
        <div className="space-y-2" aria-busy="true" aria-label="Loading the unmatched names">{[0, 1, 2].map((i) => <Skeleton key={i} className="h-14 w-full" />)}</div>
      ) : data.length === 0 ? (
        <p className="rounded-lg border border-dashed px-4 py-6 text-center text-sm text-muted-foreground">
          {table.search.trim() ? "No unmatched name matches this search." : "Every current row has an employee."}
        </p>
      ) : (
        <ul className={cn("divide-y rounded-lg border", rows.isPlaceholderData && "opacity-60")} aria-busy={rows.isPlaceholderData || undefined}>
          {data.map((row) => (
            <li key={`${row.type}-${row.id}`} className="flex flex-wrap items-center gap-x-3 gap-y-1.5 px-3 py-2.5 text-sm">
              <div className="min-w-0 flex-1 basis-56">
                <p className="font-medium break-words">{row.systemName}</p>
                <p className="text-xs text-muted-foreground">{unmatchedFacts(row)}</p>
              </div>
              {canLink ? (
                <Button type="button" variant="outline" size="sm" onClick={() => onLink(row)} aria-label={`Link ${row.systemName}, ${unmatchedFacts(row)}`}>
                  <IconLink aria-hidden />Link
                </Button>
              ) : null}
            </li>
          ))}
        </ul>
      )}
      <ListPager page={table.page} pageSize={table.pageSize} total={rows.data?.recordsFiltered ?? 0} onPageChange={table.onPageChange} noun="unmatched rows" />
    </div>
  );
}
