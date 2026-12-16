import { toast } from "sonner";
import { useExcludeEvrTrainee } from "@features/trainee-attendance/queries";
import { EVR_LIMITS } from "@features/trainee-attendance/schema";
import type { EvrTraineeRowDto } from "@features/trainee-attendance/types";
import { ReasonDialog } from "@features/trainee-attendance/components/dialogs/ReasonDialog";

/**
 * Remove from Tracker (old ExcludeTraineeDialog): PUT api/evr/trainees/{id}/exclude with the required reason. Nothing
 * is deleted (BR-EVR-008): the enrolment becomes Excluded, shown as Removed, and its pending level events are withdrawn.
 * The server answers 409 when the trainee is no longer Active. Renders nothing without a trainee.
 */
export function RemoveTraineeDialog({ trainee, onClose }: { trainee: EvrTraineeRowDto | null; onClose: () => void }) {
  const exclude = useExcludeEvrTrainee();
  if (!trainee) return null;

  return (
    <ReasonDialog
      title={`Remove ${trainee.employeeName} from the Tracker`}
      description="Stops attendance tracking for this trainee. Their pending level events are withdrawn and they will not be enrolled again automatically. The record stays under the Removed status."
      maxLength={EVR_LIMITS.enrolReason}
      submitLabel="Remove from Tracker"
      pendingLabel="Removing…"
      destructive
      fallback="The trainee could not be removed. Please try again."
      onConfirm={async (reason) => {
        await exclude.mutateAsync({ id: trainee.enrolmentId, body: { reason } });
        toast.success(`${trainee.employeeName} was removed from the Tracker.`);
      }}
      onClose={onClose}
    />
  );
}
