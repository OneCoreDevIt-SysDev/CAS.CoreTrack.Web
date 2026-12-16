import { StatusBadge } from "@shared/coretrack/components/StatusBadge";
import { LevelBadge } from "@features/trainee-attendance/components/EvrBadges";
import { SimpleTable, type SimpleColumn } from "@features/trainee-attendance/components/common/SimpleTable";
import { shortDate } from "@features/trainee-attendance/lib/format";
import { evrStatusTone, signingStateTone } from "@features/trainee-attendance/lib/reports";
import type { EvrTraineeReportDto } from "@features/trainee-attendance/types";

const dash = <span className="text-muted-foreground">—</span>;

const COLUMNS: SimpleColumn<EvrTraineeReportDto>[] = [
  {
    id: "reference", header: "Reference",
    cell: (r) => (
      <span className="flex flex-wrap items-center gap-1.5 whitespace-nowrap">
        <span className="font-medium">{r.referenceCode}</span>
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

/**
 * Violation reports (old TraineeEvrsTable), read-only here: the EVRs drafted from level events or raised by hand,
 * newest first, Cancelled ones included with their reason as the tooltip. The lifecycle actions, the memo and the EVR
 * detail live on the Violation Reports page (Task 3b).
 */
export function TraineeReportsTab({ reports }: { reports: readonly EvrTraineeReportDto[] }) {
  return (
    <div className="space-y-3">
      <p className="text-sm text-muted-foreground">EVRs drafted from level events or raised by hand.</p>
      <SimpleTable
        caption="Violation reports" columns={COLUMNS} rows={reports} rowKey={(r) => r.reportId}
        emptyMessage="No violation reports for this trainee." pageSize={10} noun="reports"
      />
    </div>
  );
}
