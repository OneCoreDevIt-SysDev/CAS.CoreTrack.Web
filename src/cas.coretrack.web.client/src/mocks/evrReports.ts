import { HttpResponse, delay, http } from "msw";
import type {
  AddEvrNoteRequest, ApproveEvrRequest, ApproveManyEvrRequest, CreateManualEvrRequest, EvrBulkResultDto, EvrReasonRequest,
  EvrReportDetailDto, EvrSigningPreviewDto, EvrSigningPreviewRequest, OverrideEvrRequest, SendEvrForSigningRequest,
  SendManyEvrForSigningRequest,
} from "@features/trainee-attendance/types";
import { mockUser } from "./fixtures";
import { PDF } from "./scorecards";
import { RULE_LEVELS, nowStamp, today, trainees } from "./evrData";
import {
  HEADS, defaultHead, nextDraftCode, nextEvrCode, reports, rowOf, settle, traineeOf,
} from "./evrReportData";
import { actor, blank, fail, invalid, ok, refused } from "./traineeAttendance";

/**
 * Mirrors EvrReportsController (Task 2c) for Violation Reports and the EVR detail: the envelope, the 400 keys and
 * messages of EvrReportValidators.cs, the 404s, and the state machine's 409 texts (BR-EVR-002/003/004). Bulk actions
 * always answer 200 with `EvrBulkResultDto`. Shapes only: scope, rules and the contract are the server's.
 *
 * Roles as mocks/traineeAttendance.ts: Admin sees every EVR; `coretrack.mock.evrRole = "TEAM_LEAD"` reaches team Alpha
 * and holds no evr.edit / evr.approve (the page is read-only); a preview as Agent gets an empty list and 404s.
 * More switches, in sessionStorage:
 * - `coretrack.mock.evrRace = "1"`: every single lifecycle write answers the 409 another user's move would cause, and
 *   every bulk action fails its first EVR the same way (the rest succeed).
 * - `coretrack.mock.evrMemo = "fail"`: memo renders fail (approve and issue still succeed, with the warning; Regenerate
 *   stays Failed; Open memo answers 500).
 * - `coretrack.mock.evrMail = "fail"`: send / resend e-mails fail (200 with "use Resend", ruling R30).
 * - `coretrack.mock.evrEmpty = "1"`: no EVRs at all.
 */
const base = "/api/evr/reports";
const flag = (key: string, value: string) => sessionStorage.getItem(`coretrack.mock.${key}`) === value;
const MEMO_WARNING = "The memo could not be generated; regenerate it before issuing.";
const EMAIL_WARNING = "The e-mail could not be sent; use Resend to try again.";
const PNG = /^data:image\/png;base64,[A-Za-z0-9+/=]+$/;

/** ScopePolicies.Evr: Admin all; a TL their roster team (Alpha); an Agent nobody else (an OPS page). */
function visible(request: Request): EvrReportDetailDto[] {
  if (flag("evrEmpty", "1")) return [];
  const who = actor(request);
  if (who === "AGENT" || who === "NONE") return [];
  return who === "TEAM_LEAD" ? reports.filter((r) => traineeOf(r)?.teamId === 101) : reports;
}

/** A 404 / 409 the server would answer (NotFoundException / ConflictException). */
class Refusal extends Error {
  readonly status: number;

  constructor(status: number, message: string) {
    super(message);
    this.status = status;
  }
}
const conflict = (message: string) => new Refusal(409, message);
const refusal = (from: string, verb: string) => conflict(`An EVR in status '${from}' cannot be ${verb}.`);

function find(request: Request, id: number): EvrReportDetailDto {
  const report = visible(request).find((r) => r.reportId === id);
  if (!report) throw new Refusal(404, `EVR with id ${id} was not found.`);
  return report;
}

function history(r: EvrReportDetailDto, action: string, detail?: object) {
  r.history.unshift({ action, detail: detail ? JSON.stringify(detail) : null, performedBy: mockUser.referenceId, performedAt: nowStamp() });
}

/** The memo render after approve / issue: Generated, or Failed with the generic error (never fails the action). */
function renderMemo(r: EvrReportDetailDto): boolean {
  const ok = !flag("evrMemo", "fail");
  r.memoStatus = ok ? "Generated" : "Failed";
  r.memoError = ok ? undefined : "The memo could not be generated.";
  history(r, ok ? "MemoGenerated" : "MemoFailed");
  return ok;
}

/** The race switch: the 409 another user's move would cause. */
function raced(verb: string): void {
  if (!flag("evrRace", "1")) return;
  const messages: Record<string, string> = {
    approve: "An EVR in status 'Approved' cannot be approved.",
    issue: "An EVR in status 'Issued' cannot be issued.",
    revert: "An EVR in status 'Draft Ready' cannot be reverted.",
    cancel: "An EVR in status 'Cancelled' cannot be cancelled.",
    review: "This EVR is not flagged for review.",
    send: "This EVR is already out for signing. Resend or void it instead.",
    resend: "This EVR is not out for signing.",
    void: "There is no active signing request to void.",
  };
  throw conflict(messages[verb]);
}

// ---- The moves (EvrReportWorkflow / EvrSigningRequestService) ------------------------------------------------------

function approve(request: Request, id: number): string | null {
  const r = find(request, id);
  raced("approve");
  if (r.status !== "Draft Ready") throw refusal(r.status, "approved");
  if (r.needsReview) throw conflict("This EVR needs review. Cancel it or ask an admin before approving.");
  const previousCode = r.referenceCode;
  if (r.referenceCode.startsWith("DRAFT-")) r.referenceCode = nextEvrCode();
  r.status = "Approved";
  r.approvedBy = mockUser.referenceId;
  r.approvedAt = nowStamp();
  r.signatures = [{ role: "Approver", signerName: mockUser.fullName, signedAt: nowStamp() }];
  history(r, "Approved", { referenceCode: r.referenceCode, previousCode });
  const memoOk = renderMemo(r);
  settle(r);
  return memoOk ? null : MEMO_WARNING;
}

function voidActive(r: EvrReportDetailDto, reason: string) {
  const active = r.signingRequests.find((s) => s.status === "Active");
  if (!active) return;
  Object.assign(active, { status: "Voided", voidedBy: mockUser.referenceId, voidedByName: mockUser.fullName, voidedAt: nowStamp(), voidReason: reason });
  r.signatures = r.signatures.filter((s) => s.role === "Approver");
  history(r, "SigningVoided", { headName: active.headName, reason });
}

const HEAD_OUT_OF_REACH = "Choose the trainee's default head or someone whose CoreTrack access covers this trainee (an Administrator, Operations Manager, Business Process Manager, or a lead with the trainee on their Team Roster team).";

/** R37 stand-in: the default head, or someone whose access reaches the trainee (the mock: the OM, who reaches all). */
const mayBeHead = (r: EvrReportDetailDto, headId: number) =>
  headId !== r.employeeId && (headId === defaultHead(r)?.employeeId || HEADS.find((h) => h.employeeId === headId)?.position === "Operations Manager");

function send(request: Request, id: number, headId: number | null | undefined, cc: string[]): string | null {
  const r = find(request, id);
  raced("send");
  if (r.status !== "Issued") throw conflict("Only an issued EVR can be sent for signing.");
  if (r.signingRequests.some((s) => s.status === "Active")) throw conflict("This EVR is already out for signing. Resend or void it instead.");
  const head = headId ? HEADS.find((h) => h.employeeId === headId) : defaultHead(r);
  if (!head) throw conflict("The trainee has no team lead on the roster and no immediate head in HRIS. Choose a head.");
  if (!head.email) throw conflict("The head has no email address.");
  if (!head.hasLogin) throw conflict("The head has no CoreTrack login.");
  if (headId && !mayBeHead(r, headId)) throw conflict(HEAD_OUT_OF_REACH);
  r.signingRequests.push({
    signingRequestId: Date.now() % 100_000, headEmployeeId: head.employeeId, headName: head.name, headEmail: head.email, ccEmails: cc,
    status: "Active", sentBy: mockUser.referenceId, sentByName: mockUser.fullName, sentAt: nowStamp(), lastSentAt: nowStamp(),
  });
  history(r, "SentForSigning", { headName: head.name, ccCount: cc.length });
  settle(r);
  return flag("evrMail", "fail") ? EMAIL_WARNING : null;
}

/** Runs a single move, mapping a refusal to its status and message. */
async function single(run: () => string | Response): Promise<Response> {
  await delay(300);
  try {
    const result = run();
    return typeof result === "string" ? ok(undefined, result) : result;
  } catch (error) {
    if (error instanceof Refusal) return fail(error.status, error.message);
    throw error;
  }
}

/** BR-EVR-002 bulk: each item on its own; a refusal is that item's failure, a follow-up its warning. */
function bulk(ids: number[], verb: string, run: (id: number, index: number) => string | null): EvrBulkResultDto {
  const result: EvrBulkResultDto = { doneCount: 0, failedCount: 0, failures: [], warnings: [] };
  ids.forEach((id, index) => {
    try {
      if (index === 0 && flag("evrRace", "1")) throw conflict(`An EVR in status 'Cancelled' cannot be ${verb}.`);
      const warning = run(id, index);
      result.doneCount++;
      if (warning) result.warnings.push({ reportId: id, message: warning });
    } catch (error) {
      if (!(error instanceof Refusal)) throw error;
      result.failedCount++;
      result.failures.push({ reportId: id, message: error.message });
    }
  });
  return result;
}

const bulkMessage = (r: EvrBulkResultDto, verb: string) =>
  r.failedCount === 0 ? `${r.doneCount} ${verb}.` : `${r.doneCount} ${verb}, ${r.failedCount} not ${verb}.`;

/** `EvrRequestRules.Ids`: 1 to `max` distinct ids. */
function idsError(ids: number[] | undefined, verb: string, max = 10) {
  if (!ids || ids.length === 0) return invalid({ Ids: [`Select at least one EVR to ${verb}.`] });
  if (new Set(ids).size > max) return invalid({ Ids: [max === 10 ? `${verb[0].toUpperCase()}${verb.slice(1)} at most 10 EVRs at a time.` : `Select between 1 and ${max} EVRs.`] });
  return null;
}

const reasonError = (reason: string | undefined) =>
  blank(reason) ? invalid({ Reason: ["A reason is required."] })
    : reason!.trim().length > 500 ? invalid({ Reason: ["The reason is limited to 500 characters."] }) : null;

/** Mirrors EvrCcEmails.Parse (R38): at most 50 raw entries, 254 characters each, 10 distinct addresses ignoring case. */
const ccError = (cc: string[] | undefined) => {
  const tooMany = invalid({ CcEmails: ["Add at most 10 Cc addresses."] });
  if ((cc ?? []).length > 50) return tooMany;
  const seen = new Set<string>();
  for (const raw of cc ?? []) {
    const email = raw.trim();
    if (!email) continue;
    if (email.length > 254) return invalid({ CcEmails: ["A Cc address is limited to 254 characters."] });
    if (!/^[^@\s;,]+@[^@\s;,]+\.[^@\s;,]+$/.test(email)) return invalid({ CcEmails: [`'${email}' is not a valid email address.`] });
    seen.add(email.toLowerCase());
    if (seen.size > 10) return tooMany;
  }
  return null;
};

const signatureError = (signature: string | undefined) =>
  !signature || !PNG.test(signature) ? invalid({ Signature: ["Draw your signature first."] }) : null;

// ---- Handlers ---------------------------------------------------------------------------------------------------------

export const evrReportHandlers = [
  // Fixed paths first, so `:id` never swallows them.
  http.post(`${base}/approve-many`, async ({ request }) => {
    const denied = refused(request, "evr.approve");
    if (denied) return denied;
    const body = (await request.json()) as ApproveManyEvrRequest;
    const bad = idsError(body.ids, "approve") ?? signatureError(body.signature);
    if (bad) return bad;
    await delay(600);
    const result = bulk(body.ids, "approved", (id) => approve(request, id));
    return ok(result, bulkMessage(result, "approved"));
  }),

  http.post(`${base}/signing/send-many`, async ({ request }) => {
    const denied = refused(request, "evr.edit");
    if (denied) return denied;
    const body = (await request.json()) as SendManyEvrForSigningRequest;
    const bad = idsError(body.ids, "send") ?? ccError(body.ccEmails);
    if (bad) return bad;
    await delay(600);
    const result = bulk(body.ids, "sent", (id) => send(request, id, null, body.ccEmails ?? []));
    return ok(result, bulkMessage(result, "sent"));
  }),

  http.post(`${base}/signing/preview`, async ({ request }) => {
    const denied = refused(request, "evr.edit");
    if (denied) return denied;
    const body = (await request.json()) as EvrSigningPreviewRequest;
    const bad = idsError(body.ids, "preview", 50);
    if (bad) return bad;
    await delay(250);
    return ok(body.ids.map((id): EvrSigningPreviewDto => {
      const r = visible(request).find((x) => x.reportId === id);
      if (!r) return { reportId: id, referenceCode: "", blocker: "This EVR was not found." };
      const head = defaultHead(r);
      const blocker = r.status !== "Issued" ? "Only an issued EVR can be sent for signing."
        : r.signingRequests.some((s) => s.status === "Active") ? "This EVR is already out for signing. Resend or void it instead."
        : !head ? "The trainee has no team lead on the roster and no immediate head in HRIS. Choose a head."
        : !head.hasLogin ? "The head has no CoreTrack login." : undefined;
      return { reportId: id, referenceCode: r.referenceCode, traineeName: r.employeeName, headEmployeeId: head?.employeeId, headName: head?.name, headEmail: head?.email, blocker };
    }));
  }),

  http.get(base, async ({ request }) => {
    const denied = refused(request, "evr.view");
    if (denied) return denied;
    await delay(250);
    const q = new URL(request.url).searchParams;
    const status = (q.get("status") ?? "").trim();
    const rows = visible(request).filter((r) =>
      // Ruling R11: no status hides Cancelled; "All" shows every status; any other value is that status only.
      (status === "" ? r.status !== "Cancelled" : status.toLowerCase() === "all" || r.status === status)
      && (!q.get("level") || r.level === Number(q.get("level")))
      && (!q.get("from") || r.createdAt.slice(0, 10) >= q.get("from")!)
      && (!q.get("to") || r.createdAt.slice(0, 10) <= q.get("to")!)
      && (q.get("needsReview") !== "true" || r.needsReview)
      && (!q.get("signingState") || r.signingState === q.get("signingState")));
    return ok(rows.map(rowOf));
  }),

  http.post(base, async ({ request }) => {
    const denied = refused(request, "evr.edit");
    if (denied) return denied;
    const body = (await request.json()) as CreateManualEvrRequest;
    const errors: Record<string, string[]> = {};
    if (!(body.level >= 1 && body.level <= 4)) errors.Level = ["Choose a level from 1 to 4."];
    if (blank(body.justification)) errors.Justification = ["A justification is required for a manual EVR."];
    else if (body.justification.trim().length > 1000) errors.Justification = ["The justification is limited to 1000 characters."];
    if ((body.sanctionOverride ?? "").trim().length > 200) errors.SanctionOverride = ["The sanction is limited to 200 characters."];
    if (Object.keys(errors).length > 0) return invalid(errors);
    const t = trainees.find((x) => x.enrolmentId === body.enrolmentId);
    if (!t || actor(request) === "AGENT") return fail(404, `Enrolment with id ${body.enrolmentId} was not found.`);
    if (t.enrolmentStatus !== "Active") return fail(409, "Only an active trainee can receive an EVR.");
    if (t.trackerStatus === "Finalising") return fail(409, "This trainee's period has ended; a manual EVR can no longer be raised.");
    await delay(300);
    const rule = RULE_LEVELS[body.level - 1];
    const sanction = body.sanctionOverride?.trim() || undefined;
    const created: EvrReportDetailDto = settle({
      reportId: Math.max(...reports.map((r) => r.reportId)) + 1, referenceCode: nextDraftCode(), enrolmentId: t.enrolmentId,
      employeeId: t.employeeId, eid: t.eid, employeeName: t.employeeName, departmentName: t.departmentName, teamName: t.teamName,
      level: body.level, sanctionName: rule.sanctionName, sanctionOverride: sanction, effectiveSanction: sanction ?? rule.sanctionName,
      policyBasis: `Training attendance policy, Level ${body.level}.`, triggerCounters: "Manual", occurrenceDates: [], status: "Draft Ready",
      needsReview: false, isManual: true, memoStatus: "None", createdAt: nowStamp(), previousLevel: t.currentLevel,
      absenceCount: t.absenceCount, lateCount: t.lateCount, lateMinutesTotal: t.lateMinutesTotal, scorePercent: t.scorePercent,
      scorePoints: t.scorePoints, manualJustification: body.justification.trim(), signatures: [], signingRequests: [], notes: [], history: [],
    });
    history(created, "ManualCreated", { level: created.level, justification: created.manualJustification, sanctionOverride: sanction });
    reports.push(created);
    return ok({ reportId: created.reportId, referenceCode: created.referenceCode }, `Manual EVR ${created.referenceCode} created as a draft.`);
  }),

  http.get(`${base}/:id/signing/head-candidates`, async ({ request, params }) => {
    const denied = refused(request, "evr.edit");
    if (denied) return denied;
    return single(() => {
      const r = find(request, Number(params.id));
      const term = (new URL(request.url).searchParams.get("search") ?? "").trim().toLowerCase();
      const lead = defaultHead(r)?.employeeId;
      return ok(HEADS
        .filter((h) => h.employeeId !== r.employeeId && (!term || h.name.toLowerCase().includes(term) || (h.eid ?? "").toLowerCase().includes(term)))
        .map((h) => ({ ...h, isTeamLead: h.employeeId === lead, canBeHead: mayBeHead(r, h.employeeId) })).slice(0, 20));
    });
  }),

  http.get(`${base}/:id/memo`, async ({ request, params }) => {
    const denied = refused(request, "evr.view");
    if (denied) return denied;
    return single(() => {
      const r = find(request, Number(params.id));
      if (r.status === "Cancelled") throw conflict("A cancelled EVR has no memo.");
      if (flag("evrMemo", "fail")) return fail(500, "An unexpected error occurred. Please try again later.");
      return new HttpResponse(PDF, {
        headers: { "Content-Type": "application/pdf", "Content-Disposition": `attachment; filename="${r.referenceCode} - ${r.employeeName}.pdf"` },
      });
    });
  }),

  http.get(`${base}/:id`, async ({ request, params }) => {
    const denied = refused(request, "evr.view");
    if (denied) return denied;
    return single(() => ok(find(request, Number(params.id))));
  }),

  // EvrReportService.OverrideAsync: Draft Ready only (409), both overrides empty clears all three, else a reason (400).
  http.put(`${base}/:id/override`, async ({ request, params }) => {
    const denied = refused(request, "evr.edit");
    if (denied) return denied;
    const body = (await request.json()) as OverrideEvrRequest;
    const clean = (value?: string | null) => value?.trim() || null;
    const sanction = clean(body.sanctionOverride);
    const basis = clean(body.policyBasisOverride);
    const reason = clean(body.reason);
    if ((sanction?.length ?? 0) > 200 || (basis?.length ?? 0) > 1000 || (reason?.length ?? 0) > 1000) {
      return invalid({ override: ["An override value is too long."] });
    }
    return single(() => {
      const r = find(request, Number(params.id));
      if (flag("evrRace", "1") || r.status !== "Draft Ready") throw conflict("Only a Draft Ready EVR can be overridden.");
      if (!sanction && !basis) {
        Object.assign(r, { sanctionOverride: null, policyBasisOverride: null, overrideReason: null, effectiveSanction: r.sanctionName });
        history(r, "OverrideCleared");
        return "Override cleared.";
      }
      if (!reason) return invalid({ reason: ["A reason is required for an override."] });
      Object.assign(r, {
        sanctionOverride: sanction, policyBasisOverride: basis, overrideReason: reason, effectiveSanction: sanction ?? r.sanctionName,
      });
      history(r, "Overridden", { sanctionOverride: sanction, policyBasisOverride: basis, reason });
      return "Override saved.";
    });
  }),

  http.post(`${base}/:id/notes`, async ({ request, params }) => {
    const denied = refused(request, "evr.note");
    if (denied) return denied;
    const body = (await request.json()) as AddEvrNoteRequest;
    if (blank(body.note)) return invalid({ Note: ["The note is empty."] });
    if (body.note.trim().length > 2000) return invalid({ Note: ["Notes are limited to 2000 characters."] });
    return single(() => {
      const r = find(request, Number(params.id));
      const note = { reportNoteId: Date.now() % 100_000, note: body.note.trim(), createdBy: mockUser.referenceId, createdByName: mockUser.fullName, createdAt: nowStamp() };
      r.notes.push(note);
      history(r, "NoteAdded", { length: note.note.length });
      return ok(note, "Note added.");
    });
  }),

  http.post(`${base}/:id/approve`, async ({ request, params }) => {
    const denied = refused(request, "evr.approve");
    if (denied) return denied;
    const body = (await request.json()) as ApproveEvrRequest;
    const bad = signatureError(body.signature);
    if (bad) return bad;
    return single(() => {
      const warning = approve(request, Number(params.id));
      const r = find(request, Number(params.id));
      return warning ? `EVR ${r.referenceCode} approved. ${warning}` : `EVR ${r.referenceCode} approved.`;
    });
  }),

  http.post(`${base}/:id/issue`, ({ request, params }) => refused(request, "evr.approve") ?? single(() => {
    const r = find(request, Number(params.id));
    raced("issue");
    if (r.status !== "Approved") throw refusal(r.status, "issued");
    if (r.memoStatus !== "Generated") throw conflict("Generate the memo before issuing this EVR.");
    Object.assign(r, { status: "Issued", issuedDate: today });
    history(r, "Issued", { referenceCode: r.referenceCode, issuedDate: today });
    const memoOk = renderMemo(r);
    settle(r);
    return memoOk ? `EVR ${r.referenceCode} issued.` : `EVR ${r.referenceCode} issued. ${MEMO_WARNING}`;
  })),

  http.post(`${base}/:id/revert`, async ({ request, params }) => {
    const denied = refused(request, "evr.approve");
    if (denied) return denied;
    const body = (await request.json()) as EvrReasonRequest;
    return reasonError(body.reason) ?? single(() => {
      const r = find(request, Number(params.id));
      raced("revert");
      if (r.status !== "Approved" && r.status !== "Issued") throw refusal(r.status, "reverted");
      voidActive(r, body.reason.trim());
      const from = r.status;
      Object.assign(r, { status: "Draft Ready", signatures: [], memoStatus: "None", memoError: undefined, approvedBy: undefined, approvedAt: undefined, issuedDate: undefined });
      history(r, "Reverted", { from, reason: body.reason.trim(), referenceCode: r.referenceCode });
      settle(r);
      return `EVR ${r.referenceCode} returned to Draft Ready.`;
    });
  }),

  http.post(`${base}/:id/cancel`, async ({ request, params }) => {
    const denied = refused(request, "evr.approve");
    if (denied) return denied;
    const body = (await request.json()) as EvrReasonRequest;
    return reasonError(body.reason) ?? single(() => {
      const r = find(request, Number(params.id));
      raced("cancel");
      if (r.status === "Cancelled") throw refusal(r.status, "cancelled");
      voidActive(r, body.reason.trim());
      const from = r.status;
      Object.assign(r, { status: "Cancelled", cancelledBy: mockUser.referenceId, cancelledAt: nowStamp(), cancelReason: body.reason.trim() });
      history(r, "Cancelled", { from, reason: body.reason.trim(), referenceCode: r.referenceCode });
      settle(r);
      return `EVR ${r.referenceCode} cancelled.`;
    });
  }),

  http.post(`${base}/:id/mark-reviewed`, async ({ request, params }) => {
    const denied = refused(request, "evr.edit");
    if (denied) return denied;
    const body = (await request.json()) as EvrReasonRequest;
    return reasonError(body.reason) ?? single(() => {
      const r = find(request, Number(params.id));
      raced("review");
      if (r.status === "Cancelled") throw conflict("A cancelled EVR cannot be marked reviewed.");
      if (r.status === "Draft Ready") throw conflict("A flagged draft cannot be marked reviewed. Cancel it instead.");
      if (!r.needsReview) throw conflict("This EVR is not flagged for review.");
      Object.assign(r, { needsReview: false, reviewedAt: nowStamp() });
      history(r, "MarkedReviewed", { reason: body.reason.trim() });
      return `EVR ${r.referenceCode} marked reviewed.`;
    });
  }),

  http.post(`${base}/:id/memo/regenerate`, ({ request, params }) => refused(request, "evr.edit") ?? single(() => {
    const r = find(request, Number(params.id));
    if (r.status === "Cancelled") throw conflict("A cancelled EVR has no memo.");
    const generated = renderMemo(r);
    return ok({ memoStatus: r.memoStatus, memoError: r.memoError }, generated ? "Memo generated." : "The memo could not be generated.");
  })),

  http.post(`${base}/:id/signing/send`, async ({ request, params }) => {
    const denied = refused(request, "evr.edit");
    if (denied) return denied;
    const body = (await request.json()) as SendEvrForSigningRequest;
    return ccError(body.ccEmails) ?? single(() => {
      const warning = send(request, Number(params.id), body.headEmployeeId, body.ccEmails ?? []);
      const r = find(request, Number(params.id));
      return warning ? `EVR ${r.referenceCode} sent for signing. ${warning}` : `EVR ${r.referenceCode} sent for signing.`;
    });
  }),

  http.post(`${base}/:id/signing/resend`, ({ request, params }) => refused(request, "evr.edit") ?? single(() => {
    const r = find(request, Number(params.id));
    raced("resend");
    const active = r.signingRequests.find((s) => s.status === "Active");
    if (r.status !== "Issued" || !active) throw conflict("This EVR is not out for signing.");
    active.lastSentAt = nowStamp();
    const toTrainee = r.signatures.some((s) => s.role === "Head");
    history(r, "SigningResent", { signingRequestId: active.signingRequestId, to: toTrainee ? "Trainee" : "Head" });
    if (flag("evrMail", "fail")) return EMAIL_WARNING;
    return `Signing request for ${r.referenceCode} resent to ${toTrainee ? r.employeeName : active.headName}.`;
  })),

  http.post(`${base}/:id/signing/void`, async ({ request, params }) => {
    const denied = refused(request, "evr.edit");
    if (denied) return denied;
    const body = (await request.json()) as EvrReasonRequest;
    return reasonError(body.reason) ?? single(() => {
      const r = find(request, Number(params.id));
      raced("void");
      if (r.status !== "Issued" || !r.signingRequests.some((s) => s.status === "Active")) throw conflict("There is no active signing request to void.");
      voidActive(r, body.reason.trim());
      settle(r);
      return `Signing request for ${r.referenceCode} voided.`;
    });
  }),
];
