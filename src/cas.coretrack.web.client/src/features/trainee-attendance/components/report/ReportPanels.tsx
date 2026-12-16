import type { ReactNode } from "react";
import { IconAdjustmentsHorizontal, IconMessagePlus } from "@tabler/icons-react";
import { Button } from "@shared/components/ui/button";
import { StatusBadge } from "@shared/coretrack/components/StatusBadge";
import { Panel } from "@features/scorecards/components/RecordPanels";
import { dateTime, formatScore, plural, shortDate } from "@features/trainee-attendance/lib/format";
import { historyAction, historyText } from "@features/trainee-attendance/lib/reportView";
import type { EvrReportDetailDto, EvrSigningRequestDto } from "@features/trainee-attendance/types";

function Row({ label, children }: { label: string; children: ReactNode }) {
  return (
    <div className="grid gap-0.5 sm:grid-cols-[12rem_minmax(0,1fr)] sm:gap-3">
      <dt className="text-sm text-muted-foreground">{label}</dt>
      <dd className="min-w-0 text-sm break-words whitespace-pre-wrap">{children || "—"}</dd>
    </div>
  );
}

const Empty = ({ children }: { children: ReactNode }) => (
  <p className="rounded-md border border-dashed py-6 text-center text-sm text-muted-foreground">{children}</p>
);

/**
 * The EVR as recorded (old EvrDetailDialog's snapshot): sanction, basis, counters, score and the occurrence dates.
 * Override (ruling R34) sits here, beside the sanction and policy basis it changes; the caller decides when it shows.
 */
export function SnapshotPanel({ report: r, canOverride = false, onOverride }: {
  report: EvrReportDetailDto; canOverride?: boolean; onOverride?: () => void;
}) {
  return (
    <Panel title="Violation">
      {canOverride && onOverride ? (
        <Button type="button" variant="outline" size="sm" onClick={onOverride}>
          <IconAdjustmentsHorizontal aria-hidden />Override
        </Button>
      ) : null}
      <dl className="space-y-2.5">
        <Row label="Sanction">{r.sanctionOverride ? `${r.sanctionOverride} (override of ${r.sanctionName})` : r.sanctionName}</Row>
        <Row label="Policy basis">{r.policyBasisOverride || r.policyBasis}</Row>
        {r.overrideReason ? <Row label="Override reason">{r.overrideReason}</Row> : null}
        {r.manualJustification ? <Row label="Manual justification">{r.manualJustification}</Row> : null}
        <Row label="Trigger">{r.triggerCounters}</Row>
        <Row label="Counts">{`${plural(r.absenceCount, "absence")} · ${plural(r.lateCount, "late")} · ${r.lateMinutesTotal} late minutes`}</Row>
        <Row label="Attendance score">{formatScore({ hasBeenEvaluated: true, scorePercent: r.scorePercent, scorePoints: r.scorePoints })}</Row>
        <Row label="Previous level">{r.previousLevel > 0 ? `Level ${r.previousLevel}` : "Clean"}</Row>
        <Row label="Skipped / superseded">{`${r.skippedLevels || "none"} / ${r.supersededLevels || "none"}`}</Row>
        <Row label="Occurrence dates">
          {r.occurrenceDates.length ? (
            <ul className="flex flex-wrap gap-1.5" aria-label="Occurrence dates">
              {r.occurrenceDates.map((d) => <li key={d} className="rounded-full border px-2 py-0.5 text-xs tabular-nums">{shortDate(d)}</li>)}
            </ul>
          ) : null}
        </Row>
      </dl>
    </Panel>
  );
}

function RequestItem({ q }: { q: EvrSigningRequestDto }) {
  const tone = q.status === "Active" ? "warning" : q.status === "Completed" ? "success" : "neutral";
  return (
    <li className="space-y-1 p-3 text-sm">
      <div className="flex flex-wrap items-center gap-2">
        <StatusBadge status={q.status} tone={tone} />
        <span className="font-medium">{q.headName}</span>
        <span className="break-all text-muted-foreground">{q.headEmail}</span>
      </div>
      <p className="text-muted-foreground">
        Sent {dateTime(q.sentAt)} by {q.sentByName ?? "—"}
        {q.lastSentAt !== q.sentAt ? ` · last sent ${dateTime(q.lastSentAt)}` : ""}
      </p>
      {q.ccEmails.length ? <p className="break-words text-muted-foreground">Cc: {q.ccEmails.join(", ")}</p> : null}
      {q.completedAt ? <p className="text-muted-foreground">Completed {dateTime(q.completedAt)}</p> : null}
      {q.voidedAt ? (
        <p className="break-words text-muted-foreground">Voided {dateTime(q.voidedAt)}{q.voidedByName ? ` by ${q.voidedByName}` : ""}{q.voidReason ? `: ${q.voidReason}` : ""}</p>
      ) : null}
    </li>
  );
}

/** The signing requests, oldest first, and the trainee's explanation given when they signed. */
export function SigningPanel({ report }: { report: EvrReportDetailDto }) {
  return (
    <Panel title={report.signingState ? `Signing · ${report.signingState}` : "Signing"}>
      {report.signingRequests.length === 0 ? <Empty>Not sent for signing.</Empty> : (
        <ul className="divide-y rounded-md border" aria-label="Signing requests">
          {report.signingRequests.map((q) => <RequestItem key={q.signingRequestId} q={q} />)}
        </ul>
      )}
      {report.traineeExplanation ? <dl><Row label="Trainee's explanation">{report.traineeExplanation}</Row></dl> : null}
    </Panel>
  );
}

/** Notes, newest first, with Add note (evr.note) on any status. */
export function NotesPanel({ report, canAdd, onAdd }: { report: EvrReportDetailDto; canAdd: boolean; onAdd: () => void }) {
  const notes = [...report.notes].sort((a, b) => b.createdAt.localeCompare(a.createdAt));
  return (
    <Panel title={`Notes (${notes.length})`}>
      {canAdd ? <Button variant="outline" size="sm" onClick={onAdd}><IconMessagePlus aria-hidden />Add note</Button> : null}
      {notes.length === 0 ? <Empty>No notes yet.</Empty> : (
        <ul className="divide-y rounded-md border" aria-label="Notes">
          {notes.map((n) => (
            <li key={n.reportNoteId} className="space-y-1 p-3">
              <p className="text-xs text-muted-foreground"><span className="font-medium text-foreground">{n.createdByName ?? "—"}</span> · {dateTime(n.createdAt)}</p>
              <p className="text-sm break-words whitespace-pre-wrap">{n.note}</p>
            </li>
          ))}
        </ul>
      )}
    </Panel>
  );
}

/** Every history row of the EVR, newest first, with the reason or detail it carries. */
export function HistoryPanel({ report }: { report: EvrReportDetailDto }) {
  return (
    <Panel title="History">
      {report.history.length === 0 ? <Empty>No history yet.</Empty> : (
        <ol className="space-y-2" aria-label="History">
          {report.history.map((h, i) => {
            const text = historyText(h);
            return (
              <li key={`${h.action}-${h.performedAt}-${i}`} className="text-sm">
                <span className="text-muted-foreground tabular-nums">{dateTime(h.performedAt)}</span> · <span className="font-medium">{historyAction(h.action)}</span>
                {text ? <span className="break-words text-muted-foreground"> — {text}</span> : null}
              </li>
            );
          })}
        </ol>
      )}
    </Panel>
  );
}
