/**
 * The EVR detail's signatures, timeline and history text (old EvrDetailDialog, on CoreTrack's record page). Pure.
 */
import type { SignatureEntry, TimelineEvent } from "@shared/coretrack/lib/recordView";
import type { EvrHistoryDto, EvrReportDetailDto } from "@features/trainee-attendance/types";

/** BR-EVR-004's three signatures, in signing order. The OPS detail carries no images (names and times only). */
const ROLES = [
  { role: "Approver", label: "Approver" },
  { role: "Head", label: "Immediate head" },
  { role: "Trainee", label: "Trainee" },
] as const;

export function reportSignatures(report: Pick<EvrReportDetailDto, "signatures">): SignatureEntry[] {
  return ROLES.map(({ role, label }) => {
    const signed = report.signatures.find((s) => s.role === role);
    return { role, label, signerName: signed?.signerName ?? null, signedAt: signed?.signedAt ?? null, imageDataUrl: null };
  });
}

/**
 * The status timeline: drafted, approved, issued, sent, signed by the head, acknowledged by the trainee, and the
 * cancellation when there is one.
 *
 * @example
 * reportTimeline({ createdAt: "2026-12-01T06:00:00", isManual: false, signatures: [], signingRequests: [], status: "Draft Ready", ... })
 * // → [{ key: "created", label: "Drafted by detection", done: true, ... }, { key: "approved", label: "Approved", done: false }, ...]
 */
export function reportTimeline(report: EvrReportDetailDto): TimelineEvent[] {
  const signed = (role: string) => report.signatures.find((s) => s.role === role);
  const request = report.signingRequests.filter((r) => r.status !== "Voided").at(-1);
  const steps: TimelineEvent[] = [
    { key: "created", label: report.isManual ? "Raised by hand" : "Drafted by detection", at: report.createdAt, done: true },
    { key: "approved", label: "Approved", at: signed("Approver")?.signedAt ?? report.approvedAt, by: signed("Approver")?.signerName, done: Boolean(signed("Approver")) },
    { key: "issued", label: "Issued", at: report.issuedDate, done: Boolean(report.issuedDate) },
    { key: "sent", label: "Sent for signing", at: request?.sentAt, by: request ? `To ${request.headName}` : null, done: Boolean(request) },
    { key: "head", label: "Signed by the immediate head", at: signed("Head")?.signedAt, by: signed("Head")?.signerName, done: Boolean(signed("Head")) },
    { key: "trainee", label: "Acknowledged by the trainee", at: signed("Trainee")?.signedAt, by: signed("Trainee")?.signerName, done: Boolean(signed("Trainee")) },
  ];
  if (report.status !== "Cancelled") return steps;
  return [...steps, { key: "cancelled", label: "Cancelled", at: report.cancelledAt, done: true }];
}

const ACTIONS: Record<string, string> = {
  ManualCreated: "Raised by hand",
  Overridden: "Override saved",
  OverrideCleared: "Override cleared",
  NoteAdded: "Note added",
  Approved: "Approved",
  Issued: "Issued",
  Reverted: "Reverted to Draft Ready",
  Cancelled: "Cancelled",
  DraftCancelled: "Draft cancelled by detection",
  MarkedReviewed: "Marked reviewed",
  MemoGenerated: "Memo generated",
  MemoFailed: "Memo could not be generated",
  SentForSigning: "Sent for signing",
  SigningResent: "Signing request resent",
  SigningVoided: "Signing request voided",
  SignatureRemoved: "Signature removed",
  HeadSigned: "Signed by the immediate head",
  TraineeSigned: "Acknowledged by the trainee",
};

/** A history action as text; unknown ones are spaced out ("DraftUpdated" → "Draft updated"). */
export function historyAction(action: string): string {
  return ACTIONS[action] ?? action.replace(/([a-z])([A-Z])/g, "$1 $2").replace(/^./, (c) => c.toUpperCase())
    .replace(/ ([A-Z])/g, (_, c: string) => ` ${c.toLowerCase()}`);
}

function parse(detail: string | null | undefined): Record<string, unknown> | null {
  if (!detail) return null;
  try {
    const value: unknown = JSON.parse(detail);
    return value && typeof value === "object" ? (value as Record<string, unknown>) : null;
  } catch {
    return null;
  }
}

const text = (value: unknown) => (typeof value === "string" && value.trim() ? value.trim() : null);

/**
 * The free text a history row carries, if any: the reason, justification, the head it went to, the code it got, or
 * whose signature was removed. The JSON is written by the server, in either casing.
 *
 * @example historyText({ action: "Cancelled", detail: '{"reason":"Duplicate."}', performedAt: "" }) // → "Duplicate."
 * @example historyText({ action: "SentForSigning", detail: '{"headName":"Maria Santos"}', performedAt: "" }) // → "To Maria Santos"
 */
export function historyText(row: Pick<EvrHistoryDto, "action" | "detail">): string | null {
  const d = parse(row.detail);
  if (!d) return null;
  const get = (key: string) => text(d[key]) ?? text(d[key.charAt(0).toUpperCase() + key.slice(1)]);
  const reason = get("reason");
  if (row.action === "SignatureRemoved") {
    const who = [get("role"), get("signerName")].filter(Boolean).join(" signature of ");
    return [who, reason].filter(Boolean).join(": ") || null;
  }
  if (row.action === "SentForSigning" && get("headName")) return `To ${get("headName")}`;
  if (row.action === "Approved" && get("previousCode") && get("previousCode") !== get("referenceCode")) {
    return `${get("previousCode")} → ${get("referenceCode")}`;
  }
  return reason ?? get("justification");
}
