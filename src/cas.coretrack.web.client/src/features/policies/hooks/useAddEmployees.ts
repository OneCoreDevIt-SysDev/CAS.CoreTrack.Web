import { useState } from "react";
import { toast } from "sonner";
import { ApiError } from "@shared/api/httpClient";
import { apiErrorMessage } from "@shared/coretrack/lib/recordErrors";
import { addedSummary, skippedLines, type SkippedLine } from "@features/policies/lib/policyRules";
import { useRosterEmployeePicker } from "@features/policies/hooks/useRosterEmployeePicker";
import { useAddPolicyEmployees, useInvalidatePolicies } from "@features/policies/queries";

export interface AddEmployeesOutcome {
  summary: string;
  skipped: SkippedLine[];
}

/**
 * Add Employee (old AddEmployeeDialog.jsx; ruling R9; ISS-010): pick a department and a roster team, tick employees
 * (picks survive a change of team or department, so several teams can be covered), Add. The answer stays on screen:
 * the added count and each skipped employee with the reason in words.
 */
export function useAddEmployees(documentId: number, open: boolean) {
  const add = useAddPolicyEmployees();
  const invalidate = useInvalidatePolicies();
  const picker = useRosterEmployeePicker(open);
  const [selected, setSelected] = useState<number[]>([]);
  const [error, setError] = useState<string | undefined>();
  const [outcome, setOutcome] = useState<AddEmployeesOutcome | null>(null);

  function choose(next: number[]) {
    picker.remember(next);
    setSelected(next);
    setError(undefined);
  }

  async function submit() {
    if (selected.length === 0) {
      setError("Select at least one employee.");
      return;
    }
    try {
      const result = await add.mutateAsync({ id: documentId, employeeIds: selected });
      const summary = addedSummary(result.added.length, result.skipped.length);
      setOutcome({ summary, skipped: skippedLines(result.skipped, picker.names) });
      setSelected([]);
      if (result.added.length > 0) toast.success(summary);
      else toast.warning(summary);
    } catch (failure) {
      const message = apiErrorMessage(failure, "Failed to add employees. Please try again.");
      if (failure instanceof ApiError && failure.status === 400) {
        setError(message);
        return;
      }
      toast.error(message);
      if (failure instanceof ApiError && (failure.status === 409 || failure.status === 404)) void invalidate();
    }
  }

  function reset() {
    picker.reset();
    setSelected([]);
    setError(undefined);
    setOutcome(null);
  }

  return { picker, selected, choose, error, outcome, submit, reset, isSubmitting: add.isPending };
}
