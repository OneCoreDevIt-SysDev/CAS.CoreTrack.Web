import { FormProvider } from "react-hook-form";
import { DateField } from "@features/pips/components/DateField";
import { ChoiceField } from "@features/scorecards/components/EmployeeInformationSection";
import { useAddTraineeForm } from "@features/trainee-attendance/hooks/useAddTraineeForm";
import { shortDate } from "@features/trainee-attendance/lib/format";
import { EVR_LIMITS } from "@features/trainee-attendance/schema";
import { EvrDialogShell } from "@features/trainee-attendance/components/dialogs/EvrDialogShell";
import { LimitedTextArea } from "@features/trainee-attendance/components/dialogs/LimitedTextArea";

/** Add trainee: enrols an operations employee by hand for 90 days from the start date (hook: useAddTraineeForm). */
export function AddTraineeDialog({ onClose }: { onClose: () => void }) {
  const add = useAddTraineeForm(onClose);
  const { form, dialog } = add;
  const { errors } = form.formState;

  return (
    <FormProvider {...form}>
      <EvrDialogShell
        title="Add trainee"
        description="Track an operations employee's attendance for 90 days from their start date."
        submitLabel="Add" pendingLabel="Adding…" isSubmitting={dialog.isSubmitting} failure={dialog.failure}
        onSubmit={dialog.submit} onClose={dialog.close}
      >
        <div className="grid gap-4 sm:grid-cols-2">
          <ChoiceField
            label="Department" required value={add.departmentId} options={add.departments.data}
            loading={add.departments.isLoading} disabled={dialog.isSubmitting} onChange={add.changeDepartment}
            error={errors.departmentId?.message ?? (add.departments.isError ? add.departments.error.message : undefined)}
          />
          <ChoiceField
            label="Employee" required value={add.employeeId} options={add.employeeOptions}
            loading={add.employees.isFetching} disabled={dialog.isSubmitting || !(add.departmentId > 0)}
            onChange={add.changeEmployee}
            error={errors.employeeId?.message ?? (add.employees.isError ? add.employees.error.message : undefined)}
          />
        </div>
        <div className="space-y-1">
          <DateField label="Start date" registration={form.register("startDate")} error={errors.startDate?.message} disabled={dialog.isSubmitting} />
          <p className="text-xs text-muted-foreground">
            {add.employee ? `Leave blank to start on the date hired, ${shortDate(add.employee.dateHired)}.` : "Leave blank to start on the date hired."}
          </p>
        </div>
        <LimitedTextArea name="reason" label="Reason" maxLength={EVR_LIMITS.enrolReason} disabled={dialog.isSubmitting} />
      </EvrDialogShell>
    </FormProvider>
  );
}
