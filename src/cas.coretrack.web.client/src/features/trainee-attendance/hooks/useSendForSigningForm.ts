import { useState } from "react";
import { useForm } from "react-hook-form";
import { yupResolver } from "@hookform/resolvers/yup";
import { ApiError } from "@shared/api/httpClient";
import { apiErrorMessage } from "@shared/coretrack/lib/recordErrors";
import { evrApi } from "@features/trainee-attendance/api";
import { outcomeLabel } from "@features/trainee-attendance/hooks/useApproveAndIssue";
import { useDialogSubmit } from "@features/trainee-attendance/hooks/useDialogSubmit";
import { toastMessage } from "@features/trainee-attendance/hooks/useReportCommands";
import {
  MAX_BULK, bulkOutcomes, chunk, failedPart, mergeBulk, type EvrOutcome,
} from "@features/trainee-attendance/lib/bulk";
import { useEvrBatch, useEvrSigningPreview } from "@features/trainee-attendance/queries";
import { sendForSigningSchema, splitEmails, type SendForSigningValues } from "@features/trainee-attendance/schema";
import type {
  EvrBulkResultDto, EvrHeadCandidateDto, EvrReportRowDto, EvrSigningPreviewDto, SendEvrForSigningRequest,
} from "@features/trainee-attendance/types";

const FIELDS = Object.keys(sendForSigningSchema.fields);

/** send-many in parts of 10 (always 200, per item). A 400 on the first part is the Cc list: it goes to the field. */
async function sendMany({ ids, ccEmails }: { ids: number[]; ccEmails: string[] }): Promise<EvrBulkResultDto> {
  const results: EvrBulkResultDto[] = [];
  for (const [index, part] of chunk(ids, MAX_BULK).entries()) {
    try {
      results.push(await evrApi.sendManyForSigning({ ids: part, ccEmails }));
    } catch (error) {
      if (index === 0 && error instanceof ApiError && error.status === 400) throw error;
      results.push(failedPart(part, apiErrorMessage(error, "This EVR could not be sent.")));
    }
  }
  return mergeBulk(results);
}

/** One line per selected EVR: skipped (its blocker), else the server's per-item outcome. */
function sendOutcomes(rows: readonly EvrReportRowDto[], previews: readonly EvrSigningPreviewDto[], result: EvrBulkResultDto): EvrOutcome[] {
  const sent = bulkOutcomes(rows.map((r) => r.reportId), result, () => "", "Sent for signing.");
  return rows.map((row, index) => {
    const blocker = previews.find((p) => p.reportId === row.reportId)?.blocker;
    return blocker
      ? { reportId: row.reportId, label: outcomeLabel(row), tone: "danger", text: `Not sent: ${blocker}` }
      : { ...sent[index], label: outcomeLabel(row) };
  });
}

/**
 * Send for signing (old SendForSigningDialog). One EVR: its default head (the Team Roster lead, else the HRIS head)
 * with the blocker, if any, and "Choose another" from the head candidates; a chosen head replaces the default head's
 * blocker (the server checks the chosen head again). Several: each EVR's default head, blocked ones skipped, then
 * send-many with the per-EVR outcome list. A mail failure is a 200 whose message says to use Resend (ruling R30).
 */
export function useSendForSigningForm(rows: EvrReportRowDto[], onClose: () => void, onResults: (title: string, outcomes: EvrOutcome[]) => void) {
  const single = rows.length === 1;
  const preview = useEvrSigningPreview(rows.map((r) => r.reportId));
  const [chosen, setChosen] = useState<EvrHeadCandidateDto | null>(null);
  const [picking, setPicking] = useState(false);
  const form = useForm<SendForSigningValues>({ resolver: yupResolver(sendForSigningSchema), defaultValues: { headEmployeeId: 0, ccEmails: "" } });
  const sendOne = useEvrBatch(({ id, body }: { id: number; body: SendEvrForSigningRequest }) => evrApi.sendForSigning(id, body));
  const sendSome = useEvrBatch(sendMany);

  const previews = preview.data ?? [];
  const sendable = previews.filter((p) => !p.blocker).map((p) => p.reportId);
  const singleBlocked = single && !chosen && Boolean(previews[0]?.blocker);

  const dialog = useDialogSubmit(form, {
    fields: FIELDS,
    fallback: "The EVR could not be sent for signing. Please try again.",
    onClose,
    run: async ({ ccEmails }) => {
      const cc = splitEmails(ccEmails);
      if (single) {
        const body = { headEmployeeId: chosen?.employeeId ?? null, ccEmails: cc };
        toastMessage(await sendOne.mutateAsync({ id: rows[0].reportId, body }), "Sent for signing.");
        return;
      }
      const result = await sendSome.mutateAsync({ ids: sendable, ccEmails: cc });
      onResults(`Send for signing: ${rows.length} EVRs`, sendOutcomes(rows, previews, result));
    },
  });

  function choose(head: EvrHeadCandidateDto) {
    setChosen(head);
    form.setValue("headEmployeeId", head.employeeId);
    setPicking(false);
    dialog.setFailure(null);
  }

  return {
    form, dialog, single, preview, previews, chosen, choose, picking, setPicking,
    cannotSend: preview.isLoading || preview.isError || (single ? singleBlocked || previews.length === 0 : sendable.length === 0),
    singleBlocked, sendableCount: sendable.length,
  };
}

export type SendForSigningForm = ReturnType<typeof useSendForSigningForm>;
