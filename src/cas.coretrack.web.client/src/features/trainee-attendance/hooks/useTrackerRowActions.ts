import { IconEye, IconUserMinus } from "@tabler/icons-react";
import { useNavigate } from "react-router-dom";
import type { RowAction } from "@shared/coretrack/components/RowActionsMenu";
import { EVR_PERMISSIONS } from "@features/trainee-attendance/lib/permissions";
import { traineePath } from "@features/trainee-attendance/lib/paths";
import type { EvrTraineeRowDto } from "@features/trainee-attendance/types";

/**
 * The Tracker's row menu (prototype §2): View Trainee Detail | Remove from Tracker. Remove is offered only to an
 * evr.enrol holder whose capability flag agrees (`canRemove`), and only while the enrolment is Active (Finalising is
 * still Active), as the server's `ExcludeAsync` requires; its reason dialog is the confirmation. RowActionsMenu also
 * drops it in a read-only view.
 */
export function useTrackerRowActions({ canRemove, onRemove }: { canRemove: boolean; onRemove: (row: EvrTraineeRowDto) => void }) {
  const navigate = useNavigate();

  return (row: EvrTraineeRowDto): RowAction[] => [
    {
      id: "view", label: "View Trainee Detail", icon: IconEye, readonly: true,
      onSelect: () => void navigate(traineePath(row.enrolmentId)),
    },
    {
      id: "remove", label: "Remove from Tracker", icon: IconUserMinus, destructive: true, opensDialog: true,
      permission: EVR_PERMISSIONS.enrol,
      // BR-EVR-008: only an Active enrolment can be removed; nothing is deleted (Status Excluded).
      when: canRemove && row.enrolmentStatus === "Active",
      onSelect: () => onRemove(row),
    },
  ];
}
