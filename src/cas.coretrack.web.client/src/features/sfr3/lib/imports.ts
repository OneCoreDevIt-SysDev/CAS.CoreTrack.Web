/**
 * Wording for an import batch (BR-SFR3-006): its five counts and its row issues, as the import result dialog and the
 * history list show them. The counts and the issues are the server's; nothing here recounts a file. Pure: no React.
 */
import type { StatusTone } from "@shared/coretrack/lib/status";
import type { DropDownDto } from "@shared/types/api.types";
import { formatAggregateMonth, formatStartOfPeriod } from "@shared/coretrack/lib/sfr3";
import { shiftTime } from "@features/scorecards/lib/format";
import { formatScore } from "@features/sfr3/lib/format";
import type { Sfr3ImportBatchDetailDto, Sfr3ImportBatchDto, Sfr3ImportIssueDto, Sfr3UnmatchedRowDto } from "@features/sfr3/types";

export interface BatchCount {
  key: "rowsRead" | "rowsImported" | "rowsUpdated" | "rowsUnmatched" | "rowsRejected";
  label: string;
  hint: string;
  value: number;
  /** A count that needs a look (rejected or unmatched rows) when it is not 0. */
  attention: boolean;
}

/**
 * The batch's counts in the module doc's order: read = imported + rejected; updated and unmatched are part of imported.
 *
 * @example
 * batchCounts({ rowsRead: 24, rowsImported: 21, rowsUpdated: 18, rowsUnmatched: 2, rowsRejected: 3, ... })
 * // → [Rows read 24, Imported 21, Replaced 18, Unmatched 2 (attention), Rejected 3 (attention)]
 */
export function batchCounts(batch: Sfr3ImportBatchDto): BatchCount[] {
  return [
    { key: "rowsRead", label: "Rows read", hint: "Data rows in the file", value: batch.rowsRead, attention: false },
    { key: "rowsImported", label: "Imported", hint: "Saved as the current rows", value: batch.rowsImported, attention: false },
    { key: "rowsUpdated", label: "Replaced", hint: "Imported over an earlier copy", value: batch.rowsUpdated, attention: false },
    { key: "rowsUnmatched", label: "Unmatched", hint: "Imported with no employee", value: batch.rowsUnmatched, attention: batch.rowsUnmatched > 0 },
    { key: "rowsRejected", label: "Rejected", hint: "Not imported", value: batch.rowsRejected, attention: batch.rowsRejected > 0 },
  ];
}

interface IssueKindCopy {
  label: string;
  tone: StatusTone;
}

/** `Sfr3IssueKinds`: Rejected and Duplicate rows were not imported; an Ambiguous name was imported with no employee. */
const ISSUE_KINDS: Record<string, IssueKindCopy> = {
  Rejected: { label: "Rejected", tone: "danger" },
  Duplicate: { label: "Duplicate", tone: "warning" },
  Ambiguous: { label: "Ambiguous name", tone: "info" },
};

/**
 * @example
 * issueKind("Ambiguous") // → { label: "Ambiguous name", tone: "info" }
 * issueKind("Other")     // → { label: "Other", tone: "neutral" }
 */
export function issueKind(kind: string): IssueKindCopy {
  return ISSUE_KINDS[kind] ?? { label: kind, tone: "neutral" };
}

/**
 * How many distinct spreadsheet rows the issues name (a row can fail on more than one column).
 *
 * @example
 * issueRowCount([{ row: 9, ... }, { row: 9, ... }, { row: 14, ... }]) // → 2
 */
export function issueRowCount(issues: readonly Sfr3ImportIssueDto[]): number {
  return new Set(issues.map((issue) => issue.row)).size;
}

/**
 * The note shown when the server listed only the first issues of a batch (ruling R26: at most 1,000 are stored), or null
 * when every issue is listed. The counts above it (Rejected, Unmatched) are always the true totals.
 *
 * @example
 * truncatedIssuesNote({ issues: [...1000], issueCount: 1003, issuesTruncated: true })
 * // → "Showing the first 1,000 of 1,003 issues. The counts above include every row."
 * truncatedIssuesNote({ issues: [...3], issueCount: 3, issuesTruncated: false }) // → null
 */
export function truncatedIssuesNote(batch: Pick<Sfr3ImportBatchDetailDto, "issues" | "issueCount" | "issuesTruncated">): string | null {
  if (!batch.issuesTruncated) return null;
  const shown = batch.issues.length.toLocaleString("en-US");
  const total = batch.issueCount.toLocaleString("en-US");
  return `Showing the first ${shown} of ${total} issues. The counts above include every row.`;
}

/**
 * The batch's type as the tabs name it.
 *
 * @example
 * importTypeLabel("SCORECARD_AGGREGATES") // → "Scorecard Aggregate"
 */
export function importTypeLabel(type: string): string {
  return type === "PERFORMANCE_METRICS" ? "Performance Metrics" : type === "SCORECARD_AGGREGATES" ? "Scorecard Aggregate" : type;
}

/**
 * What the batch was, when (Manila wall-clock time, ADR 0009) and who imported it.
 *
 * @example
 * batchByline({ importType: "SCORECARD_AGGREGATES", importedAt: "2026-11-03T09:20:00", importedByName: "Ana Cruz", ... })
 * // → "Scorecard Aggregate · 11/03/2026 09:20 AM · Ana Cruz"
 */
export function batchByline(batch: Sfr3ImportBatchDto): string {
  return [importTypeLabel(batch.importType), shiftTime(batch.importedAt), batch.importedByName].filter(Boolean).join(" · ");
}

/**
 * An unmatched row in one line: its period as its table shows it, the cadence, the team (and sub-team) and the score.
 *
 * @example
 * unmatchedFacts({ type: "aggregates", period: "2026-09-01", cadence: "Monthly", team: "Support", performanceScore: 54, ... })
 * // → "Sep 2026 · Monthly · Support · Score 54"
 */
export function unmatchedFacts(row: Sfr3UnmatchedRowDto): string {
  const period = row.type === "aggregates" ? formatAggregateMonth(row.period) : formatStartOfPeriod(row.period);
  const team = row.subTeam ? `${row.team} / ${row.subTeam}` : row.team;
  return [period, row.cadence, team, `Score ${formatScore(row.performanceScore)}`].join(" · ");
}

/**
 * The link picker's employees with the employee id added to any name that appears twice, so two people with the same
 * name (the usual reason a row is unmatched, BR-SFR3-004) can be told apart.
 *
 * @example
 * distinctNames([{ id: 2701, name: "Hugo Salazar" }, { id: 2702, name: "Hugo Salazar" }, { id: 2502, name: "Tess Morales" }])
 * // → [{ id: 2701, name: "Hugo Salazar (ID 2701)" }, { id: 2702, name: "Hugo Salazar (ID 2702)" }, { id: 2502, name: "Tess Morales" }]
 */
export function distinctNames(options: readonly DropDownDto[] | undefined): DropDownDto[] | undefined {
  if (!options) return undefined;
  const key = (name: string) => name.trim().toLowerCase();
  const counts = new Map<string, number>();
  options.forEach((o) => counts.set(key(o.name), (counts.get(key(o.name)) ?? 0) + 1));
  return options.map((o) => ((counts.get(key(o.name)) ?? 0) > 1 ? { id: o.id, name: `${o.name} (ID ${o.id})` } : o));
}
