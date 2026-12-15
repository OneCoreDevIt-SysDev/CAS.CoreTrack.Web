import { useMemo } from "react";
import { IconHistory, IconUpload, IconUserQuestion } from "@tabler/icons-react";
import { Button } from "@shared/components/ui/button";
import { Can } from "@shared/components/common/Can";
import { useIsReadOnlyView } from "@shared/coretrack/lib/readOnlyView";
import type { Sfr3DataDialogs } from "@features/sfr3/hooks/useSfr3DataDialogs";
import { SFR3_DATA_KINDS } from "@features/sfr3/lib/dataTabs";
import { SFR3_PERMISSIONS } from "@features/sfr3/lib/permissions";
import { useSfr3Unmatched } from "@features/sfr3/queries";
import type { Sfr3RowType, Sfr3UnmatchedTableRequest } from "@features/sfr3/types";

/**
 * Above the table: the read-only note (BR-SFR3-007) on the left; Import history, Unmatched names and the old Upload
 * button on the right. Unmatched names and Upload need `sfr3.create`; Upload also hides in a read-only view (an Admin
 * preview), where the server refuses writes.
 */
export function DataTabActions({ kind, dialogs }: { kind: Sfr3RowType; dialogs: Sfr3DataDialogs }) {
  const readOnly = useIsReadOnlyView();
  return (
    <div className="flex flex-wrap items-start justify-between gap-x-4 gap-y-2">
      <p className="max-w-prose min-w-0 flex-1 basis-64 text-xs text-muted-foreground">
        The current rows of every import, read-only. To correct a row, fix it in the SFR3 export and upload the file again.
      </p>
      <div className="flex flex-wrap gap-2">
        <Button type="button" variant="outline" size="sm" onClick={dialogs.openHistory}>
          <IconHistory aria-hidden />Import history
        </Button>
        <Can permission={SFR3_PERMISSIONS.create}>
          <UnmatchedButton kind={kind} onClick={dialogs.openUnmatched} />
          {readOnly ? null : (
            <Button type="button" size="sm" onClick={dialogs.openUpload}>
              <IconUpload aria-hidden />{SFR3_DATA_KINDS[kind].uploadLabel}
            </Button>
          )}
        </Can>
      </div>
    </div>
  );
}

/** "Unmatched names (n)": the count is the server's total for this table (one row is fetched for it). */
function UnmatchedButton({ kind, onClick }: { kind: Sfr3RowType; onClick: () => void }) {
  const request = useMemo<Sfr3UnmatchedTableRequest>(
    () => ({ draw: 1, start: 0, length: 1, sortColumn: "Period", sortDirection: "desc", type: kind }),
    [kind],
  );
  const count = useSfr3Unmatched(request).data?.recordsTotal;
  return (
    <Button type="button" variant="outline" size="sm" onClick={onClick}>
      <IconUserQuestion aria-hidden />Unmatched names
      {count !== undefined ? (
        <span className={count > 0 ? "rounded-full bg-amber-100 px-1.5 text-xs font-semibold text-amber-900 tabular-nums dark:bg-amber-950 dark:text-amber-100" : "text-xs text-muted-foreground tabular-nums"}>
          {count}
        </span>
      ) : null}
    </Button>
  );
}
