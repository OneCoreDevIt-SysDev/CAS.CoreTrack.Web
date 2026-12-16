import { useForm, useWatch } from "react-hook-form";
import { yupResolver } from "@hookform/resolvers/yup";
import { toast } from "sonner";
import { useDialogSubmit } from "@features/trainee-attendance/hooks/useDialogSubmit";
import { isAssigned, withCurrent } from "@features/trainee-attendance/lib/teamRoster";
import { useAssignEvrEmployee, useEvrTeamLeadCandidates, useUpdateEvrAssignment } from "@features/trainee-attendance/queries";
import { assignmentSchema, type AssignmentValues } from "@features/trainee-attendance/schema";
import type { EvrEmployeeRosterDto, EvrRosterTeamDto } from "@features/trainee-attendance/types";

const FIELDS = Object.keys(assignmentSchema.fields);

/**
 * Assign to Team / Edit Assignment (old EmployeeRosterFormDialog): the employee is the row's and never changes; the
 * team is required; the own team lead is optional (none = the team's default lead reaches the employee). Picking a
 * team fills an empty Team Lead with that team's default lead, as the old dialog did. POST api/evr/employee-rosters
 * for an unassigned employee, PUT api/evr/employee-rosters/{id} otherwise. The server's 409s (a deleted team, an
 * employee or lead no longer active, already assigned) show in the dialog (rulings R27-R29); a reassignment keeps the
 * employee's SFR3 system name on the server (R28), so nothing extra is sent.
 */
export function useAssignmentForm(row: EvrEmployeeRosterDto, teams: readonly EvrRosterTeamDto[], onClose: () => void) {
  const editing = isAssigned(row);
  const assign = useAssignEvrEmployee();
  const update = useUpdateEvrAssignment();
  const candidates = useEvrTeamLeadCandidates(true);
  const form = useForm<AssignmentValues>({
    resolver: yupResolver(assignmentSchema),
    defaultValues: { employeeId: row.employeeId, teamId: row.teamId ?? 0, teamLeadId: row.teamLeadId ?? 0 },
  });
  const [teamId, teamLeadId] = useWatch({ control: form.control, name: ["teamId", "teamLeadId"] });
  const team = teams.find((t) => t.teamId === teamId) ?? null;

  const dialog = useDialogSubmit(form, {
    fields: FIELDS,
    fallback: "The assignment could not be saved. Please try again.",
    onClose,
    run: async (values) => {
      const lead = values.teamLeadId > 0 ? values.teamLeadId : null;
      const teamName = teams.find((t) => t.teamId === values.teamId)?.teamName ?? "the team";
      if (editing) {
        await update.mutateAsync({ id: row.employeeRosterId as number, body: { teamId: values.teamId, teamLeadId: lead } });
        toast.success(`${row.employeeName}'s assignment was updated.`);
      } else {
        await assign.mutateAsync({ employeeId: row.employeeId, teamId: values.teamId, teamLeadId: lead });
        toast.success(`${row.employeeName} was assigned to ${teamName}.`);
      }
    },
  });

  function changeTeam(id: number | null) {
    form.setValue("teamId", id ?? 0, { shouldValidate: form.formState.isSubmitted });
    const next = teams.find((t) => t.teamId === id);
    const fallbackLead = next?.defaultTeamLeadId;
    if (form.getValues("teamLeadId") === 0 && fallbackLead && fallbackLead !== row.employeeId) {
      form.setValue("teamLeadId", fallbackLead, { shouldValidate: form.formState.isSubmitted });
    }
  }

  function changeLead(id: number) {
    form.setValue("teamLeadId", id, { shouldValidate: form.formState.isSubmitted });
  }

  return {
    form, dialog, editing, team, teamId, teamLeadId, changeTeam, changeLead, candidates,
    teamOptions: withCurrent(teams.map((t) => ({ id: t.teamId, name: t.teamName })), row.teamId, row.teamName),
    // The employee is never their own lead (BR-EVR-007); a current lead who has left stays listed (not re-checked).
    leadOptions: withCurrent(candidates.data, row.teamLeadId, row.teamLeadName).filter((o) => o.id !== row.employeeId),
  };
}
