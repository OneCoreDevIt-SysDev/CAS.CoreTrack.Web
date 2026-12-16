import { useState } from "react";
import type { FieldValues, UseFormReturn } from "react-hook-form";
import { ApiError } from "@shared/api/httpClient";
import { applyServerErrors } from "@shared/lib/applyServerErrors";
import { apiErrorMessage } from "@shared/coretrack/lib/recordErrors";
import { useInvalidateEvr } from "@features/trainee-attendance/queries";

interface DialogSubmitOptions<TValues extends FieldValues> {
  /** The form's field names, for `applyServerErrors` (e.g. `Object.keys(schema.fields)`). */
  fields: readonly string[];
  /** Saves; shows its own success toast. A rejection is handled here. */
  run: (values: TValues) => Promise<unknown>;
  /** Shown when the server gives no message. */
  fallback: string;
  /** Closes the dialog: after a save, or on Cancel / Escape (refused while saving). */
  onClose: () => void;
}

/**
 * The submit path every EVR dialog shares: a 400 lands on its fields (`applyServerErrors`), anything else (the
 * server's 409 rule text, a 404 for a trainee now out of scope, a 403) shows inside the dialog, and a 404 or 409 also
 * refreshes the EVR lists so the page stops offering what just failed. Tasks 3b/4a/4b reuse it for their dialogs.
 */
export function useDialogSubmit<TValues extends FieldValues>(form: UseFormReturn<TValues>, options: DialogSubmitOptions<TValues>) {
  const invalidate = useInvalidateEvr();
  const [failure, setFailure] = useState<string | null>(null);
  const isSubmitting = form.formState.isSubmitting;

  const submit = form.handleSubmit(async (values) => {
    setFailure(null);
    try {
      await options.run(values);
      options.onClose();
    } catch (error) {
      if (applyServerErrors(form, options.fields, error)) return;
      setFailure(apiErrorMessage(error, options.fallback));
      if (error instanceof ApiError && (error.status === 404 || error.status === 409)) void invalidate();
    }
  });

  function close() {
    if (!isSubmitting) options.onClose();
  }

  return { submit, failure, setFailure, isSubmitting, close };
}
