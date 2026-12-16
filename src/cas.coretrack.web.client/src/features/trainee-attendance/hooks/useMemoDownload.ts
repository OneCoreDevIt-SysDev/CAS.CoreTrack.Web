import { toast } from "sonner";
import { ApiError, type FileDownload } from "@shared/api/httpClient";
import { saveBlob } from "@shared/coretrack/lib/download";
import { apiErrorMessage } from "@shared/coretrack/lib/recordErrors";
import { useInvalidateEvr } from "@features/trainee-attendance/queries";

/**
 * Downloads an EVR memo through one of the memo endpoints (the team's GET api/evr/team/{id}/memo or the signer's GET
 * api/evr/signing/{id}/memo), as Violation Reports' Open Memo does (`saveBlob`, ruling R6: rendered on demand). Toasts
 * its own outcome and never rejects; a 404 or 409 (the EVR left the caller's reach or was cancelled meanwhile) shows
 * the server's text and refreshes every EVR read.
 */
export function useMemoDownload(fetch: (reportId: number) => Promise<FileDownload>) {
  const invalidate = useInvalidateEvr();

  return async (target: { reportId: number; referenceCode: string }) => {
    const toastId = toast.loading(`Preparing the memo for ${target.referenceCode}…`);
    try {
      const { blob, fileName } = await fetch(target.reportId);
      saveBlob(blob, fileName ?? `${target.referenceCode}.pdf`);
      toast.success("Memo downloaded.", { id: toastId });
    } catch (error) {
      toast.error(apiErrorMessage(error, "The memo could not be downloaded. Please try again."), { id: toastId });
      if (error instanceof ApiError && (error.status === 404 || error.status === 409)) void invalidate();
    }
  };
}
