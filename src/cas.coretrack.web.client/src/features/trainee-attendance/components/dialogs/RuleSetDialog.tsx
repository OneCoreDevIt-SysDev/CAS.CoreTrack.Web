import { useId } from "react";
import { FormProvider, useFormContext, type FieldError, type Path } from "react-hook-form";
import { Input } from "@shared/components/ui/input";
import { Label } from "@shared/components/ui/label";
import { cn } from "@shared/lib/cn";
import { EvrDialogShell } from "@features/trainee-attendance/components/dialogs/EvrDialogShell";
import { useRuleSetForm } from "@features/trainee-attendance/hooks/useRuleSetForm";
import { SANCTION_NAME_LIMIT, type RuleSetValues } from "@features/trainee-attendance/lib/ruleSettings";
import type { EvrRuleSetDto } from "@features/trainee-attendance/types";


/** A labelled input with its inline error; reads the form from FormProvider. */
function Field({ name, label, type = "text", disabled, className, hint, ...input }: {
  name: Path<RuleSetValues>; label: string; type?: string; disabled?: boolean; className?: string; hint?: string;
  inputMode?: "numeric" | "decimal"; maxLength?: number;
}) {
  const id = useId();
  const { register, getFieldState, formState } = useFormContext<RuleSetValues>();
  const error = getFieldState(name, formState).error as FieldError | undefined;
  return (
    <div className={cn("min-w-0 space-y-1", className)}>
      <Label htmlFor={id} className="text-xs">{label}</Label>
      <Input
        id={id} type={type} disabled={disabled} aria-invalid={error ? true : undefined}
        aria-describedby={error ? `${id}-error` : hint ? `${id}-hint` : undefined} {...input} {...register(name)}
      />
      {hint && !error ? <p id={`${id}-hint`} className="text-xs text-muted-foreground">{hint}</p> : null}
      {error?.message ? <p id={`${id}-error`} role="alert" className="text-xs text-destructive">{error.message}</p> : null}
    </div>
  );
}

/**
 * New rule set version (prototype dialog; old NewRuleSetDialog): effective date, grace minutes, settlement days, score
 * weight, and each level's bounds, score and sanction. Leave a counter empty on every level to switch it off. Versions
 * are never edited: saving creates the next one. Render it only while open.
 */
export function RuleSetDialog({ base, onClose }: { base: EvrRuleSetDto | null; onClose: () => void }) {
  const { form, submit, problems, failure, isSubmitting, close } = useRuleSetForm(base, onClose);

  return (
    <FormProvider {...form}>
      <EvrDialogShell
        wide title="New rule set version"
        description="Applies to trainees whose start date is on or after the effective date; current trainees keep their version. Leave a counter empty on every level to switch it off."
        submitLabel="Save as new version" pendingLabel="Saving…" isSubmitting={isSubmitting} failure={failure}
        onSubmit={submit} onClose={close}
        footerNote={problems.length > 0 ? (
          <div role="alert" className="rounded-md border border-destructive/30 bg-destructive/5 px-3 py-2 text-sm text-destructive">
            <p className="font-medium">Fix these before saving:</p>
            <ul className="mt-1 list-disc space-y-0.5 pl-5">{problems.map((p) => <li key={p}>{p}</li>)}</ul>
          </div>
        ) : null}
      >
        <fieldset className="grid grid-cols-2 gap-3 sm:grid-cols-4" disabled={isSubmitting}>
          <legend className="sr-only">Version settings</legend>
          <Field name="effectiveDate" label="Effective date" type="date" className="col-span-2 sm:col-span-1" />
          <Field name="graceMinutes" label="Grace (min)" inputMode="numeric" />
          <Field name="settlementDays" label="Settlement days" inputMode="numeric" />
          <Field name="scoreWeightPercent" label="Score weight (%)" inputMode="decimal" />
        </fieldset>

        {[0, 1, 2, 3].map((i) => (
          <fieldset key={i} className="grid grid-cols-2 gap-x-3 gap-y-2 border-t pt-3 sm:grid-cols-6" disabled={isSubmitting}>
            <legend className="float-left col-span-full mb-1 text-sm font-semibold">Level {i + 1}</legend>
            <Field name={`levels.${i}.minAbsences`} label="Absences ≥" inputMode="numeric" />
            <Field name={`levels.${i}.minLateCount`} label="Tardiness ≥" inputMode="numeric" />
            <Field name={`levels.${i}.minLateMinutesExclusive`} label="Late min >" inputMode="numeric" />
            <Field
              name={`levels.${i}.scorePercent`} label="Score %" inputMode="decimal" disabled={i === 3}
              hint={i === 3 ? "Below threshold" : undefined}
            />
            <Field name={`levels.${i}.sanctionName`} label="Sanction" maxLength={SANCTION_NAME_LIMIT} className="col-span-2" />
          </fieldset>
        ))}
      </EvrDialogShell>
    </FormProvider>
  );
}
