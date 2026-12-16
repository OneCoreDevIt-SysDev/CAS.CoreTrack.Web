import { IconCalculator, IconEye } from "@tabler/icons-react";
import { useNavigate } from "react-router-dom";
import type { RowAction } from "@shared/coretrack/components/RowActionsMenu";
import { EVR_PERMISSIONS } from "@features/trainee-attendance/lib/permissions";
import { traineePath } from "@features/trainee-attendance/lib/paths";
import type { EvrCertificationRowDto } from "@features/trainee-attendance/types";

/**
 * The Certification Summary's row menu (prototype §2): View Trainee Detail, Recompute Summary. Recompute is offered to
 * an evr.settings holder whose capability flag agrees (`canRecompute`), and only on a frozen summary: the server
 * answers 404 for a trainee still in training. RowActionsMenu also drops it in a read-only view.
 */
export function useCertificationRowActions({ canRecompute, onRecompute }: {
  canRecompute: boolean;
  onRecompute: (row: EvrCertificationRowDto) => void;
}) {
  const navigate = useNavigate();

  return (row: EvrCertificationRowDto): RowAction[] => [
    {
      id: "view", label: "View Trainee Detail", icon: IconEye, readonly: true,
      onSelect: () => void navigate(traineePath(row.enrolmentId)),
    },
    {
      id: "recompute", label: "Recompute Summary", icon: IconCalculator, permission: EVR_PERMISSIONS.settings,
      // BR-EVR-006: only a finalised summary is recomputed, with the enrolment's own rule set.
      when: canRecompute && row.isFinalised,
      onSelect: () => onRecompute(row),
    },
  ];
}
