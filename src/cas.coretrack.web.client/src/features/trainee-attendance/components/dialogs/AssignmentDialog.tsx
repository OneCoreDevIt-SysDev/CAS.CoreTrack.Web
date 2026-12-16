import { FormProvider } from "react-hook-form";
import { ChoiceField } from "@features/scorecards/components/EmployeeInformationSection";
import { SearchSelect } from "@features/trainee-attendance/components/common/SearchSelect";
import { EvrDialogShell } from "@features/trainee-attendance/components/dialogs/EvrDialogShell";
import { useAssignmentForm } from "@features/trainee-attendance/hooks/useAssignmentForm";
import type { EvrEmployeeRosterDto, EvrRosterTeamDto } from "@features/trainee-attendance/types";

interface AssignmentDialogProps {
  row: EvrEmployeeRosterDto;
  teams: readonly EvrRosterTeamDto[];
  onClose: () => void;
}

/** Assign to Team or Edit Assignment for one employee (hook: useAssignmentForm). Render it only while open. */
export function AssignmentDialog({ row, teams, onClose }: AssignmentDialogProps) {
  const assignment = useAssignmentForm(row, teams, onClose);
  const { form, dialog, team, candidates } = assignment;
  const { errors } = form.formState;
  const defaultLead = team?.defaultTeamLeadName;

  return (
    <FormProvider {...form}>
      <EvrDialogShell
        title={assignment.editing ? "Edit Assignment" : "Assign to Team"}
        description="Set the employee's team and team lead. The team lead reaches the employee's records in every module."
        submitLabel={assignment.editing ? "Save" : "Assign"} pendingLabel="Saving…"
        isSubmitting={dialog.isSubmitting} failure={dialog.failure} onSubmit={dialog.submit} onClose={dialog.close}
      >
        <div className="space-y-1">
          <p className="text-sm font-medium">Employee</p>
          <p className="rounded-md border bg-muted/40 px-3 py-2 text-sm">
            {row.employeeName}
            {row.departmentName ? <span className="text-muted-foreground"> · {row.departmentName}</span> : null}
          </p>
          {errors.employeeId?.message ? <p role="alert" className="text-sm text-destructive">{errors.employeeId.message}</p> : null}
        </div>
        <ChoiceField
          label="Team" required value={assignment.teamId} options={assignment.teamOptions}
          disabled={dialog.isSubmitting} onChange={assignment.changeTeam} error={errors.teamId?.message}
        />
        {assignment.teamOptions.length === 0 ? (
          <p className="text-xs text-muted-foreground">There are no teams yet. Add one with New team first.</p>
        ) : null}
        <SearchSelect
          label="Team Lead" value={assignment.teamLeadId} options={assignment.leadOptions} onChange={assignment.changeLead}
          noneLabel={defaultLead ? `None (team default: ${defaultLead})` : "None (the team's default lead applies)"}
          hint="Leave as None to follow the team's default lead."
          loading={candidates.isLoading} disabled={dialog.isSubmitting} error={errors.teamLeadId?.message}
          loadError={candidates.isError ? candidates.error.message : undefined}
        />
      </EvrDialogShell>
    </FormProvider>
  );
}
