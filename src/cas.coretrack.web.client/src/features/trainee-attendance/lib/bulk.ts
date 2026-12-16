/**
 * Bulk actions on Violation Reports, and the per-EVR outcome list they show. Pure.
 *
 * The server's bulk endpoints take 1 to 10 ids (preview 1 to 50) and always answer 200 with `EvrBulkResultDto`, so a
 * selection of any size is sent in parts and the parts' results are merged. One item's failure never hides another's
 * success: every EVR gets its own line.
 */
import type { EvrBulkResultDto } from "@features/trainee-attendance/types";

/** `EvrReportMessages.MaxBulk`: approve-many and send-many take at most 10 ids. */
export const MAX_BULK = 10;
/** `EvrReportMessages.MaxPreview`. */
export const MAX_PREVIEW = 50;
/** Each approval renders a memo; smaller parts keep a request well inside its timeout (the old portal sent 5). */
export const APPROVE_PART = 5;

/**
 * The 200 follow-ups the server appends to a success message (EvrReportService `MemoWarning`, EvrSigningRequestService
 * `EmailWarning`, ruling R30). Mirrored so a warning is shown as one, not as a plain success.
 */
export const EVR_FOLLOW_UPS = {
  memo: "The memo could not be generated; regenerate it before issuing.",
  mail: "The e-mail could not be sent; use Resend to try again.",
} as const;

/** True when a success message carries one of the server's follow-ups. */
export function isFollowUp(message: string): boolean {
  return Object.values(EVR_FOLLOW_UPS).some((text) => message.includes(text));
}

/**
 * Splits ids into parts of at most `size`.
 *
 * @example chunk([1, 2, 3, 4, 5], 2) // → [[1, 2], [3, 4], [5]]
 */
export function chunk<T>(items: readonly T[], size: number): T[][] {
  const parts: T[][] = [];
  for (let start = 0; start < items.length; start += size) parts.push(items.slice(start, start + size));
  return parts;
}

/** Adds up the parts of one bulk action. */
export function mergeBulk(results: readonly EvrBulkResultDto[]): EvrBulkResultDto {
  return results.reduce<EvrBulkResultDto>(
    (sum, part) => ({
      doneCount: sum.doneCount + part.doneCount,
      failedCount: sum.failedCount + part.failedCount,
      failures: [...sum.failures, ...part.failures],
      warnings: [...sum.warnings, ...part.warnings],
    }),
    { doneCount: 0, failedCount: 0, failures: [], warnings: [] },
  );
}

/** A part the server never answered (timeout, 5xx): every id in it failed with the same text. */
export function failedPart(ids: readonly number[], message: string): EvrBulkResultDto {
  return { doneCount: 0, failedCount: ids.length, failures: ids.map((reportId) => ({ reportId, message })), warnings: [] };
}

/** One EVR's line in a result list. */
export interface EvrOutcome {
  reportId: number;
  /** The reference code, e.g. "EVR-2026-0042". */
  label: string;
  tone: "success" | "warning" | "danger";
  text: string;
}

/**
 * One line per id, in the order sent: a failure's message (red), a warning's message (amber), else `doneText`.
 *
 * @example
 * bulkOutcomes([7, 8], { doneCount: 1, failedCount: 1, failures: [{ reportId: 8, message: "Gone." }], warnings: [] },
 *   (id) => `EVR #${id}`, "Sent for signing.")
 * // → [{ reportId: 7, label: "EVR #7", tone: "success", text: "Sent for signing." },
 * //    { reportId: 8, label: "EVR #8", tone: "danger", text: "Gone." }]
 */
export function bulkOutcomes(
  ids: readonly number[], result: EvrBulkResultDto, labelOf: (id: number) => string, doneText: string,
): EvrOutcome[] {
  return ids.map((reportId) => {
    const failure = result.failures.find((item) => item.reportId === reportId);
    const warning = result.warnings.find((item) => item.reportId === reportId);
    const label = labelOf(reportId);
    if (failure) return { reportId, label, tone: "danger", text: failure.message };
    if (warning) return { reportId, label, tone: "warning", text: warning.message };
    return { reportId, label, tone: "success", text: doneText };
  });
}

/** "3 approved and issued, 1 not approved." style summary of outcomes. */
export function outcomeSummary(outcomes: readonly EvrOutcome[]): string {
  const count = (tone: EvrOutcome["tone"]) => outcomes.filter((o) => o.tone === tone).length;
  const parts = [
    [count("success"), "done"],
    [count("warning"), "need a follow-up"],
    [count("danger"), "not done"],
  ] as const;
  return parts.filter(([n]) => n > 0).map(([n, text]) => `${n} ${text}`).join(", ") || "Nothing to do";
}
