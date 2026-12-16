import { IconFilePlus } from "@tabler/icons-react";
import { Link } from "react-router-dom";
import { Button } from "@shared/components/ui/button";
import { StatusBadge } from "@shared/coretrack/components/StatusBadge";
import { LevelBadge } from "@features/trainee-attendance/components/EvrBadges";
import { SimpleTable, type SimpleColumn } from "@features/trainee-attendance/components/common/SimpleTable";
import { shortDate } from "@features/trainee-attendance/lib/format";
import { reportPath } from "@features/trainee-attendance/lib/paths";
import { evrStatusTone, signingStateTone } from "@features/trainee-attendance/lib/reports";
import type { EvrTraineeReportDto } from "@features/trainee-attendance/types";

const dash = <span className="text-muted-foreground">—</span>;

const COLUMNS: SimpleColumn<EvrTraineeReportDto>[] = [
  {
    id: "reference", header: "Reference",
    cell: (r) => (
      <span className="flex flex-wrap items-center gap-1.5 whitespace-nowrap">
        <Link to={reportPath(r.reportId)} className="font-medium underline-offset-4 hover:underline focus-visible:underline">
          {r.referenceCode}
        </Link>
        {r.needsReview ? <StatusBadge status="Needs review" tone="warning" /> : null}
        {r.isManual ? <StatusBadge status="Manual" tone="neutral" /> : null}
      </span>
    ),
  },
  { id: "level", header: "Level", cell: (r) => <LevelBadge level={r.level} /> },
  { id: "sanction", header: "Sanction", cell: (r) => r.effectiveSanction || dash },
  {
    id: "status", header: "Status",
    cell: (r) => (
      <span title={r.cancelReason ?? undefined}>
        <StatusBadge status={r.status} tone={evrStatusTone(r.status)} />
      </span>
    ),
  },
  { id: "signing", header: "Signing", cell: (r) => (r.signingState ? <StatusBadge status={r.signingState} tone={signingStateTone(r.signingState)} /> : dash) },
  { id: "created", header: "Created", cell: (r) => <span className="whitespace-nowrap">{shortDate(r.createdAt)}</span> },
];

interface TraineeReportsTabProps {
  reports: readonly EvrTraineeReportDto[];
  /** Offer Raise EVR (evr.edit, writable view, an Active enrolment whose period has not ended). */
  canRaise: boolean;
  onRaise: () => void;
}

/**
 * Violation reports (old TraineeEvrsTable): the EVRs drafted from level events or raised by hand, newest first,
 * Cancelled ones included with their reason as the tooltip. Each reference opens the EVR detail, where the lifecycle
 * actions and the memo live. Raise EVR (old TraineeDetail) creates a manual draft.
 */
export function TraineeReportsTab({ reports, canRaise, onRaise }: TraineeReportsTabProps) {
  return (
    <div className="space-y-3">
      <div className="flex flex-wrap items-center justify-between gap-2">
        <p className="text-sm text-muted-foreground">EVRs drafted from level events or raised by hand.</p>
        {canRaise ? <Button variant="outline" size="sm" onClick={onRaise}><IconFilePlus aria-hidden />Raise EVR</Button> : null}
      </div>
      <SimpleTable
        caption="Violation reports" columns={COLUMNS} rows={reports} rowKey={(r) => r.reportId}
        emptyMessage="No violation reports for this trainee." pageSize={10} noun="reports"
      />
    </div>
  );
}
