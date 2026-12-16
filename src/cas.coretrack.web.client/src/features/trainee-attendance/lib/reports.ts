/**
 * EVR status and signing-state colours (old utils/evrActions STATUS_VARIANT and utils/evrSigning SIGNING_VARIANT, on
 * the CoreTrack tones). Pure. Task 3b's Violation Reports reuse these, so one EVR reads the same everywhere.
 */
import type { StatusTone } from "@shared/coretrack/lib/status";
import type { EvrReportRowDto } from "@features/trainee-attendance/types";

const STATUS_TONE: Record<string, StatusTone> = {
  "Draft Ready": "neutral",
  Approved: "info",
  Issued: "warning",
  Signed: "success",
  Cancelled: "neutral",
};

const SIGNING_TONE: Record<string, StatusTone> = {
  "Not sent": "neutral",
  "Awaiting head": "warning",
  "Awaiting trainee": "warning",
  Signed: "success",
};

export const evrStatusTone = (status: string): StatusTone => STATUS_TONE[status] ?? "neutral";
export const signingStateTone = (state: string): StatusTone => SIGNING_TONE[state] ?? "neutral";

/** The row facts the actions read. */
type ReportState = Pick<EvrReportRowDto, "status" | "needsReview" | "memoStatus" | "signingState">;

/** What the caller holds (useEvrAccess: permission, capability flag and a writable view). */
export interface ReportGrants {
  /** evr.approve: approve, issue, revert, cancel. */
  approve: boolean;
  /** evr.edit: memo regenerate, signing requests, mark reviewed. */
  edit: boolean;
}

/** Which lifecycle actions apply to one EVR for this caller. */
export interface ReportAbilities {
  approve: boolean;
  issue: boolean;
  revert: boolean;
  cancel: boolean;
  override: boolean;
  openMemo: boolean;
  regenerateMemo: boolean;
  send: boolean;
  resend: boolean;
  voidSigning: boolean;
  markReviewed: boolean;
}

const AWAITING = ["Awaiting head", "Awaiting trainee"];

/**
 * The client mirror of the server's rules (old utils/evrActions.js on CoreTrack's state machine), so the menus offer
 * only what can succeed. UI only: the server decides, and its 409 text is shown when a race slips past this.
 *
 * @example
 * reportAbilities({ status: "Approved", needsReview: false, memoStatus: "Failed", signingState: null }, { approve: true, edit: true })
 * // → issue false (the memo must be regenerated first), regenerateMemo true, revert true, cancel true
 */
export function reportAbilities(row: ReportState, grants: ReportGrants): ReportAbilities {
  const s = row.status;
  const live = s !== "Cancelled";
  const awaiting = s === "Issued" && AWAITING.includes(row.signingState ?? "");
  return {
    // BR-EVR-002: Draft Ready -> Approved, unless flagged (the approval blocker).
    approve: grants.approve && s === "Draft Ready" && !row.needsReview,
    // BR-EVR-002: Approved -> Issued needs a generated memo.
    issue: grants.approve && s === "Approved" && row.memoStatus === "Generated",
    // BR-EVR-002: explicit revert from Approved or Issued only (Signed cannot revert).
    revert: grants.approve && (s === "Approved" || s === "Issued"),
    // BR-EVR-002 / BR-EVR-008: any state but Cancelled moves to Cancelled; nothing is deleted.
    cancel: grants.approve && live,
    // Ruling R34: override (sanction / policy basis) on a Draft Ready EVR, evr.edit; the server 409s any other status.
    override: grants.edit && s === "Draft Ready",
    // Ruling R6: rendered on demand for every state but Cancelled (a draft is watermarked).
    openMemo: live,
    regenerateMemo: grants.edit && live,
    // BR-EVR-004: an Issued EVR with no Active request; Resend and Void need the Active request.
    send: grants.edit && s === "Issued" && row.signingState === "Not sent",
    resend: grants.edit && awaiting,
    voidSigning: grants.edit && awaiting,
    // BR-EVR-003: a flagged EVR already acted on; a flagged draft is cancelled instead.
    markReviewed: grants.edit && row.needsReview && (s === "Approved" || s === "Issued" || s === "Signed"),
  };
}

/** A memo that failed to render on a live EVR: Issue waits for Regenerate. */
export const memoFailed = (row: Pick<EvrReportRowDto, "status" | "memoStatus">) =>
  row.memoStatus === "Failed" && row.status !== "Cancelled";
