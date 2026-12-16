import { useId } from "react";
import { FormProvider, useForm, useWatch } from "react-hook-form";
import { yupResolver } from "@hookform/resolvers/yup";
import { useNavigate } from "react-router-dom";
import { toast } from "sonner";
import { Input } from "@shared/components/ui/input";
import { Label } from "@shared/components/ui/label";
import { ChoiceField } from "@features/scorecards/components/EmployeeInformationSection";
import { useDialogSubmit } from "@features/trainee-attendance/hooks/useDialogSubmit";
import { reportPath } from "@features/trainee-attendance/lib/paths";
import { useCreateManualEvr } from "@features/trainee-attendance/queries";
import {
  EVR_REPORT_LIMITS, manualEvrDefaults, manualEvrSchema, type ManualEvrValues,
} from "@features/trainee-attendance/schema";
import type { EvrRuleLevelDto, EvrTraineeRowDto } from "@features/trainee-attendance/types";
import { EvrDialogShell } from "@features/trainee-attendance/components/dialogs/EvrDialogShell";
import { LimitedTextArea } from "@features/trainee-attendance/components/dialogs/LimitedTextArea";

const FIELDS = Object.keys(manualEvrSchema.fields);

/**
 * Raise EVR (old ManualEvrDialog): POST api/evr/reports (evr.edit) creates a manual Draft Ready EVR with a DRAFT- code
 * for this trainee: a level from the trainee's rule set, an optional sanction override and the required
 * justification. Detection never changes a manual EVR. 409 when the trainee is not active or the period has ended.
 */
export function RaiseEvrDialog({ trainee, levels, onClose }: { trainee: EvrTraineeRowDto; levels: readonly EvrRuleLevelDto[]; onClose: () => void }) {
  const create = useCreateManualEvr();
  const navigate = useNavigate();
  const sanctionId = useId();
  const form = useForm<ManualEvrValues>({ resolver: yupResolver(manualEvrSchema), defaultValues: manualEvrDefaults });
  const level = useWatch({ control: form.control, name: "level" });
  const { errors } = form.formState;
  const dialog = useDialogSubmit(form, {
    fields: FIELDS,
    fallback: "The EVR could not be raised. Please try again.",
    onClose,
    run: async (values) => {
      const result = await create.mutateAsync({
        enrolmentId: trainee.enrolmentId, level: values.level,
        sanctionOverride: values.sanctionOverride.trim() || null, justification: values.justification,
      });
      toast.success(`Manual EVR ${result.referenceCode} created as a draft.`, {
        action: { label: "View EVR", onClick: () => void navigate(reportPath(result.reportId)) },
      });
    },
  });
  const defaultSanction = levels.find((l) => l.level === level)?.sanctionName;

  return (
    <FormProvider {...form}>
      <EvrDialogShell
        title={`Raise an EVR for ${trainee.employeeName}`}
        description="Creates a manual Draft Ready EVR for this trainee. Detection never changes manual EVRs."
        submitLabel="Create draft" pendingLabel="Creating…" isSubmitting={dialog.isSubmitting} failure={dialog.failure}
        onSubmit={dialog.submit} onClose={dialog.close}
      >
        <div className="space-y-1">
          <ChoiceField
            label="Level" required value={level} disabled={dialog.isSubmitting} error={errors.level?.message}
            options={levels.map((l) => ({ id: l.level, name: `Level ${l.level}` }))}
            onChange={(next) => form.setValue("level", next ?? 0, { shouldValidate: form.formState.isSubmitted })}
          />
          {defaultSanction ? <p className="text-xs text-muted-foreground">Default sanction: {defaultSanction}</p> : null}
        </div>
        <div className="space-y-1.5">
          <Label htmlFor={sanctionId}>Sanction override (optional)</Label>
          <Input
            id={sanctionId} maxLength={EVR_REPORT_LIMITS.sanction} disabled={dialog.isSubmitting}
            aria-invalid={errors.sanctionOverride ? true : undefined} {...form.register("sanctionOverride")}
          />
          {errors.sanctionOverride ? <p role="alert" className="text-sm text-destructive">{errors.sanctionOverride.message}</p> : null}
        </div>
        <LimitedTextArea name="justification" label="Justification" maxLength={EVR_REPORT_LIMITS.justification} disabled={dialog.isSubmitting} />
      </EvrDialogShell>
    </FormProvider>
  );
}
