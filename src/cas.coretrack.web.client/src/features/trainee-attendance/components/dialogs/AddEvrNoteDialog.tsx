import { FormProvider, useForm } from "react-hook-form";
import { yupResolver } from "@hookform/resolvers/yup";
import { toast } from "sonner";
import { useDialogSubmit } from "@features/trainee-attendance/hooks/useDialogSubmit";
import { useAddEvrNote } from "@features/trainee-attendance/queries";
import { EVR_REPORT_LIMITS, evrNoteSchema, type EvrNoteValues } from "@features/trainee-attendance/schema";
import type { EvrReportRowDto } from "@features/trainee-attendance/types";
import { EvrDialogShell } from "@features/trainee-attendance/components/dialogs/EvrDialogShell";
import { LimitedTextArea } from "@features/trainee-attendance/components/dialogs/LimitedTextArea";

const FIELDS = Object.keys(evrNoteSchema.fields);

/** Add note (old AddEvrNoteDialog): POST api/evr/reports/{id}/notes (evr.note), on any status. Notes are never edited. */
export function AddEvrNoteDialog({ row, onClose }: { row: EvrReportRowDto; onClose: () => void }) {
  const add = useAddEvrNote();
  const form = useForm<EvrNoteValues>({ resolver: yupResolver(evrNoteSchema), defaultValues: { note: "" } });
  const dialog = useDialogSubmit(form, {
    fields: FIELDS,
    fallback: "The note could not be added. Please try again.",
    onClose,
    run: async ({ note }) => {
      await add.mutateAsync({ id: row.reportId, body: { note } });
      toast.success("Note added.");
    },
  });

  return (
    <FormProvider {...form}>
      <EvrDialogShell
        title={`Add a note to ${row.referenceCode}`}
        description="Visible to everyone who can see this EVR. A note can't be edited or deleted once added."
        submitLabel="Add note" pendingLabel="Saving…" isSubmitting={dialog.isSubmitting} failure={dialog.failure}
        onSubmit={dialog.submit} onClose={dialog.close}
      >
        <LimitedTextArea name="note" label="Note" rows={4} maxLength={EVR_REPORT_LIMITS.note} disabled={dialog.isSubmitting} />
      </EvrDialogShell>
    </FormProvider>
  );
}
