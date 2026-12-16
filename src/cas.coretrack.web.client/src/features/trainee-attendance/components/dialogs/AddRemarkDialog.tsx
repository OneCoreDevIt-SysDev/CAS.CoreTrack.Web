import { FormProvider, useForm } from "react-hook-form";
import { yupResolver } from "@hookform/resolvers/yup";
import { toast } from "sonner";
import { useDialogSubmit } from "@features/trainee-attendance/hooks/useDialogSubmit";
import { useAddEvrRemark } from "@features/trainee-attendance/queries";
import { EVR_LIMITS, remarkSchema, type RemarkValues } from "@features/trainee-attendance/schema";
import type { EvrTraineeRowDto } from "@features/trainee-attendance/types";
import { EvrDialogShell } from "@features/trainee-attendance/components/dialogs/EvrDialogShell";
import { LimitedTextArea } from "@features/trainee-attendance/components/dialogs/LimitedTextArea";

const FIELDS = Object.keys(remarkSchema.fields);

/** Add remark (old AddRemarkDialog): POST api/evr/trainees/{id}/remarks (evr.note). Remarks cannot be edited or deleted. */
export function AddRemarkDialog({ trainee, onClose }: { trainee: EvrTraineeRowDto; onClose: () => void }) {
  const add = useAddEvrRemark();
  const form = useForm<RemarkValues>({ resolver: yupResolver(remarkSchema), defaultValues: { remark: "" } });
  const dialog = useDialogSubmit(form, {
    fields: FIELDS,
    fallback: "The remark could not be added. Please try again.",
    onClose,
    run: async ({ remark }) => {
      await add.mutateAsync({ id: trainee.enrolmentId, body: { remark } });
      toast.success("Remark added.");
    },
  });

  return (
    <FormProvider {...form}>
      <EvrDialogShell
        title={`Add remark for ${trainee.employeeName}`}
        description="Visible to everyone who can see this trainee. A remark can't be edited or deleted once added."
        submitLabel="Add remark" pendingLabel="Saving…" isSubmitting={dialog.isSubmitting} failure={dialog.failure}
        onSubmit={dialog.submit} onClose={dialog.close}
      >
        <LimitedTextArea name="remark" label="Remark" rows={4} maxLength={EVR_LIMITS.remark} disabled={dialog.isSubmitting} />
      </EvrDialogShell>
    </FormProvider>
  );
}
