import { useState } from "react";
import { useForm } from "react-hook-form";
import { yupResolver } from "@hookform/resolvers/yup";
import { toast } from "sonner";
import { ApiError } from "@shared/api/httpClient";
import { applyServerErrors } from "@shared/lib/applyServerErrors";
import { apiErrorMessage } from "@shared/coretrack/lib/recordErrors";
import {
  useInvalidateSfr3, useLinkSfr3Row, useSfr3LinkBusinessUnits, useSfr3LinkDepartments, useSfr3LinkEmployees,
} from "@features/sfr3/queries";
import { sfr3LinkDefaults, sfr3LinkSchema, type Sfr3LinkValues } from "@features/sfr3/schema";
import type { Sfr3RowType, Sfr3UnmatchedRowDto } from "@features/sfr3/types";

const FIELDS = Object.keys(sfr3LinkSchema.fields);

/**
 * Link one unmatched row to an employee (BR-SFR3-004, ruling R11): Department, then Business Unit (the roster team),
 * then the employee, from the SFR3 roster pickers (ruling R18; never the caller, BR-ACC-004). POST
 * api/sfr3/unmatched/{id}/link with the row's own type. A 400 lands on the employee field; a 404 (the row was replaced
 * by a newer import) or 409 (already linked, the employee left the roster, or a self-link the picker never offers)
 * shows in the dialog and refreshes the lists.
 */
export function useLinkSfr3Form(row: Sfr3UnmatchedRowDto, onDone: () => void) {
  const link = useLinkSfr3Row();
  const invalidate = useInvalidateSfr3();
  const [departmentId, setDepartmentId] = useState<number | null>(null);
  const [businessUnitId, setBusinessUnitId] = useState<number | null>(null);
  const [failure, setFailure] = useState<string | null>(null);
  const departments = useSfr3LinkDepartments();
  const businessUnits = useSfr3LinkBusinessUnits(departmentId);
  const employees = useSfr3LinkEmployees(departmentId, businessUnitId);
  const form = useForm<Sfr3LinkValues>({ resolver: yupResolver(sfr3LinkSchema), defaultValues: sfr3LinkDefaults, mode: "onSubmit" });

  function changeDepartment(id: number | null) {
    setDepartmentId(id);
    setBusinessUnitId(null); // the old department's team and employee are no longer on offer
    form.setValue("employeeId", 0);
  }

  function changeBusinessUnit(id: number | null) {
    setBusinessUnitId(id);
    form.setValue("employeeId", 0);
  }

  const submit = form.handleSubmit(async ({ employeeId }) => {
    setFailure(null);
    try {
      await link.mutateAsync({ id: row.id, body: { type: row.type as Sfr3RowType, employeeId } });
      const name = employees.data?.find((e) => e.id === employeeId)?.name;
      toast.success(name ? `${row.systemName} is linked to ${name}.` : "Linked.");
      onDone();
    } catch (error) {
      if (applyServerErrors(form, FIELDS, error)) return;
      setFailure(apiErrorMessage(error, "The row could not be linked. Please try again."));
      if (error instanceof ApiError && (error.status === 404 || error.status === 409)) void invalidate();
    }
  });

  /** Cancel, Escape, an outside click or the X: refused while the link is being saved, so it cannot land unseen. */
  function close() {
    if (link.isPending) return;
    onDone();
  }

  return {
    form, departments, businessUnits, employees, departmentId, businessUnitId,
    changeDepartment, changeBusinessUnit, submit, close, failure, isSubmitting: link.isPending,
  };
}
