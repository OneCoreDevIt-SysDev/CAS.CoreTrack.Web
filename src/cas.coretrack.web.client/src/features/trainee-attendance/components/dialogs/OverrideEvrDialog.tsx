import { useId } from "react";
import { FormProvider, useForm } from "react-hook-form";
import { yupResolver } from "@hookform/resolvers/yup";
import { toast } from "sonner";
import { Input } from "@shared/components/ui/input";
import { Label } from "@shared/components/ui/label";
import { useDialogSubmit } from "@features/trainee-attendance/hooks/useDialogSubmit";
import { useOverrideEvr } from "@features/trainee-attendance/queries";
import { EVR_REPORT_LIMITS, evrOverrideSchema, type EvrOverrideValues } from "@features/trainee-attendance/schema";
import type { EvrReportRowDto } from "@features/trainee-attendance/types";
import { EvrDialogShell } from "@features/trainee-attendance/components/dialogs/EvrDialogShell";
import { LimitedTextArea } from "@features/trainee-attendance/components/dialogs/LimitedTextArea";

const FIELDS = Object.keys(evrOverrideSchema.fields);

/** "Verbal Warning" → "Verbal Warning."; a policy basis that already ends a sentence keeps its own stop. */
const sentence = (text: string) => (/[.!?]$/.test(text.trim()) ? text.trim() : `${text.trim()}.`);

/**
 * Override (old OverrideEvrDialog, ruling R34): PUT api/evr/reports/{id}/override (evr.edit) on a Draft Ready EVR.
 * Every field starts from the EVR, so saving only the sanction keeps an existing policy basis. Both overrides empty
 * clears all three ("Override cleared."); otherwise the reason is required. A 409 (no longer a draft) or 404 shows
 * the server's text in the dialog and refreshes the EVR.
 */
export function OverrideEvrDialog({ row, onClose }: { row: EvrReportRowDto; onClose: () => void }) {
  const save = useOverrideEvr();
  const sanctionId = useId();
  const form = useForm<EvrOverrideValues>({
    resolver: yupResolver(evrOverrideSchema),
    defaultValues: {
      sanctionOverride: row.sanctionOverride ?? "",
      policyBasisOverride: row.policyBasisOverride ?? "",
      reason: row.overrideReason ?? "",
    },
  });
  const { errors } = form.formState;
  const dialog = useDialogSubmit(form, {
    fields: FIELDS,
    fallback: "Override failed.",
    onClose,
    run: async (values) => {
      const sanctionOverride = values.sanctionOverride.trim() || null;
      const policyBasisOverride = values.policyBasisOverride.trim() || null;
      const clearing = !sanctionOverride && !policyBasisOverride;
      const message = await save.mutateAsync({
        id: row.reportId,
        body: { sanctionOverride, policyBasisOverride, reason: clearing ? null : values.reason.trim() || null },
      });
      toast.success(message || (clearing ? "Override cleared." : "Override saved."));
    },
  });

  return (
    <FormProvider {...form}>
      <EvrDialogShell
        title={`Override ${row.referenceCode}`}
        description={`Default sanction: ${sentence(row.sanctionName)}${row.policyBasis ? ` Default policy basis: ${sentence(row.policyBasis)}` : ""} Leave both fields empty to clear an override.`}
        submitLabel="Save" pendingLabel="Saving…" cancelLabel="Close" wide
        isSubmitting={dialog.isSubmitting} failure={dialog.failure} onSubmit={dialog.submit} onClose={dialog.close}
      >
        {/* R41 (SEC L8): the memo prints all three (PENALTY, PROVISION, and the reason as its justification). */}
        <p className="text-sm text-muted-foreground">
          The sanction override, policy basis override and reason are printed on the memo that the trainee and their
          immediate head see.
        </p>
        <div className="space-y-1.5">
          <Label htmlFor={sanctionId}>Sanction override</Label>
          <Input
            id={sanctionId} maxLength={EVR_REPORT_LIMITS.sanction} disabled={dialog.isSubmitting}
            aria-invalid={errors.sanctionOverride ? true : undefined} {...form.register("sanctionOverride")}
          />
          {errors.sanctionOverride ? <p role="alert" className="text-sm text-destructive">{errors.sanctionOverride.message}</p> : null}
        </div>
        <LimitedTextArea
          name="policyBasisOverride" label="Policy basis override" required={false}
          maxLength={EVR_REPORT_LIMITS.policyBasis} disabled={dialog.isSubmitting}
        />
        <LimitedTextArea
          name="reason" label="Reason" required={false} hint="Required when an override is set."
          maxLength={EVR_REPORT_LIMITS.overrideReason} disabled={dialog.isSubmitting}
        />
      </EvrDialogShell>
    </FormProvider>
  );
}
