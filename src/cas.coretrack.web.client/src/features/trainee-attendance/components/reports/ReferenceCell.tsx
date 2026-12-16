import { Link } from "react-router-dom";
import { StatusBadge } from "@shared/coretrack/components/StatusBadge";
import { reportPath } from "@features/trainee-attendance/lib/paths";
import { memoFailed } from "@features/trainee-attendance/lib/reports";
import type { EvrReportRowDto } from "@features/trainee-attendance/types";

/** The reference (opens the EVR detail) with its flags: Needs review, Manual and a memo that did not render. */
export function ReferenceCell({ row }: { row: EvrReportRowDto }) {
  return (
    <span className="flex flex-wrap items-center gap-1.5 whitespace-nowrap">
      <Link to={reportPath(row.reportId)} className="font-medium underline-offset-4 hover:underline focus-visible:underline">
        {row.referenceCode}
      </Link>
      {row.needsReview ? <StatusBadge status="Needs review" tone="warning" /> : null}
      {row.isManual ? <StatusBadge status="Manual" tone="neutral" /> : null}
      {memoFailed(row) ? <StatusBadge status="Memo failed" tone="danger" /> : null}
    </span>
  );
}
