import { toast } from "sonner";
import { ApiError } from "@shared/api/httpClient";
import { apiErrorMessage } from "@shared/coretrack/lib/recordErrors";
import { evrApi } from "@features/trainee-attendance/api";
import {
  APPROVE_PART, chunk, failedPart, isFollowUp, mergeBulk, type EvrOutcome,
} from "@features/trainee-attendance/lib/bulk";
import { useEvrBatch } from "@features/trainee-attendance/queries";
import type { EvrBulkResultDto, EvrReportRowDto } from "@features/trainee-attendance/types";

/** A 400 is the request's shape (the signature image): the signature dialog stays open and shows it. */
const isShapeError = (error: unknown) => error instanceof ApiError && error.status === 400;

const NOT_APPROVED = "This EVR could not be approved.";

/** "DRAFT-2026-0007 · Ben Cruz". */
export const outcomeLabel = (row: Pick<EvrReportRowDto, "referenceCode" | "employeeName">) => `${row.referenceCode} · ${row.employeeName}`;

/** Step 1: one EVR through POST {id}/approve; several through approve-many in parts (always 200, per item). */
async function approveAll(ids: readonly number[], signature: string, progress: (text: string) => void): Promise<EvrBulkResultDto> {
  if (ids.length === 1) {
    const [id] = ids;
    try {
      const message = await evrApi.approve(id, { signature });
      return { doneCount: 1, failedCount: 0, failures: [], warnings: isFollowUp(message) ? [{ reportId: id, message }] : [] };
    } catch (error) {
      if (isShapeError(error)) throw error;
      return failedPart([id], apiErrorMessage(error, NOT_APPROVED));
    }
  }
  const results: EvrBulkResultDto[] = [];
  for (const [index, part] of chunk(ids, APPROVE_PART).entries()) {
    progress(`Approving ${index * APPROVE_PART + 1}–${index * APPROVE_PART + part.length} of ${ids.length}…`);
    try {
      results.push(await evrApi.approveMany({ ids: part, signature }));
    } catch (error) {
      if (index === 0 && isShapeError(error)) throw error;
      results.push(failedPart(part, apiErrorMessage(error, NOT_APPROVED)));
    }
  }
  return mergeBulk(results);
}

/**
 * Approve & issue (old ApproveEvrDialog): one signature approves every EVR (the first approval assigns its EVR-
 * number and renders the memo, BR-EVR-004), then each approved EVR is issued one by one. The server has no bulk issue
 * endpoint, so the issues are single calls, as the old portal made them. An EVR whose memo did not render is left
 * Approved (Issue would answer 409 until Regenerate). Every EVR gets its own outcome; one failure hides nothing.
 * Rejects only on a 400 (the signature), so the signature dialog can show it and stay open.
 */
async function approveAndIssue({ rows, signature }: { rows: EvrReportRowDto[]; signature: string }): Promise<EvrOutcome[]> {
  const ids = rows.map((r) => r.reportId);
  const toastId = toast.loading(ids.length > 1 ? `Approving ${ids.length} EVRs…` : "Approving…");
  const progress = (text: string) => toast.loading(text, { id: toastId });
  try {
    const approval = await approveAll(ids, signature, progress);
    const outcomes: EvrOutcome[] = [];
    for (const row of rows) {
      const label = outcomeLabel(row);
      const failure = approval.failures.find((f) => f.reportId === row.reportId);
      const warning = approval.warnings.find((w) => w.reportId === row.reportId);
      if (failure) outcomes.push({ reportId: row.reportId, label, tone: "danger", text: `Not approved: ${failure.message}` });
      // The only approve follow-up is a memo that did not render: Issue would be refused, so it is not tried.
      else if (warning) outcomes.push({ reportId: row.reportId, label, tone: "warning", text: `Approved, not issued: ${warning.message}` });
      else {
        progress(ids.length > 1 ? `Issuing ${row.referenceCode}…` : "Issuing…");
        try {
          const message = await evrApi.issue(row.reportId);
          outcomes.push({ reportId: row.reportId, label, tone: isFollowUp(message) ? "warning" : "success", text: message || "Approved and issued." });
        } catch (error) {
          outcomes.push({ reportId: row.reportId, label, tone: "warning", text: `Approved, not issued: ${apiErrorMessage(error, "Issue failed.")}` });
        }
      }
    }
    return outcomes;
  } finally {
    toast.dismiss(toastId);
  }
}

/** The Approve & issue run; every EVR read is refreshed when it settles. */
export function useApproveAndIssue() {
  return useEvrBatch(approveAndIssue);
}
