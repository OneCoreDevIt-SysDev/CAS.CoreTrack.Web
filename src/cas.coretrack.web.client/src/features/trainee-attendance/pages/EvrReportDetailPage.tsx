import { ReportDialogs } from "@features/trainee-attendance/components/dialogs/ReportDialogs";
import { ReportHeader } from "@features/trainee-attendance/components/report/ReportHeader";
import { ReportLoader } from "@features/trainee-attendance/components/report/ReportLoader";
import {
  HistoryPanel, NotesPanel, SigningPanel, SnapshotPanel,
} from "@features/trainee-attendance/components/report/ReportPanels";
import { useReportDetail } from "@features/trainee-attendance/hooks/useReportDetail";
import type { EvrReportDetailDto } from "@features/trainee-attendance/types";

/**
 * The EVR detail (old EvrDetailDialog as a CoreTrack record page; route `/trainee-attendance/violation-reports/{id}`):
 * the snapshot with its occurrence dates, signing requests, notes (+ Add note), history, the memo, the Signatures panel
 * with the status timeline, and the same lifecycle actions as the row menu. Guarded by evr.view; an EVR out of scope
 * is a 404 and shows the not-found page.
 */
export default function EvrReportDetailPage() {
  return <ReportLoader>{(report) => <ReportDetail report={report} />}</ReportLoader>;
}

function ReportDetail({ report }: { report: EvrReportDetailDto }) {
  const page = useReportDetail(report);

  return (
    <div className="min-w-0">
      <ReportHeader
        report={report} can={page.can} actions={page.actions}
        onOpenMemo={page.openMemo} onRegenerateMemo={page.regenerateMemo}
      >
        <SnapshotPanel report={report} canOverride={page.can.override} onOverride={page.override} />
        <SigningPanel report={report} />
        <NotesPanel report={report} canAdd={page.canAddNote} onAdd={page.addNote} />
        <HistoryPanel report={report} />
      </ReportHeader>
      <ReportDialogs dialogs={page.dialogs} />
    </div>
  );
}
