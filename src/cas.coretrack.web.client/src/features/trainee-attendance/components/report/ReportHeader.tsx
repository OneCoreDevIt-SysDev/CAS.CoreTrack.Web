import type { ReactNode } from "react";
import { IconFileDownload, IconFileSpark } from "@tabler/icons-react";
import { Link } from "react-router-dom";
import { Button } from "@shared/components/ui/button";
import { RecordPageShell } from "@shared/coretrack/components/RecordPageShell";
import { RowActionsMenu, type RowAction } from "@shared/coretrack/components/RowActionsMenu";
import { StatusBadge } from "@shared/coretrack/components/StatusBadge";
import { cn } from "@shared/lib/cn";
import { LevelBadge } from "@features/trainee-attendance/components/EvrBadges";
import { dateTime, shortDate } from "@features/trainee-attendance/lib/format";
import { traineePath } from "@features/trainee-attendance/lib/paths";
import { evrStatusTone, memoFailed, type ReportAbilities } from "@features/trainee-attendance/lib/reports";
import { reportSignatures, reportTimeline } from "@features/trainee-attendance/lib/reportView";
import type { EvrReportDetailDto } from "@features/trainee-attendance/types";

interface ReportHeaderProps {
  report: EvrReportDetailDto;
  can: ReportAbilities;
  actions: RowAction[];
  onOpenMemo: () => void;
  onRegenerateMemo: () => void;
  children: ReactNode;
}

function Notice({ tone = "neutral", children }: { tone?: "neutral" | "warning" | "danger"; children: ReactNode }) {
  const look = {
    neutral: "border-border bg-muted text-muted-foreground",
    warning: "border-amber-300 bg-amber-50 text-amber-900 dark:border-amber-800 dark:bg-amber-950 dark:text-amber-100",
    danger: "border-destructive/30 bg-destructive/5 text-foreground",
  }[tone];
  return <div role="status" className={cn("flex flex-wrap items-center gap-3 rounded-lg border px-4 py-2.5 text-sm", look)}>{children}</div>;
}

/** What the EVR's state asks of the reader: a memo to regenerate, a review flag, a cancellation. */
function Notices({ report, can, onRegenerateMemo }: Pick<ReportHeaderProps, "report" | "can" | "onRegenerateMemo">) {
  return (
    <>
      {memoFailed(report) ? (
        <Notice tone="danger">
          <p className="min-w-0 flex-1">
            <span className="font-semibold">The memo could not be generated.</span>{" "}
            {report.status === "Approved" ? "Regenerate it before issuing this EVR." : "Regenerate it to try again."}
          </p>
          {can.regenerateMemo ? <Button size="sm" variant="outline" onClick={onRegenerateMemo}><IconFileSpark aria-hidden />Regenerate memo</Button> : null}
        </Notice>
      ) : null}
      {report.needsReview && report.status !== "Cancelled" ? (
        <Notice tone="warning">
          {report.status === "Draft Ready"
            ? "This draft needs review: a correction changed the trainee's level. Cancel it, or ask an admin before approving."
            : "Needs review: a correction changed the trainee's level after this EVR was acted on."}
        </Notice>
      ) : null}
      {report.status === "Cancelled" ? (
        <Notice>Cancelled{report.cancelledAt ? ` on ${dateTime(report.cancelledAt)}` : ""}{report.cancelReason ? `: ${report.cancelReason}` : "."}</Notice>
      ) : null}
    </>
  );
}

/**
 * The EVR record page frame: the trainee with the EVR's status and level, the facts strip, the notices, the actions
 * (Open memo, then the row menu's lifecycle actions), and the Signatures side panel with the status timeline. A
 * Signed EVR shows the lock banner (it can only be cancelled or marked reviewed now).
 */
export function ReportHeader({ report, can, actions, onOpenMemo, onRegenerateMemo, children }: ReportHeaderProps) {
  return (
    <RecordPageShell
      recordLabel={`EVR ${report.referenceCode}`}
      person={{
        name: report.employeeName,
        subtitle: (
          <span className="flex flex-wrap items-center gap-2">
            <StatusBadge status={report.status} tone={evrStatusTone(report.status)} />
            <LevelBadge level={report.level} />
            <span>{[report.eid, report.employeePosition, report.departmentName, report.teamName].filter(Boolean).join(" · ")}</span>
            <Link to={traineePath(report.enrolmentId)} className="underline underline-offset-4">Trainee detail</Link>
          </span>
        ),
      }}
      notice={<Notices report={report} can={can} onRegenerateMemo={onRegenerateMemo} />}
      actions={
        <>
          {can.openMemo ? <Button variant="outline" size="sm" onClick={onOpenMemo}><IconFileDownload aria-hidden />Open memo</Button> : null}
          <RowActionsMenu label={report.referenceCode} actions={actions} />
        </>
      }
      facts={[
        { label: "Sanction", value: report.effectiveSanction },
        { label: "Trigger", value: report.triggerCounters },
        { label: "Created", value: shortDate(report.createdAt) },
        { label: "Issued", value: report.issuedDate ? shortDate(report.issuedDate) : "" },
        { label: "Memo", value: report.memoStatus === "None" ? "Not generated" : report.memoStatus },
        { label: "Signing", value: report.signingState ?? "" },
      ]}
      locked={report.status === "Signed"}
      lockMessage={
        <>
          <span className="font-semibold">This EVR is signed.</span>{" "}
          <span className="text-muted-foreground">The trainee has acknowledged it, so it can no longer be reverted or changed.</span>
        </>
      }
      signatures={{ signatures: reportSignatures(report), timeline: reportTimeline(report) }}
    >
      {children}
    </RecordPageShell>
  );
}
