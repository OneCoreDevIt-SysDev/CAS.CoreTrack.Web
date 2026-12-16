import type { ReactNode } from "react";
import { FormProvider, useForm } from "react-hook-form";
import { yupResolver } from "@hookform/resolvers/yup";
import { useDialogSubmit } from "@features/trainee-attendance/hooks/useDialogSubmit";
import { reasonSchema, type ReasonValues } from "@features/trainee-attendance/schema";
import { EvrDialogShell } from "@features/trainee-attendance/components/dialogs/EvrDialogShell";
import { LimitedTextArea } from "@features/trainee-attendance/components/dialogs/LimitedTextArea";

export interface ReasonDialogProps {
  title: string;
  description: ReactNode;
  /** The server's limit for this reason (1,000 for Remove from Tracker; 3b passes the cancel/revert/void limits). */
  maxLength: number;
  submitLabel: string;
  pendingLabel: string;
  /** Red submit: the action removes or cancels something. The dialog is that action's confirmation. */
  destructive?: boolean;
  label?: string;
  hint?: string;
  /** Saves the reason and shows the success toast; a rejection is shown in the dialog. */
  onConfirm: (reason: string) => Promise<unknown>;
  fallback: string;
  onClose: () => void;
}

const FIELDS = ["reason"];

/**
 * A required-reason confirmation (old EvrReasonDialog / ExcludeTraineeDialog): one textarea keyed `reason`, so the
 * server's `Reason` 400 lands on it. Render it only while open.
 */
export function ReasonDialog({
  title, description, maxLength, submitLabel, pendingLabel, destructive = false, label = "Reason", hint,
  onConfirm, fallback, onClose,
}: ReasonDialogProps) {
  const form = useForm<ReasonValues>({ resolver: yupResolver(reasonSchema(maxLength)), defaultValues: { reason: "" } });
  const dialog = useDialogSubmit(form, { fields: FIELDS, run: ({ reason }) => onConfirm(reason), fallback, onClose });

  return (
    <FormProvider {...form}>
      <EvrDialogShell
        title={title} description={description} submitLabel={submitLabel} pendingLabel={pendingLabel}
        destructive={destructive} isSubmitting={dialog.isSubmitting} failure={dialog.failure}
        onSubmit={dialog.submit} onClose={dialog.close}
      >
        <LimitedTextArea name="reason" label={label} maxLength={maxLength} hint={hint} disabled={dialog.isSubmitting} />
      </EvrDialogShell>
    </FormProvider>
  );
}
