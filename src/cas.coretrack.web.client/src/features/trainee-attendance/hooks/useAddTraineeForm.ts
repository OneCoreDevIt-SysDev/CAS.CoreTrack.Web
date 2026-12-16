import { useForm, useWatch } from "react-hook-form";
import { yupResolver } from "@hookform/resolvers/yup";
import { toast } from "sonner";
import { useDialogSubmit } from "@features/trainee-attendance/hooks/useDialogSubmit";
import { useEnrolEvrTrainee, useEvrRosterDepartments, useEvrRosterEmployees } from "@features/trainee-attendance/queries";
import { enrolDefaults, enrolSchema, type EnrolValues } from "@features/trainee-attendance/schema";

const FIELDS = Object.keys(enrolSchema.fields);

/**
 * Add trainee (old AddTraineeDialog, FR-01): Department, then the employee, an optional start date (blank = the date
 * hired) and the required reason; POST api/evr/trainees. The pickers read the roster (evr.roster), which only the
 * evr.enrol holders (Admin, OM, BPM) hold too (ruling R27), and list active operations employees only. A trainee
 * Removed with the same start date is reinstated. The server's 409s (not OPS, inactive, window already ended,
 * overlapping or already enrolled, no rule set) show in the dialog.
 */
export function useAddTraineeForm(onClose: () => void) {
  const enrol = useEnrolEvrTrainee();
  const form = useForm<EnrolValues>({ resolver: yupResolver(enrolSchema), defaultValues: enrolDefaults });
  const [departmentId, employeeId] = useWatch({ control: form.control, name: ["departmentId", "employeeId"] });
  const departments = useEvrRosterDepartments(true);
  const employees = useEvrRosterEmployees(departmentId > 0 ? departmentId : null);
  const employee = employees.data?.find((e) => e.employeeId === employeeId) ?? null;

  const dialog = useDialogSubmit(form, {
    fields: FIELDS,
    fallback: "The trainee could not be added. Please try again.",
    onClose,
    run: async (values) => {
      const result = await enrol.mutateAsync({
        employeeId: values.employeeId,
        startDate: values.startDate || null,
        reason: values.reason,
      });
      const name = employee?.name ?? "The trainee";
      toast.success(result.reinstated ? `${name} is back on the Tracker.` : `${name} was added to the Tracker.`);
    },
  });

  function changeDepartment(id: number | null) {
    form.setValue("departmentId", id ?? 0, { shouldValidate: form.formState.isSubmitted });
    form.setValue("employeeId", 0); // the old department's employee is no longer on offer
  }

  function changeEmployee(id: number | null) {
    form.setValue("employeeId", id ?? 0, { shouldValidate: form.formState.isSubmitted });
  }

  const employeeOptions = (employees.data ?? []).map((e) => ({ id: e.employeeId, name: e.eid ? `${e.name} (${e.eid})` : e.name }));

  return {
    form, dialog, departments, employees, employeeOptions, employee, departmentId, employeeId,
    changeDepartment, changeEmployee,
  };
}
