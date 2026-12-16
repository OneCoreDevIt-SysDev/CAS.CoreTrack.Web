import { useRef } from "react";
import { toast } from "sonner";
import { ApiError } from "@shared/api/httpClient";
import { saveBlob } from "@shared/coretrack/lib/download";
import { apiErrorMessage } from "@shared/coretrack/lib/recordErrors";
import { evrApi } from "@features/trainee-attendance/api";
import { isFollowUp } from "@features/trainee-attendance/lib/bulk";
import { useEvrIdMove, useInvalidateEvr } from "@features/trainee-attendance/queries";
import type { EvrReportRowDto } from "@features/trainee-attendance/types";

type Target = Pick<EvrReportRowDto, "reportId" | "referenceCode">;

/** A success message as a toast: amber when the server appended a follow-up (memo or e-mail, ruling R30). */
export function toastMessage(message: string, fallback: string) {
  const text = message || fallback;
  if (isFollowUp(text)) toast.warning(text, { duration: 10_000 });
  else toast.success(text);
}

/**
 * The EVR actions that need no form: Issue (asked first in the menu), Resend, Open memo and Regenerate memo. Each
 * toasts its own outcome and never rejects. A 404 or 409 (the EVR moved or left the caller's scope: a race) shows the
 * server's text and refreshes every EVR read, so the menus stop offering what just failed.
 */
export function useReportCommands() {
  const invalidate = useInvalidateEvr();
  const issue = useEvrIdMove((id) => evrApi.issue(id));
  const resend = useEvrIdMove((id) => evrApi.resendSigning(id));
  const regenerate = useEvrIdMove((id) => evrApi.regenerateMemo(id));
  // A second click while a resend is in flight would e-mail the signer twice (old ViolationReports.jsx).
  const resending = useRef(new Set<number>());

  function failed(error: unknown, fallback: string) {
    toast.error(apiErrorMessage(error, fallback));
    if (error instanceof ApiError && (error.status === 404 || error.status === 409)) void invalidate();
  }

  async function openMemo(target: Target) {
    const toastId = toast.loading(`Preparing the memo for ${target.referenceCode}…`);
    try {
      const { blob, fileName } = await evrApi.downloadMemo(target.reportId);
      saveBlob(blob, fileName ?? `${target.referenceCode}.pdf`);
      toast.success("Memo downloaded.", { id: toastId });
    } catch (error) {
      toast.dismiss(toastId);
      failed(error, "The memo could not be downloaded. Please try again.");
    }
  }

  return {
    openMemo,
    issue: async (target: Target) => {
      try {
        toastMessage(await issue.mutateAsync(target.reportId), `${target.referenceCode} issued.`);
      } catch (error) {
        failed(error, "The EVR could not be issued. Please try again.");
      }
    },
    resend: async (target: Target) => {
      if (resending.current.has(target.reportId)) return;
      resending.current.add(target.reportId);
      try {
        toastMessage(await resend.mutateAsync(target.reportId), "Signing request resent.");
      } catch (error) {
        failed(error, "The signing request could not be resent. Please try again.");
      } finally {
        resending.current.delete(target.reportId);
      }
    },
    regenerateMemo: async (target: Target) => {
      try {
        const state = await regenerate.mutateAsync(target.reportId);
        if (state.memoStatus === "Generated") toast.success(`Memo generated for ${target.referenceCode}.`);
        else toast.error(state.memoError || "The memo could not be generated.");
      } catch (error) {
        failed(error, "The memo could not be generated. Please try again.");
      }
    },
  };
}

export type ReportCommands = ReturnType<typeof useReportCommands>;
