import { useForm, useWatch } from "react-hook-form";
import { yupResolver } from "@hookform/resolvers/yup";
import { toast } from "sonner";
import { useDialogSubmit } from "@features/trainee-attendance/hooks/useDialogSubmit";
import { withCurrent } from "@features/trainee-attendance/lib/teamRoster";
import { useEvrRosterDepartments, useEvrTeamLeadCandidates, useSaveEvrRosterTeam } from "@features/trainee-attendance/queries";
import { rosterTeamSchema, type RosterTeamValues } from "@features/trainee-attendance/schema";
import type { EvrRosterTeamDto } from "@features/trainee-attendance/types";

const FIELDS = Object.keys(rosterTeamSchema.fields);

/**
 * New team / Edit Team (old RosterTeamFormDialog): the name (required, at most 100 characters once trimmed), an
 * optional department (active HRIS departments) and an optional default team lead (active employees). POST or PUT
 * api/evr/roster-teams. The server's 409s (a name already taken, a department or lead no longer active, a deleted
 * team) show in the dialog (rulings R27-R29). A current department or lead that is no longer active stays selectable:
 * the server only checks a changed value.
 */
export function useRosterTeamForm(team: EvrRosterTeamDto | null, onClose: () => void) {
  const save = useSaveEvrRosterTeam();
  const departments = useEvrRosterDepartments(true);
  const candidates = useEvrTeamLeadCandidates(true);
  const form = useForm<RosterTeamValues>({
    resolver: yupResolver(rosterTeamSchema),
    defaultValues: { teamName: team?.teamName ?? "", departmentId: team?.departmentId ?? 0, defaultTeamLeadId: team?.defaultTeamLeadId ?? 0 },
  });
  const [departmentId, defaultTeamLeadId] = useWatch({ control: form.control, name: ["departmentId", "defaultTeamLeadId"] });

  const dialog = useDialogSubmit(form, {
    fields: FIELDS,
    fallback: "The team could not be saved. Please try again.",
    onClose,
    run: async (values) => {
      const body = {
        teamName: values.teamName.trim(),
        departmentId: values.departmentId > 0 ? values.departmentId : null,
        defaultTeamLeadId: values.defaultTeamLeadId > 0 ? values.defaultTeamLeadId : null,
      };
      const saved = await save.mutateAsync({ id: team?.teamId ?? null, body });
      toast.success(team ? `Team ${saved.teamName} was updated.` : `Team ${saved.teamName} was added.`);
    },
  });

  const set = (name: "departmentId" | "defaultTeamLeadId") => (id: number | null) =>
    form.setValue(name, id ?? 0, { shouldValidate: form.formState.isSubmitted });

  return {
    form, dialog, departments, candidates, departmentId, defaultTeamLeadId,
    changeDepartment: set("departmentId"),
    changeLead: (id: number) => set("defaultTeamLeadId")(id),
    departmentOptions: withCurrent(departments.data, team?.departmentId, team?.departmentName),
    leadOptions: withCurrent(candidates.data, team?.defaultTeamLeadId, team?.defaultTeamLeadName),
  };
}
