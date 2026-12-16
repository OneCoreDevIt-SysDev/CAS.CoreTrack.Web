import type {
  EvrHeadCandidateDto, EvrReportDetailDto, EvrReportRowDto, EvrReportStatus, EvrSigningRequestDto, EvrTraineeReportDto,
  EvrTraineeRowDto,
} from "@features/trainee-attendance/types";
import { RULE_LEVELS, TEAMS, addDays, today, trainees } from "./evrData";

/**
 * Violation Reports fixtures (Task 3b) for the mocked API: every EVR state (Draft Ready, Approved, Issued, Signed,
 * Cancelled), every signing state (Not sent, Awaiting head, Awaiting trainee, Signed), a flagged draft and a flagged
 * approved EVR (Mark Reviewed), a manual draft, an Approved EVR whose memo failed (Issue waits for Regenerate), a
 * voided request, and an Issued EVR whose default head has no CoreTrack login (the send blocker). The ids match the
 * Trainee Detail's Violation reports tab, which reads this store. Shapes only: the rules are the server's.
 */

type Signing = "sent" | "head" | "done";

interface Spec {
  id: number; enrolment: number; level: number; status: EvrReportStatus; signing?: Signing; memoFailed?: boolean;
  review?: boolean; manual?: boolean; voided?: boolean; cancel?: string;
}

const SPECS: Spec[] = [
  { id: 21, enrolment: 2, level: 1, status: "Draft Ready" },
  { id: 31, enrolment: 3, level: 1, status: "Cancelled", cancel: "Superseded by Level 2" },
  { id: 32, enrolment: 3, level: 2, status: "Draft Ready" },
  { id: 41, enrolment: 4, level: 1, status: "Signed", signing: "done" },
  { id: 42, enrolment: 4, level: 2, status: "Issued", signing: "head" },
  { id: 43, enrolment: 4, level: 3, status: "Draft Ready", review: true },
  { id: 51, enrolment: 5, level: 1, status: "Signed", signing: "done" },
  { id: 52, enrolment: 5, level: 2, status: "Signed", signing: "done" },
  { id: 53, enrolment: 5, level: 3, status: "Issued", signing: "sent" },
  { id: 54, enrolment: 5, level: 4, status: "Draft Ready" },
  { id: 61, enrolment: 6, level: 1, status: "Draft Ready", manual: true },
  { id: 81, enrolment: 8, level: 1, status: "Issued", voided: true },
  { id: 82, enrolment: 8, level: 2, status: "Approved", memoFailed: true },
  { id: 101, enrolment: 10, level: 1, status: "Signed", signing: "done" },
  { id: 102, enrolment: 10, level: 2, status: "Issued" },
  { id: 103, enrolment: 10, level: 3, status: "Approved", review: true },
  { id: 111, enrolment: 11, level: 1, status: "Approved" },
  { id: 131, enrolment: 13, level: 1, status: "Signed", signing: "done" },
  { id: 132, enrolment: 13, level: 2, status: "Signed", signing: "done", review: true },
  { id: 141, enrolment: 14, level: 1, status: "Issued", signing: "sent" },
  { id: 161, enrolment: 16, level: 1, status: "Cancelled", cancel: "Withdrawn by detection" },
  { id: 162, enrolment: 16, level: 2, status: "Cancelled", cancel: "Trainee removed from the Tracker." },
];

/** People the mock can name: the Team Roster leads, an OM who is every trainee's HRIS head, and two edge cases. */
export const HEADS: EvrHeadCandidateDto[] = [
  { employeeId: 2001, name: "Maria Santos", eid: "OPS-2001", departmentName: "HCV Support", position: "Team Lead", email: "maria.santos@example.com", hasLogin: true, isHrisHead: false, isTeamLead: false, canBeHead: false },
  { employeeId: 2002, name: "Jose Ramos", eid: "OPS-2002", departmentName: "HCV Support", position: "Team Lead", email: "jose.ramos@example.com", hasLogin: false, isHrisHead: false, isTeamLead: false, canBeHead: false },
  { employeeId: 2003, name: "Liza Cruz", eid: "OPS-2003", departmentName: "Telco Sales", position: "Team Lead", email: "liza.cruz@example.com", hasLogin: true, isHrisHead: false, isTeamLead: false, canBeHead: false },
  { employeeId: 2004, name: "Paolo Reyes", eid: "OPS-2004", departmentName: "Retail Care", position: "Team Lead", email: "paolo.reyes@example.com", hasLogin: true, isHrisHead: false, isTeamLead: false, canBeHead: false },
  { employeeId: 3001, name: "Ramon Villareal", eid: "OPS-3001", departmentName: "Operations", position: "Operations Manager", email: "ramon.villareal@example.com", hasLogin: true, isHrisHead: true, isTeamLead: false, canBeHead: false },
  { employeeId: 3002, name: "Teresa Lim", eid: "OPS-3002", departmentName: "Operations", position: "Senior Team Lead", hasLogin: true, isHrisHead: false, isTeamLead: false, canBeHead: false },
];

export const APPROVER = "Template Developer";

const at = (day: string, time: string) => `${day}T${time}`;
export const traineeOf = (r: Pick<EvrReportRowDto, "enrolmentId">): EvrTraineeRowDto | undefined =>
  trainees.find((t) => t.enrolmentId === r.enrolmentId);

/** The trainee's default head: their Team Roster team's lead (the HRIS head is not modelled here). */
export function defaultHead(r: Pick<EvrReportRowDto, "enrolmentId">): EvrHeadCandidateDto | undefined {
  const team = TEAMS.find((t) => t.teamId === traineeOf(r)?.teamId);
  return HEADS.find((h) => h.employeeId === team?.defaultTeamLeadId);
}

function request(id: number, head: EvrHeadCandidateDto, sent: string, status: EvrSigningRequestDto["status"], extra: Partial<EvrSigningRequestDto> = {}): EvrSigningRequestDto {
  return {
    signingRequestId: id, headEmployeeId: head.employeeId, headName: head.name, headEmail: head.email ?? "", ccEmails: [],
    status, sentBy: 1001, sentByName: APPROVER, sentAt: sent, lastSentAt: sent, ...extra,
  };
}

function build(spec: Spec): EvrReportDetailDto {
  const t = trainees.find((x) => x.enrolmentId === spec.enrolment)!;
  const rule = RULE_LEVELS[spec.level - 1];
  const created = addDays(today, -(4 + (spec.id % 17)));
  const acted = spec.status !== "Draft Ready" && !(spec.status === "Cancelled" && !spec.signing);
  const issued = spec.status === "Issued" || spec.status === "Signed";
  const head = defaultHead({ enrolmentId: t.enrolmentId }) ?? HEADS[4];
  const signatures = [
    ...(acted ? [{ role: "Approver", signerName: APPROVER, signedAt: at(addDays(created, 1), "09:00:00") }] : []),
    ...(spec.signing === "head" || spec.signing === "done" ? [{ role: "Head", signerName: head.name, signedAt: at(addDays(created, 2), "11:00:00") }] : []),
    ...(spec.signing === "done" ? [{ role: "Trainee", signerName: t.employeeName, signedAt: at(addDays(created, 3), "14:00:00") }] : []),
  ];
  const sent = at(addDays(created, 1), "10:00:00");
  const signingRequests = [
    ...(spec.voided ? [request(spec.id * 10, head, sent, "Voided", { voidedBy: 1001, voidedByName: APPROVER, voidedAt: at(addDays(created, 2), "08:30:00"), voidReason: "Wrong head; resend to the new team lead." })] : []),
    ...(spec.signing ? [request(spec.id * 10 + 1, head, sent, spec.signing === "done" ? "Completed" : "Active", spec.signing === "done" ? { completedAt: at(addDays(created, 3), "14:00:00") } : {})] : []),
  ];
  const reference = spec.status === "Draft Ready" || (spec.status === "Cancelled" && !acted)
    ? `DRAFT-2026-${String(spec.id).padStart(4, "0")}` : `EVR-2026-${String(spec.id + 40).padStart(4, "0")}`;
  const dates = Array.from({ length: spec.level + 1 }, (_, i) => addDays(created, -(spec.level + 1 - i) * 3));
  return {
    reportId: spec.id, referenceCode: reference, enrolmentId: t.enrolmentId, employeeId: t.employeeId, eid: t.eid,
    employeeName: t.employeeName, departmentName: t.departmentName, teamName: t.teamName, level: spec.level,
    sanctionName: rule.sanctionName, effectiveSanction: rule.sanctionName,
    policyBasis: `Training attendance policy, Level ${spec.level}: ${rule.certificationEffectText ?? ""}`.trim(),
    triggerCounters: spec.manual ? "Manual" : spec.level % 2 ? "Absence" : "Absence, LateCount", occurrenceDates: dates,
    status: spec.status, needsReview: Boolean(spec.review), isManual: Boolean(spec.manual),
    memoStatus: spec.memoFailed ? "Failed" : acted ? "Generated" : "None", createdAt: at(created, "06:00:00"),
    issuedDate: issued ? addDays(created, 1) : undefined,
    employeePosition: "Customer Service Representative", previousLevel: spec.level - 1,
    skippedLevels: spec.id === 54 ? "3" : undefined, absenceCount: Math.min(t.absenceCount, spec.level + 1),
    lateCount: t.lateCount, lateMinutesTotal: t.lateMinutesTotal, scorePercent: t.scorePercent, scorePoints: t.scorePoints,
    manualJustification: spec.manual ? "Two no-call no-shows during nesting week, confirmed by the trainer." : undefined,
    memoError: spec.memoFailed ? "The memo could not be generated." : undefined,
    approvedBy: acted ? 1001 : undefined, approvedAt: acted ? at(addDays(created, 1), "09:00:00") : undefined,
    cancelledBy: spec.cancel ? 1001 : undefined, cancelledAt: spec.cancel ? at(addDays(created, 1), "07:00:00") : undefined,
    cancelReason: spec.cancel, reviewedAt: undefined,
    traineeExplanation: spec.signing === "done" && spec.id === 41 ? "The jeepney strike on both dates; I informed my TL by text." : undefined,
    signatures, signingRequests,
    notes: spec.id === 53 ? [{ reportNoteId: 1, note: "Trainee asked for a copy of the memo before signing.", createdBy: 2003, createdByName: "Liza Cruz", createdAt: at(addDays(created, 2), "15:20:00") }] : [],
    history: [],
  };
}

/** The mutable store; the handlers change it until the page reloads. */
export const reports: EvrReportDetailDto[] = SPECS.map(build);

let nextNumber = 300;
/** The next EVR- number (BR-EVR-004: assigned once, at the first approval). */
export const nextEvrCode = () => `EVR-2026-${String(nextNumber++).padStart(4, "0")}`;

let nextDraft = 900;
export const nextDraftCode = () => `DRAFT-2026-${String(nextDraft++).padStart(4, "0")}`;

/** The server's derived signing state (EvrSigningState.For). */
export function signingStateOf(r: EvrReportDetailDto): string | undefined {
  const has = (role: string) => r.signatures.some((s) => s.role === role);
  if (r.status === "Signed") return "Signed";
  if (r.status === "Cancelled") return has("Head") && has("Trainee") ? "Signed" : undefined;
  if (r.status !== "Issued") return undefined;
  if (!r.signingRequests.some((s) => s.status === "Active")) return "Not sent";
  return has("Head") ? "Awaiting trainee" : "Awaiting head";
}

/** Refreshes the derived fields after a change. */
export function settle(r: EvrReportDetailDto): EvrReportDetailDto {
  r.signingState = signingStateOf(r);
  r.headName = r.signingRequests.find((s) => s.status === "Active")?.headName;
  return r;
}
reports.forEach(settle);

const ROW_KEYS: (keyof EvrReportRowDto)[] = [
  "reportId", "referenceCode", "enrolmentId", "employeeId", "eid", "employeeName", "departmentName", "teamName", "level",
  "sanctionName", "sanctionOverride", "effectiveSanction", "policyBasis", "policyBasisOverride", "overrideReason",
  "triggerCounters", "occurrenceDates", "status", "needsReview", "isManual", "memoStatus", "createdAt", "issuedDate",
  "signingState", "headName",
];

/** The list row of an EVR (EvrReportRowDto only). */
export const rowOf = (r: EvrReportDetailDto): EvrReportRowDto =>
  Object.fromEntries(ROW_KEYS.map((key) => [key, r[key]])) as unknown as EvrReportRowDto;

/** The Trainee Detail's Violation reports tab, newest first. */
export function traineeReportsOf(enrolmentId: number): EvrTraineeReportDto[] {
  return reports.filter((r) => r.enrolmentId === enrolmentId)
    .sort((a, b) => b.createdAt.localeCompare(a.createdAt))
    .map((r) => ({
      reportId: r.reportId, referenceCode: r.referenceCode, level: r.level, effectiveSanction: r.effectiveSanction,
      status: r.status, memoStatus: r.memoStatus, needsReview: r.needsReview, isManual: r.isManual, cancelReason: r.cancelReason,
      signingState: r.signingState, createdAt: r.createdAt,
    }));
}

/** A plausible history for a fixture, newest first (the handlers prepend to it). */
function seedHistory(r: EvrReportDetailDto) {
  const rows: EvrReportDetailDto["history"] = [
    { action: r.isManual ? "ManualCreated" : "DraftCreated", detail: r.isManual ? JSON.stringify({ level: r.level, justification: r.manualJustification }) : null, performedAt: r.createdAt },
  ];
  if (r.approvedAt) {
    rows.push({ action: "Approved", detail: JSON.stringify({ referenceCode: r.referenceCode, previousCode: `DRAFT-2026-${String(r.reportId).padStart(4, "0")}` }), performedBy: 1001, performedAt: r.approvedAt });
    rows.push({ action: r.memoStatus === "Failed" ? "MemoFailed" : "MemoGenerated", performedBy: 1001, performedAt: r.approvedAt });
  }
  if (r.issuedDate) rows.push({ action: "Issued", detail: JSON.stringify({ referenceCode: r.referenceCode, issuedDate: r.issuedDate }), performedBy: 1001, performedAt: `${r.issuedDate}T09:30:00` });
  for (const q of r.signingRequests) {
    rows.push({ action: "SentForSigning", detail: JSON.stringify({ headName: q.headName, ccCount: 0 }), performedBy: 1001, performedAt: q.sentAt });
    if (q.voidedAt) rows.push({ action: "SigningVoided", detail: JSON.stringify({ headName: q.headName, reason: q.voidReason }), performedBy: 1001, performedAt: q.voidedAt });
  }
  for (const s of r.signatures.filter((x) => x.role !== "Approver")) {
    rows.push({ action: s.role === "Head" ? "HeadSigned" : "TraineeSigned", detail: null, performedAt: s.signedAt });
  }
  if (r.cancelledAt) rows.push({ action: r.approvedAt ? "Cancelled" : "DraftCancelled", detail: JSON.stringify({ reason: r.cancelReason }), performedAt: r.cancelledAt });
  r.history = rows.sort((a, b) => b.performedAt.localeCompare(a.performedAt));
}
reports.forEach(seedHistory);
