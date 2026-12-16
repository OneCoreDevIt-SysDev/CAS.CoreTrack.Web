/**
 * The EVR sign page's signatures and timeline (old EmployeeEvrAcknowledgement.jsx, on CoreTrack's record page). Pure.
 * The sign page carries the head's and the trainee's signatures with their images; the approver's is on the memo.
 */
import type { SignatureEntry, TimelineEvent } from "@shared/coretrack/lib/recordView";
import type { EvrSignPageDto } from "@features/trainee-attendance/types";

/** BR-EVR-004's signing order on this page: the immediate head, then the trainee. */
export function signPageSignatures(page: Pick<EvrSignPageDto, "signatures">): SignatureEntry[] {
  return [
    { role: "Head", label: "Immediate head" },
    { role: "Trainee", label: "Trainee acknowledgement" },
  ].map(({ role, label }) => {
    const signed = page.signatures.find((s) => s.role === role);
    return { role, label, signerName: signed?.signerName ?? null, signedAt: signed?.signedAt ?? null, imageDataUrl: signed?.signature ?? null };
  });
}

/**
 * Issued, signed by the head, acknowledged by the trainee.
 *
 * @example
 * signPageTimeline({ issuedDate: "2026-12-01", headName: "Maria Santos", signatures: [] })
 * // → [{ key: "issued", done: true, ... }, { key: "head", by: "Maria Santos", done: false }, { key: "trainee", done: false }]
 */
export function signPageTimeline(page: Pick<EvrSignPageDto, "issuedDate" | "headName" | "signatures" | "traineeName">): TimelineEvent[] {
  const signed = (role: string) => page.signatures.find((s) => s.role === role);
  return [
    { key: "issued", label: "Issued", at: page.issuedDate, done: Boolean(page.issuedDate) },
    { key: "head", label: "Signed by the immediate head", at: signed("Head")?.signedAt, by: signed("Head")?.signerName ?? page.headName, done: Boolean(signed("Head")) },
    { key: "trainee", label: "Acknowledged by the trainee", at: signed("Trainee")?.signedAt, by: signed("Trainee")?.signerName ?? page.traineeName, done: Boolean(signed("Trainee")) },
  ];
}

/** The caller's part, as shown: "Immediate head" or "Trainee". */
export const signerRoleLabel = (role: string) => (role === "Head" ? "Immediate head" : "Trainee");

/**
 * The memo's cache version: a new signature re-renders the memo (it carries the signatures), so the preview fetches
 * again only when one is added or removed.
 *
 * @example memoVersion({ status: "Issued", signatures: [head] }) // → "Issued-1"
 */
export const memoVersion = (page: Pick<EvrSignPageDto, "status" | "signatures">) => `${page.status}-${page.signatures.length}`;
