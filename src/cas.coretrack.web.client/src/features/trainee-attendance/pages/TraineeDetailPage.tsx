import { AddRemarkDialog } from "@features/trainee-attendance/components/dialogs/AddRemarkDialog";
import { ExtendTrainingDialog } from "@features/trainee-attendance/components/dialogs/ExtendTrainingDialog";
import { RaiseEvrDialog } from "@features/trainee-attendance/components/dialogs/RaiseEvrDialog";
import { RemoveTraineeDialog } from "@features/trainee-attendance/components/dialogs/RemoveTraineeDialog";
import { ProgressPanel } from "@features/trainee-attendance/components/trainee/ProgressPanel";
import { TraineeHeader } from "@features/trainee-attendance/components/trainee/TraineeHeader";
import { TraineeLoader } from "@features/trainee-attendance/components/trainee/TraineeLoader";
import { TraineeTabs } from "@features/trainee-attendance/components/trainee/TraineeTabs";
import { useTraineeDetail } from "@features/trainee-attendance/hooks/useTraineeDetail";
import type { EvrTraineeDetailDto } from "@features/trainee-attendance/types";

/**
 * Trainee Detail (prototype §2; route `/trainee-attendance/trainee/{enrolmentId}`, ruling R21): why the trainee is at
 * their level. Header with status, level and facts; progress and counters; the tabs Day by day, Level events,
 * Violation reports, Remarks and Certification. Actions: Extend training and Remove from Tracker (evr.enrol), Add
 * remark (evr.note), Raise EVR (evr.edit). Guarded by evr.view; a trainee out of scope is a 404 and shows the
 * not-found page.
 */
export default function TraineeDetailPage() {
  return <TraineeLoader>{(detail) => <TraineeDetail detail={detail} />}</TraineeLoader>;
}

function TraineeDetail({ detail }: { detail: EvrTraineeDetailDto }) {
  const page = useTraineeDetail(detail);
  const { trainee } = detail;

  return (
    <div className="min-w-0">
      <TraineeHeader
        detail={detail}
        canExtend={page.canExtend}
        canRemove={page.canRemove}
        onExtend={() => page.open("extend")}
        onRemove={() => page.open("remove")}
      >
        <ProgressPanel detail={detail} />
        <TraineeTabs
          detail={detail} canAddRemark={page.canAddRemark} onAddRemark={() => page.open("remark")}
          canRaise={page.canRaise} onRaise={() => page.open("raise")}
        />
      </TraineeHeader>

      {page.dialog === "extend" ? <ExtendTrainingDialog trainee={trainee} onClose={page.close} /> : null}
      {page.dialog === "remark" ? <AddRemarkDialog trainee={trainee} onClose={page.close} /> : null}
      {page.dialog === "raise" ? <RaiseEvrDialog trainee={trainee} levels={detail.levels} onClose={page.close} /> : null}
      <RemoveTraineeDialog trainee={page.dialog === "remove" ? trainee : null} onClose={page.close} />
    </div>
  );
}
