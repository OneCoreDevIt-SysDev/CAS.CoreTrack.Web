import { toast } from "sonner";
import { useRecomputeEvrCertification } from "@features/trainee-attendance/queries";
import { EVR_LIMITS } from "@features/trainee-attendance/schema";
import type { EvrCertificationRowDto } from "@features/trainee-attendance/types";
import { ReasonDialog } from "@features/trainee-attendance/components/dialogs/ReasonDialog";

/**
 * Recompute Summary (old EvrReasonDialog on CertificationSummary.jsx): POST api/evr/certifications/{enrolmentId}/
 * recompute with the required reason (≤ 500). The server re-evaluates the frozen numbers with the enrolment's own rule
 * set and keeps the old values in history; a 404 (no summary yet) or 403 shows in the dialog. Renders nothing without
 * a row.
 */
export function RecomputeSummaryDialog({ row, onClose }: { row: EvrCertificationRowDto | null; onClose: () => void }) {
  const recompute = useRecomputeEvrCertification();
  if (!row) return null;

  return (
    <ReasonDialog
      title={`Recompute ${row.traineeName}'s summary`}
      description="Rebuilds the frozen numbers from current HRIS attendance for the same period. EVRs are not changed. The old values are kept in history."
      maxLength={EVR_LIMITS.reason}
      submitLabel="Recompute"
      pendingLabel="Recomputing…"
      fallback="The summary could not be recomputed. Please try again."
      onConfirm={async (reason) => {
        await recompute.mutateAsync({ id: row.enrolmentId, body: { reason } });
        toast.success(`${row.traineeName}'s certification summary was recomputed.`);
      }}
      onClose={onClose}
    />
  );
}
