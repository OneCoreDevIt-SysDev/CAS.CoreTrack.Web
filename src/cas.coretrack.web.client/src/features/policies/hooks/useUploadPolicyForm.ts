import { useEffect } from "react";
import { useForm, useWatch } from "react-hook-form";
import { yupResolver } from "@hookform/resolvers/yup";
import { toast } from "sonner";
import { applyServerErrors } from "@shared/lib/applyServerErrors";
import { apiErrorMessage } from "@shared/coretrack/lib/recordErrors";
import { keepOffered } from "@features/policies/lib/options";
import { useRosterEmployeePicker } from "@features/policies/hooks/useRosterEmployeePicker";
import {
  usePolicyBusinessUnits, usePolicyDepartments, usePolicyManagementRoles, usePublishPolicy,
} from "@features/policies/queries";
import {
  toCreateInput, uploadPolicyDefaults, uploadPolicySchema, type AssignmentLevel, type UploadPolicyValues,
} from "@features/policies/schema";

const FIELDS = Object.keys(uploadPolicySchema.fields);

/**
 * The Upload Document dialog (rulings R3, R6): name, the .docx, the Assignment Level and its pickers, and the
 * optional required signers. Department Only ticks departments; Business Unit ticks departments, then their roster
 * teams (a narrower department choice drops teams no longer offered); Specific Employees uses the Team Roster
 * picker (ISS-010: Department → Business Unit → employees, ticks kept across teams). Only the chosen level's ids
 * are sent.
 */
export function useUploadPolicyForm(open: boolean, onDone: () => void) {
  const publish = usePublishPolicy();
  const form = useForm<UploadPolicyValues>({
    resolver: yupResolver(uploadPolicySchema),
    defaultValues: uploadPolicyDefaults,
    mode: "onSubmit",
  });
  const { control, setValue, getValues, formState, reset } = form;
  const [level, departmentIds] = useWatch({ control, name: ["assignmentLevel", "departmentIds"] });

  const departments = usePolicyDepartments(open);
  const roles = usePolicyManagementRoles(open);
  const wantsUnits = level === "business_unit";
  const businessUnits = usePolicyBusinessUnits(open && wantsUnits ? departmentIds : []);
  const picker = useRosterEmployeePicker(open && level === "employee");

  // Picks the new lists no longer offer are dropped once those lists have loaded.
  const unitOptions = businessUnits.options;
  const unitsSettled = !businessUnits.isLoading;
  useEffect(() => {
    if (!wantsUnits || !unitsSettled) return;
    const kept = keepOffered(getValues("businessUnitIds"), unitOptions);
    if (kept !== getValues("businessUnitIds")) setValue("businessUnitIds", [...kept]);
  }, [wantsUnits, unitsSettled, unitOptions, getValues, setValue]);

  function changeLevel(next: AssignmentLevel) {
    setValue("assignmentLevel", next, { shouldValidate: formState.isSubmitted });
  }

  function setIds(name: "departmentIds" | "businessUnitIds" | "employeeIds" | "managementRoleIds", next: number[]) {
    setValue(name, next, { shouldDirty: true, shouldValidate: formState.isSubmitted });
  }

  /** Employee ticks are never pruned when the team changes (ISS-010): the selection spans roster teams. */
  function setEmployees(next: number[]) {
    picker.remember(next);
    setIds("employeeIds", next);
  }

  const submit = form.handleSubmit(async (values) => {
    try {
      await publish.mutateAsync(toCreateInput(values));
      toast.success("Document submitted successfully!");
      reset(uploadPolicyDefaults);
      picker.reset();
      onDone();
    } catch (error) {
      if (applyServerErrors(form, FIELDS, error)) return;
      toast.error(apiErrorMessage(error, "Failed to save document. Please try again."));
    }
  });

  function close() {
    if (publish.isPending) return;
    reset(uploadPolicyDefaults);
    picker.reset();
    onDone();
  }

  return {
    form, level, departments, businessUnits, picker, roles,
    changeLevel, setIds, setEmployees, submit, close, isSubmitting: publish.isPending,
  };
}

export type UploadPolicyForm = ReturnType<typeof useUploadPolicyForm>;
