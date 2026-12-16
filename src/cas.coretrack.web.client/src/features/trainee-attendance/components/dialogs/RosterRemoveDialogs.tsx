import type { ReactNode } from "react";
import { useForm } from "react-hook-form";
import { toast } from "sonner";
import { useDialogSubmit } from "@features/trainee-attendance/hooks/useDialogSubmit";
import { plural } from "@features/trainee-attendance/lib/format";
import { useDeleteEvrRosterTeam, useRemoveEvrAssignment } from "@features/trainee-attendance/queries";
import type { EvrEmployeeRosterDto, EvrRosterTeamDto } from "@features/trainee-attendance/types";
import { EvrDialogShell } from "@features/trainee-attendance/components/dialogs/EvrDialogShell";

interface ConfirmProps {
  title: string;
  description: ReactNode;
  submitLabel: string;
  pendingLabel: string;
  fallback: string;
  run: () => Promise<unknown>;
  onClose: () => void;
}

/**
 * A field-less confirmation on the EVR dialog shell, so the server's refusal (a 409 such as "This team still has 3
 * member(s)…", a 404 for something already removed, a 403) shows inside the dialog rather than as a toast, and the
 * lists refresh. The dialog itself is the confirmation, so the row menu does not ask first (`opensDialog`).
 */
function RosterConfirmDialog({ title, description, submitLabel, pendingLabel, fallback, run, onClose }: ConfirmProps) {
  const form = useForm();
  const dialog = useDialogSubmit(form, { fields: [], run, fallback, onClose });
  return (
    <EvrDialogShell
      title={title} description={description} submitLabel={submitLabel} pendingLabel={pendingLabel} destructive
      isSubmitting={dialog.isSubmitting} failure={dialog.failure} onSubmit={dialog.submit} onClose={dialog.close}
    >
      {null}
    </EvrDialogShell>
  );
}

/**
 * Remove from Team: DELETE api/evr/employee-rosters/{id}. Soft on the server (the assignment is no longer active and
 * stays on record, BR-EVR-007); the employee drops out of their lead's reach until assigned again. Renders nothing
 * without a row.
 */
export function RemoveFromTeamDialog({ row, onClose }: { row: EvrEmployeeRosterDto | null; onClose: () => void }) {
  const remove = useRemoveEvrAssignment();
  if (!row || row.employeeRosterId === null || row.employeeRosterId === undefined) return null;
  const id = row.employeeRosterId;
  const team = row.teamName ?? "their team";

  return (
    <RosterConfirmDialog
      title={`Remove ${row.employeeName} from ${team}?`}
      description={`${row.employeeName} will be removed from ${team} and their team lead will no longer reach their records. You can assign them to a team again later.`}
      submitLabel="Remove from Team" pendingLabel="Removing…"
      fallback="The employee could not be removed from the team. Please try again."
      run={async () => {
        await remove.mutateAsync(id);
        toast.success(`${row.employeeName} was removed from ${team}.`);
      }}
      onClose={onClose}
    />
  );
}

/**
 * Delete Team: DELETE api/evr/roster-teams/{id}. Soft on the server (the team is no longer available); refused with 409
 * while the team still has members, which the dialog shows. Renders nothing without a team.
 */
export function DeleteTeamDialog({ team, onClose }: { team: EvrRosterTeamDto | null; onClose: () => void }) {
  const remove = useDeleteEvrRosterTeam();
  if (!team) return null;

  return (
    <RosterConfirmDialog
      title={`Delete team ${team.teamName}?`}
      description={
        <>
          The team will be removed and will no longer be available. A team that still has members can't be deleted: move
          or remove them first.
          {team.memberCount > 0 ? <> This team has {plural(team.memberCount, "member")}.</> : null}
        </>
      }
      submitLabel="Delete Team" pendingLabel="Deleting…"
      fallback="The team could not be deleted. Please try again."
      run={async () => {
        await remove.mutateAsync(team.teamId);
        toast.success(`Team ${team.teamName} was deleted.`);
      }}
      onClose={onClose}
    />
  );
}
