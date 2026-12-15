import { useWatch } from "react-hook-form";
import { IconFileSpreadsheet, IconX } from "@tabler/icons-react";
import { Button } from "@shared/components/ui/button";
import {
  Dialog, DialogContent, DialogDescription, DialogFooter, DialogHeader, DialogTitle,
} from "@shared/components/ui/dialog";
import { FileDropzone } from "@shared/coretrack/components/FileDropzone";
import { formatBytes } from "@shared/coretrack/lib/filePurposes";
import { useSfr3UploadForm } from "@features/sfr3/hooks/useSfr3UploadForm";
import { SFR3_DATA_KINDS, SFR3_IMPORT_EXTENSIONS } from "@features/sfr3/lib/dataTabs";
import type { Sfr3ImportBatchDetailDto, Sfr3RowType } from "@features/sfr3/types";

interface UploadDialogProps {
  open: boolean;
  kind: Sfr3RowType;
  onImported: (batch: Sfr3ImportBatchDetailDto) => void;
  onClose: () => void;
}

/** Upload Performance Metric / Upload Scorecard Aggregate (old dialogs/UploadDialog.jsx, ScorecardAggregateUploadDialog.jsx). */
export function UploadDialog({ open, ...props }: UploadDialogProps) {
  return open ? <UploadBody {...props} /> : null;
}

/**
 * The Dialog lives inside the body so every dismissal (Escape, an outside click, the X) goes through the form's
 * close(), which refuses while the import is running: a closed dialog would drop or pop up the result unannounced
 * and invite a second upload. The X is hidden while importing.
 */
function UploadBody({ kind, onImported, onClose }: Omit<UploadDialogProps, "open">) {
  const upload = useSfr3UploadForm(kind, onImported, onClose);
  const file = useWatch({ control: upload.form.control, name: "file" });
  const error = upload.form.formState.errors.file?.message;
  const spec = SFR3_DATA_KINDS[kind];

  return (
    <Dialog open onOpenChange={(next) => !next && upload.close()}>
      <DialogContent className="max-h-[92dvh] overflow-y-auto sm:max-w-lg" showCloseButton={!upload.isSubmitting}>
        <form noValidate onSubmit={(event) => void upload.submit(event)} aria-label={spec.uploadLabel} className="min-w-0 space-y-4">
          <DialogHeader>
            <DialogTitle>{spec.uploadLabel}</DialogTitle>
            <DialogDescription>
              Import the SFR3 {spec.label} export. A row already imported for the same person, period and cadence is
              replaced by the new one; the earlier copy is kept as history.
            </DialogDescription>
          </DialogHeader>

          <dl className="space-y-1 text-xs text-muted-foreground">
            <div><dt className="inline font-medium text-foreground">Required columns: </dt><dd className="inline break-words">{spec.requiredColumns.join(", ")}</dd></div>
            <div><dt className="inline font-medium text-foreground">Optional columns: </dt><dd className="inline break-words">{spec.optionalColumns.join(", ")}</dd></div>
          </dl>

          {file ? (
            <div className="space-y-1.5">
              <p className="text-sm font-medium">File</p>
              <div className="flex items-center gap-3 rounded-lg border border-border px-3 py-2 text-sm">
                <IconFileSpreadsheet aria-hidden className="size-5 shrink-0 text-muted-foreground" />
                <span className="min-w-0 flex-1 truncate" title={file.name}>{file.name}</span>
                <span className="shrink-0 text-xs text-muted-foreground">{formatBytes(file.size)}</span>
                <Button type="button" variant="ghost" size="icon-sm" disabled={upload.isSubmitting} aria-label={`Remove ${file.name}`} onClick={() => upload.choose(null)}>
                  <IconX aria-hidden />
                </Button>
              </div>
              {error ? <p role="alert" className="text-sm text-destructive">{error}</p> : null}
            </div>
          ) : (
            <FileDropzone
              purpose="Sfr3Import" accept={SFR3_IMPORT_EXTENSIONS} label="File" disabled={upload.isSubmitting} error={error}
              onFiles={([chosen]) => upload.choose(chosen)}
            />
          )}

          {upload.failure ? <p role="alert" className="rounded-md border border-destructive/30 bg-destructive/5 px-3 py-2 text-sm text-destructive">{upload.failure}</p> : null}

          <DialogFooter>
            <Button type="button" variant="outline" onClick={upload.close} disabled={upload.isSubmitting}>Cancel</Button>
            <Button type="submit" disabled={upload.isSubmitting}>{upload.isSubmitting ? "Importing…" : "Import"}</Button>
          </DialogFooter>
        </form>
      </DialogContent>
    </Dialog>
  );
}
