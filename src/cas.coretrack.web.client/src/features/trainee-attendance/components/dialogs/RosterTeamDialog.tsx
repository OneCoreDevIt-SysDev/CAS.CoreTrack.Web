import { useId } from "react";
import { FormProvider } from "react-hook-form";
import { Input } from "@shared/components/ui/input";
import { Label } from "@shared/components/ui/label";
import { ChoiceField } from "@features/scorecards/components/EmployeeInformationSection";
import { SearchSelect } from "@features/trainee-attendance/components/common/SearchSelect";
import { EvrDialogShell } from "@features/trainee-attendance/components/dialogs/EvrDialogShell";
import { useRosterTeamForm } from "@features/trainee-attendance/hooks/useRosterTeamForm";
import { ROSTER_LIMITS } from "@features/trainee-attendance/schema";
import type { EvrRosterTeamDto } from "@features/trainee-attendance/types";

/** New team (no `team`) or Edit Team (hook: useRosterTeamForm). Render it only while open. */
export function RosterTeamDialog({ team, onClose }: { team: EvrRosterTeamDto | null; onClose: () => void }) {
  const teamForm = useRosterTeamForm(team, onClose);
  const { form, dialog, departments, candidates } = teamForm;
  const { errors } = form.formState;
  const nameId = useId();

  return (
    <FormProvider {...form}>
      <EvrDialogShell
        title={team ? `Edit Team ${team.teamName}` : "New team"}
        description="The default team lead reaches every member who has no team lead of their own."
        submitLabel={team ? "Save" : "Add team"} pendingLabel="Saving…"
        isSubmitting={dialog.isSubmitting} failure={dialog.failure} onSubmit={dialog.submit} onClose={dialog.close}
      >
        <div className="space-y-1.5">
          <Label htmlFor={nameId}>Team name<span aria-hidden className="text-destructive">*</span></Label>
          <Input
            id={nameId} aria-required aria-invalid={errors.teamName ? true : undefined}
            aria-describedby={errors.teamName ? `${nameId}-error` : undefined} disabled={dialog.isSubmitting}
            {...form.register("teamName")}
          />
          {errors.teamName?.message ? (
            <p id={`${nameId}-error`} role="alert" className="text-sm text-destructive">{errors.teamName.message}</p>
          ) : (
            <p className="text-xs text-muted-foreground">At most {ROSTER_LIMITS.teamName} characters.</p>
          )}
        </div>
        <ChoiceField
          label="Department" value={teamForm.departmentId} options={teamForm.departmentOptions} clearLabel="None"
          loading={departments.isLoading} disabled={dialog.isSubmitting} onChange={teamForm.changeDepartment}
          error={errors.departmentId?.message ?? (departments.isError ? departments.error.message : undefined)}
        />
        <SearchSelect
          label="Default Team Lead" value={teamForm.defaultTeamLeadId} options={teamForm.leadOptions} onChange={teamForm.changeLead}
          noneLabel="None" loading={candidates.isLoading} disabled={dialog.isSubmitting} error={errors.defaultTeamLeadId?.message}
          loadError={candidates.isError ? candidates.error.message : undefined}
        />
      </EvrDialogShell>
    </FormProvider>
  );
}
