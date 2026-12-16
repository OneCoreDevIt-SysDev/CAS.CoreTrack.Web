import { useId } from "react";
import { FormProvider, useForm, useWatch } from "react-hook-form";
import { yupResolver } from "@hookform/resolvers/yup";
import { toast } from "sonner";
import { Input } from "@shared/components/ui/input";
import { Label } from "@shared/components/ui/label";
import { useDialogSubmit } from "@features/trainee-attendance/hooks/useDialogSubmit";
import { addDays } from "@features/trainee-attendance/lib/dates";
import { plural, shortDate } from "@features/trainee-attendance/lib/format";
import { useExtendEvrTraining } from "@features/trainee-attendance/queries";
import { EVR_LIMITS, extendSchema, type ExtendValues } from "@features/trainee-attendance/schema";
import type { EvrTraineeRowDto } from "@features/trainee-attendance/types";
import { EvrDialogShell } from "@features/trainee-attendance/components/dialogs/EvrDialogShell";
import { LimitedTextArea } from "@features/trainee-attendance/components/dialogs/LimitedTextArea";

const FIELDS = Object.keys(extendSchema.fields);

/**
 * Extend training (old ExtendTrainingDialog): PUT api/evr/trainees/{id}/extend, 1 to 90 days with a reason. The new
 * end is previewed as it is typed. The server answers 409 when the period ended early or the longer window would
 * overlap another enrolment of the employee.
 */
export function ExtendTrainingDialog({ trainee, onClose }: { trainee: EvrTraineeRowDto; onClose: () => void }) {
  const daysId = useId();
  const extend = useExtendEvrTraining();
  const form = useForm<ExtendValues>({ resolver: yupResolver(extendSchema), defaultValues: { days: undefined, reason: "" } });
  const dialog = useDialogSubmit(form, {
    fields: FIELDS,
    fallback: "The training could not be extended. Please try again.",
    onClose,
    run: async ({ days, reason }) => {
      await extend.mutateAsync({ id: trainee.enrolmentId, body: { days, reason } });
      toast.success(`Training extended by ${plural(days, "day")}, to ${shortDate(addDays(trainee.windowEnd, days))}.`);
    },
  });
  const days = Number(useWatch({ control: form.control, name: "days" }));
  const valid = Number.isInteger(days) && days >= 1 && days <= EVR_LIMITS.extendDays;
  const error = form.formState.errors.days?.message;

  return (
    <FormProvider {...form}>
      <EvrDialogShell
        title={`Extend training for ${trainee.employeeName}`}
        description="Moves the end of the certification period. Absences and lates in the extra days still count toward the level, and the certification result is frozen at the new end."
        submitLabel="Extend training" pendingLabel="Extending…" isSubmitting={dialog.isSubmitting} failure={dialog.failure}
        onSubmit={dialog.submit} onClose={dialog.close}
      >
        <div className="space-y-1.5">
          <Label htmlFor={daysId}>Extend by (days)<span aria-hidden className="text-destructive">*</span></Label>
          <Input
            id={daysId} type="number" inputMode="numeric" min={1} max={EVR_LIMITS.extendDays} className="w-32"
            aria-required aria-invalid={error ? true : undefined} aria-describedby={`${daysId}-end`} disabled={dialog.isSubmitting}
            {...form.register("days", { valueAsNumber: true })}
          />
          <p id={`${daysId}-end`} className="text-sm text-muted-foreground" aria-live="polite">
            Current end {shortDate(trainee.windowEnd)} (day {trainee.windowDays}).
            {valid ? (
              <> New end <span className="font-medium text-foreground">{shortDate(addDays(trainee.windowEnd, days))}</span> (day {trainee.windowDays + days}).</>
            ) : null}
          </p>
          {error ? <p role="alert" className="text-sm text-destructive">{error}</p> : null}
        </div>
        <LimitedTextArea name="reason" label="Reason" maxLength={EVR_LIMITS.reason} disabled={dialog.isSubmitting} />
      </EvrDialogShell>
    </FormProvider>
  );
}
