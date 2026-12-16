import { toast } from "sonner";
import { ApiError } from "@shared/api/httpClient";
import { apiErrorMessage } from "@shared/coretrack/lib/recordErrors";
import { evrApi } from "@features/trainee-attendance/api";
import {
  MAX_BULK, bulkOutcomes, chunk, failedPart, mergeBulk, type EvrOutcome,
} from "@features/trainee-attendance/lib/bulk";
import { useEvrBatch } from "@features/trainee-attendance/queries";
import type { EvrBulkResultDto, EvrTeamReportDto } from "@features/trainee-attendance/types";

/** "EVR-2026-0042 · Ben Cruz". */
export const teamOutcomeLabel = (row: Pick<EvrTeamReportDto, "referenceCode" | "traineeName">) =>
  `${row.referenceCode} · ${row.traineeName}`;

/** The server's head-sign message (`EvrReportMessages.HeadSigned`), the done line of each signed EVR. */
export const HEAD_SIGNED = "Signed. The employee has been asked to acknowledge the EVR.";
export const TEAM_CANCELLED = "EVR cancelled.";

/**
 * Sends the ids in parts of 10 (`EvrReportMessages.MaxBulk`) and merges each part's per-EVR result (always 200, one
 * item's failure never undoes another). A 400 on the first part is the request's shape (the signature image or the
 * reason): it rejects, so the dialog keeps the user's input and shows the message on its field. A part the server
 * never answered fails every id in it with the same text.
 */
async function inParts(
  ids: readonly number[], send: (part: number[]) => Promise<EvrBulkResultDto>, fallback: string, progress: (text: string) => void,
): Promise<EvrBulkResultDto> {
  const results: EvrBulkResultDto[] = [];
  for (const [index, part] of chunk(ids, MAX_BULK).entries()) {
    if (ids.length > MAX_BULK) progress(`${index * MAX_BULK + 1}–${index * MAX_BULK + part.length} of ${ids.length}…`);
    try {
      results.push(await send(part));
    } catch (error) {
      if (index === 0 && error instanceof ApiError && error.status === 400) throw error;
      results.push(failedPart(part, apiErrorMessage(error, fallback)));
    }
  }
  return mergeBulk(results);
}

async function run(rows: EvrTeamReportDto[], verb: string, send: (part: number[]) => Promise<EvrBulkResultDto>, done: string) {
  const ids = rows.map((r) => r.reportId);
  const toastId = toast.loading(ids.length > 1 ? `${verb} ${ids.length} EVRs…` : `${verb}…`);
  try {
    const result = await inParts(ids, send, `This EVR could not be ${verb === "Signing" ? "signed" : "cancelled"}.`,
      (text) => toast.loading(`${verb} ${text}`, { id: toastId }));
    const labels = new Map(rows.map((r) => [r.reportId, teamOutcomeLabel(r)]));
    return bulkOutcomes(ids, result, (id) => labels.get(id) ?? `EVR #${id}`, done);
  } finally {
    toast.dismiss(toastId);
  }
}

/**
 * Sign as Immediate Head on Team Violation Reports: POST api/evr/team/sign-many with one signature (BR-EVR-004: only
 * the head named on the Active request; the server refuses any other row with its reason). Every EVR read is
 * refreshed when it settles.
 */
export function useTeamSign() {
  return useEvrBatch(({ rows, signature }: { rows: EvrTeamReportDto[]; signature: string }): Promise<EvrOutcome[]> =>
    run(rows, "Signing", (ids) => evrApi.teamSignMany({ ids, signature }), HEAD_SIGNED));
}

/** Cancel EVR on Team Violation Reports: POST api/evr/team/cancel-many (team leads cancel Issued EVRs only, R13 (br)). */
export function useTeamCancel() {
  return useEvrBatch(({ rows, reason }: { rows: EvrTeamReportDto[]; reason: string }): Promise<EvrOutcome[]> =>
    run(rows, "Cancelling", (ids) => evrApi.teamCancelMany({ ids, reason }), TEAM_CANCELLED));
}
