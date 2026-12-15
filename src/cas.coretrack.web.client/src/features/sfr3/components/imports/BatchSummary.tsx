import { StatusBadge } from "@shared/coretrack/components/StatusBadge";
import { cn } from "@shared/lib/cn";
import { batchCounts, issueKind, issueRowCount, truncatedIssuesNote } from "@features/sfr3/lib/imports";
import type { Sfr3ImportBatchDetailDto, Sfr3ImportBatchDto } from "@features/sfr3/types";

/** The five counts (BR-SFR3-006) as tiles: two per row on a phone, five across from `sm`. */
export function BatchCounts({ batch }: { batch: Sfr3ImportBatchDto }) {
  return (
    <dl className="grid grid-cols-2 gap-2 min-[480px]:grid-cols-3 sm:grid-cols-5">
      {batchCounts(batch).map((count) => (
        <div
          key={count.key}
          className={cn("min-w-0 rounded-lg border px-3 py-2", count.attention ? "border-amber-300 bg-amber-50 dark:border-amber-800 dark:bg-amber-950/40" : "bg-card")}
        >
          <dt className="text-xs font-medium text-muted-foreground">{count.label}</dt>
          <dd className="text-xl font-semibold tabular-nums">{count.value}</dd>
          <dd className="text-[11px] leading-tight text-muted-foreground">{count.hint}</dd>
        </div>
      ))}
    </dl>
  );
}

/**
 * The batch's issues in row order: the spreadsheet row as Excel numbers it, the column, the kind as a word (colour only
 * repeats it) and the server's message. Every rejected row is counted in the tiles (BR-SFR3-006); the server lists at
 * most the first 1,000 issues (ruling R26), and says so here when there are more.
 */
export function IssueList({ batch }: { batch: Pick<Sfr3ImportBatchDetailDto, "issues" | "issueCount" | "issuesTruncated"> }) {
  const { issues } = batch;
  if (issues.length === 0) {
    return <p className="rounded-lg border border-dashed px-4 py-6 text-center text-sm text-muted-foreground">Every row was read without a problem.</p>;
  }
  const rows = issueRowCount(issues);
  const total = batch.issuesTruncated ? batch.issueCount : issues.length;
  const truncated = truncatedIssuesNote(batch);
  return (
    <section aria-labelledby="sfr3-issues-title" className="space-y-2">
      <h3 id="sfr3-issues-title" className="text-sm font-semibold">
        Rows to review{" "}
        <span className="font-normal text-muted-foreground">
          ({total.toLocaleString("en-US")} {total === 1 ? "issue" : "issues"}
          {truncated ? "" : <> on {rows} {rows === 1 ? "row" : "rows"}</>})
        </span>
      </h3>
      {truncated ? (
        <p role="note" className="rounded-lg border border-amber-300 bg-amber-50 px-3 py-2 text-sm dark:border-amber-800 dark:bg-amber-950/40">
          {truncated}
        </p>
      ) : null}
      <ol className="divide-y rounded-lg border">
        {issues.map((issue, index) => {
          const kind = issueKind(issue.kind);
          return (
            <li key={`${issue.row}-${issue.field}-${index}`} className="space-y-1 px-3 py-2 text-sm">
              <div className="flex flex-wrap items-center gap-x-2 gap-y-1">
                <span className="font-semibold tabular-nums">Row {issue.row}</span>
                <code className="rounded bg-muted px-1.5 py-0.5 text-xs break-all">{issue.field}</code>
                <StatusBadge status={kind.label} tone={kind.tone} className="ml-auto" />
              </div>
              <p className="break-words text-muted-foreground">{issue.message}</p>
            </li>
          );
        })}
      </ol>
    </section>
  );
}
