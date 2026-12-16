import { useState } from "react";
import { useForm, type Path } from "react-hook-form";
import { yupResolver } from "@hookform/resolvers/yup";
import { toast } from "sonner";
import { ApiError } from "@shared/api/httpClient";
import { applyServerErrors } from "@shared/lib/applyServerErrors";
import { apiErrorMessage } from "@shared/coretrack/lib/recordErrors";
import { manilaToday } from "@features/trainee-attendance/lib/dates";
import {
  RULE_SET_FIELDS, ruleLevelProblems, ruleSetFormValues, splitRuleSetErrors, toCreateRuleSetRequest, type RuleSetValues,
} from "@features/trainee-attendance/lib/ruleSettings";
import { useCreateEvrRuleSet, useInvalidateEvr } from "@features/trainee-attendance/queries";
import { ruleSetSchema } from "@features/trainee-attendance/schema";
import type { EvrRuleSetDto } from "@features/trainee-attendance/types";

/**
 * New rule set version (old NewRuleSetDialog): a copy of the base version, effective today, saved as the next version
 * (POST api/evr/rule-sets). The rules across levels are checked here first, in the server's words. A 400 lands each
 * message on its field where it names one (`splitRuleSetErrors`; the rest of the keys go through `applyServerErrors`)
 * and lists the others above the buttons; a 409 (another version saved at the same time) or 403 shows in the dialog.
 */
export function useRuleSetForm(base: EvrRuleSetDto | null, onClose: () => void) {
  const create = useCreateEvrRuleSet();
  const invalidate = useInvalidateEvr();
  const form = useForm<RuleSetValues>({ resolver: yupResolver(ruleSetSchema), defaultValues: ruleSetFormValues(base, manilaToday()) });
  const [problems, setProblems] = useState<string[]>([]);
  const [failure, setFailure] = useState<string | null>(null);

  const submit = form.handleSubmit(async (values) => {
    setFailure(null);
    const body = toCreateRuleSetRequest(values, base);
    const found = ruleLevelProblems(body.levels);
    setProblems(found);
    if (found.length > 0) return;
    try {
      const created = await create.mutateAsync(body);
      toast.success(`Rule set version ${created.version} created.`);
      onClose();
    } catch (error) {
      if (error instanceof ApiError && error.isValidation) {
        const split = splitRuleSetErrors(error.errors ?? {});
        split.fields.forEach(({ path, message }) => form.setError(path as Path<RuleSetValues>, { message }));
        setProblems(split.general);
        if (Object.keys(split.rest).length > 0) applyServerErrors(form, RULE_SET_FIELDS, new ApiError(error.message, 400, split.rest));
        return;
      }
      setFailure(apiErrorMessage(error, "The rule set could not be saved. Please try again."));
      if (error instanceof ApiError && error.status === 409) void invalidate();
    }
  });

  const isSubmitting = form.formState.isSubmitting;
  return { form, submit, problems, failure, isSubmitting, close: () => !isSubmitting && onClose() };
}
