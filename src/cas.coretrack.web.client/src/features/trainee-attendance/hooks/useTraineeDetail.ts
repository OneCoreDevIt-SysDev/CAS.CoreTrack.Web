import { useState } from "react";
import { useEvrAccess } from "@features/trainee-attendance/hooks/useEvrAccess";
import { EVR_PERMISSIONS } from "@features/trainee-attendance/lib/permissions";
import type { EvrTraineeDetailDto } from "@features/trainee-attendance/types";

type TraineeDialog = "extend" | "remove" | "remark" | null;

/**
 * What the Trainee Detail offers this viewer, and which dialog is open. Every write needs its permission, the server's
 * capability flag and a writable view (useEvrAccess), plus the enrolment state the server requires:
 * - Extend training (evr.enrol): an Active enrolment whose period did not end early (Finalising is still Active).
 * - Remove from Tracker (evr.enrol): an Active enrolment (BR-EVR-008: it becomes Excluded, nothing is deleted).
 * - Add remark (evr.note): any enrolment the viewer can see.
 */
export function useTraineeDetail(detail: EvrTraineeDetailDto) {
  const { can } = useEvrAccess();
  const [dialog, setDialog] = useState<TraineeDialog>(null);
  const t = detail.trainee;
  const active = t.enrolmentStatus === "Active";

  return {
    dialog,
    open: (next: Exclude<TraineeDialog, null>) => setDialog(next),
    close: () => setDialog(null),
    canExtend: can(EVR_PERMISSIONS.enrol) && active && !t.periodEndDate,
    canRemove: can(EVR_PERMISSIONS.enrol) && active,
    canAddRemark: can(EVR_PERMISSIONS.note),
  };
}
