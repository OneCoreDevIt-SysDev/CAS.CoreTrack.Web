import { useState } from "react";
import { useForm } from "react-hook-form";
import { yupResolver } from "@hookform/resolvers/yup";
import { toast } from "sonner";
import { applyServerErrors } from "@shared/lib/applyServerErrors";
import { apiErrorMessage } from "@shared/coretrack/lib/recordErrors";
import { useImportSfr3Aggregates, useImportSfr3Metrics } from "@features/sfr3/queries";
import { sfr3UploadDefaults, sfr3UploadSchema, type Sfr3UploadValues } from "@features/sfr3/schema";
import type { Sfr3ImportBatchDetailDto, Sfr3RowType } from "@features/sfr3/types";

const FIELDS = Object.keys(sfr3UploadSchema.fields);

/**
 * The upload dialog (old UploadDialog.jsx / ScorecardAggregateUploadDialog.jsx): one .xlsx, posted as multipart to
 * api/sfr3/imports/metrics | aggregates. On success the answer IS the batch, handed to `onImported` so the result dialog
 * shows its counts and failed rows at once (BR-SFR3-006). A 400 (`File`) lands on the file field; anything else
 * (403, 409 when another import is running or saved the same rows) stays in the dialog as an alert so the file can be
 * sent again.
 */
export function useSfr3UploadForm(kind: Sfr3RowType, onImported: (batch: Sfr3ImportBatchDetailDto) => void, onClose: () => void) {
  const metrics = useImportSfr3Metrics();
  const aggregates = useImportSfr3Aggregates();
  const upload = kind === "metrics" ? metrics : aggregates;
  const [failure, setFailure] = useState<string | null>(null);
  const form = useForm<Sfr3UploadValues>({
    resolver: yupResolver(sfr3UploadSchema),
    defaultValues: sfr3UploadDefaults,
    mode: "onSubmit",
  });

  function choose(file: File | null) {
    setFailure(null);
    form.setValue("file", file, { shouldValidate: form.formState.isSubmitted });
  }

  const submit = form.handleSubmit(async (values) => {
    setFailure(null);
    try {
      const batch = await upload.mutateAsync(values.file as File);
      toast.success(`Imported ${batch.rowsImported} of ${batch.rowsRead} rows from ${batch.fileName}.`);
      form.reset(sfr3UploadDefaults);
      onImported(batch);
    } catch (error) {
      if (applyServerErrors(form, FIELDS, error)) return;
      setFailure(apiErrorMessage(error, "The import failed. Please try again."));
    }
  });

  function close() {
    if (upload.isPending) return;
    form.reset(sfr3UploadDefaults);
    setFailure(null);
    onClose();
  }

  return { form, choose, submit, close, failure, isSubmitting: upload.isPending };
}
