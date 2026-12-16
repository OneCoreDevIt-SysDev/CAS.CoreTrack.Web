import { HttpResponse, delay, http } from "msw";
import type {
  CreateEvrRuleSetRequest, EvrBulkResultDto, EvrMyReportDto, EvrReportDetailDto, EvrRuleSetDto, EvrSignPageDto,
  EvrTeamReportDto, SignEvrRequest, TeamCancelManyEvrRequest, TeamSignManyEvrRequest,
} from "@features/trainee-attendance/types";
import { mockUser } from "./fixtures";
import { PDF } from "./scorecards";
import { RULE_SET_V1, nowStamp, today } from "./evrData";
import { HEADS, defaultHead, reports, settle, traineeOf } from "./evrReportData";
import { actor, blank, fail, invalid, ok, refused, type Actor } from "./traineeAttendance";

/**
 * Mirrors Task 2c's EvrSigningController (My EVRs, the sign page) and EvrTeamController (Team Violation Reports), and
 * Task 2b's EvrRuleSetsController (Rule Settings), over the Violation Reports store (evrReportData.ts): the envelope, the
 * 400 keys and messages of EvrReportValidators.cs / EvrRuleSetValidator.cs, and the 403 / 404 / 409 texts of
 * EvrSigningRules. Shapes only: scope, the signing rules and the contract are the server's.
 *
 * Who signs (mocks/traineeAttendance.ts `actor`): the Admin is employee 1001 and signs nothing; the TL
 * (`coretrack.mock.evrRole = "TEAM_LEAD"`) is Maria Santos (2001), the head on EVR-2026-0181 (Noel Castro, awaiting
 * head); the Agent (`coretrack.mock.evrRole = "AGENT"`, no preview, so the page can sign) is Dan Villanueva (5004),
 * whose EVR-2026-0082 waits for his acknowledgement, or `coretrack.mock.evrMe = "5005"` for Elena Garcia, whose
 * EVR-2026-0093 still waits for the head ("Your immediate head must sign first."). An Admin opening an Issued EVR it does
 * not sign gets the 403; a draft or an unknown id gets the 404. More switches, in sessionStorage:
 * - `coretrack.mock.evrRace = "1"` (3b's): a sign answers the 409 of a second signature ("You have already signed this
 *   EVR."); team sign-many / cancel-many fail their first EVR with the 409 a move made meanwhile would cause.
 * - `coretrack.mock.evrRules = "none"` (or 3a's `evrRun = "norules"`): no rule set yet: an empty list, /active 404.
 * - `coretrack.mock.evrRuleSet400 = "1"`: the next create answers the server's 400 with every key it can send.
 */
const evr = "/api/evr";
const flag = (key: string, value: string) => sessionStorage.getItem(`coretrack.mock.${key}`) === value;
const PNG = /^data:image\/png;base64,[A-Za-z0-9+/=]+$/;
const NOT_SIGNER = "You are not the signer for this EVR.";

/** The caller's employee id (ICurrentUser.ActorAsync), by mock actor. */
function me(request: Request): number {
  const who = actor(request);
  if (who === "TEAM_LEAD") return 2001;
  if (who === "AGENT") return Number(sessionStorage.getItem("coretrack.mock.evrMe")) || 5004;
  return who === "ADMIN" ? mockUser.referenceId : 0;
}

/** ScopePolicies.Evr as the 3b mock reads it: Admin all, the TL team Alpha, an Agent nobody else. */
function reaches(who: Actor, r: EvrReportDetailDto): boolean {
  if (who === "ADMIN") return true;
  return who === "TEAM_LEAD" && traineeOf(r)?.teamId === 101;
}

class Refusal extends Error {
  readonly status: number;

  constructor(status: number, message: string) {
    super(message);
    this.status = status;
  }
}

const has = (r: EvrReportDetailDto, role: string) => r.signatures.some((s) => s.role === role);
const activeRequest = (r: EvrReportDetailDto) => r.signingRequests.find((s) => s.status === "Active");

/** EvrSignActions.RelatedAsync: the EVR and the caller's role (Head, Trainee or null = in reach but not a signer). */
function related(request: Request, id: number): { r: EvrReportDetailDto; role: "Head" | "Trainee" | null; who: number } {
  const who = me(request);
  const r = reports.find((x) => x.reportId === id);
  const notFound = new Refusal(404, `EVR with id ${id} was not found.`);
  if (!r) throw notFound;
  const role = r.employeeId === who ? "Trainee"
    : r.signingRequests.some((s) => s.headEmployeeId === who && s.status !== "Voided") ? "Head" : null;
  if (role === null && !reaches(actor(request), r)) throw notFound;
  if (r.status !== "Issued" && r.status !== "Signed") throw notFound;
  return { r, role, who };
}

/** EvrSigningRules.HeadSignBlocker / TraineeSignBlocker: the 403 / 409 text, or null when the caller can sign. */
function blocker(r: EvrReportDetailDto, role: "Head" | "Trainee", who: number): Refusal | null {
  const active = activeRequest(r);
  if (role === "Head") {
    if (r.status === "Signed") return new Refusal(409, "This EVR has already been signed.");
    if (r.status !== "Issued") return new Refusal(409, "This EVR can no longer be signed.");
    if (!active) return new Refusal(409, "This EVR is not out for signing.");
    if (active.headEmployeeId !== who) return new Refusal(403, NOT_SIGNER);
    if (has(r, "Head")) return new Refusal(409, "You have already signed this EVR.");
    return null;
  }
  if (r.status === "Signed" || has(r, "Trainee")) return new Refusal(409, "You have already signed this EVR.");
  if (r.status !== "Issued") return new Refusal(409, "This EVR can no longer be signed.");
  if (!active) return new Refusal(409, "This EVR is not out for signing yet.");
  if (!has(r, "Head")) return new Refusal(409, "Your immediate head must sign first.");
  return null;
}

/** A stand-in signature image for the fixtures (a 1×1 PNG); a real one comes from the signature pad. */
const STUB_SIGNATURE = "data:image/png;base64,iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mNkYAAAAAYAAjCB0C8AAAAASUVORK5CYII=";

function signPage(r: EvrReportDetailDto, role: "Head" | "Trainee", who: number): EvrSignPageDto {
  const block = blocker(r, role, who);
  const t = traineeOf(r);
  const request = activeRequest(r) ?? r.signingRequests.filter((s) => s.status === "Completed").at(-1);
  return {
    reportId: r.reportId, referenceCode: r.referenceCode, traineeName: r.employeeName, eid: r.eid, position: r.employeePosition,
    departmentName: r.departmentName, teamName: t?.teamName ?? r.teamName, level: r.level, sanction: r.effectiveSanction,
    policyBasis: r.policyBasisOverride || r.policyBasis, occurrenceDates: r.occurrenceDates, absenceCount: r.absenceCount,
    lateCount: r.lateCount, lateMinutesTotal: r.lateMinutesTotal, issuedDate: r.issuedDate, status: r.status,
    signingState: r.signingState, headName: request?.headName, myRole: role, canSign: block === null,
    waitingMessage: block?.message, traineeExplanation: r.traineeExplanation, memoAvailable: true,
    signatures: r.signatures.filter((s) => s.role === "Head" || s.role === "Trainee")
      .map((s) => ({ ...s, signature: signatures.get(`${r.reportId}:${s.role}`) ?? STUB_SIGNATURE })),
  };
}

/** The images signed in this session (the 3b store keeps names and times only). */
const signatures = new Map<string, string>();

function myRow(r: EvrReportDetailDto): EvrMyReportDto {
  return {
    reportId: r.reportId, referenceCode: r.referenceCode, traineeName: r.employeeName, eid: r.eid, departmentName: r.departmentName,
    level: r.level, sanction: r.effectiveSanction, issuedDate: r.issuedDate, status: r.status, signingState: r.signingState,
    memoAvailable: true, headSignedAt: r.signatures.find((s) => s.role === "Head")?.signedAt,
    traineeSignedAt: r.signatures.find((s) => s.role === "Trainee")?.signedAt,
  };
}

const issuedOrSigned = (r: EvrReportDetailDto) => r.status === "Issued" || r.status === "Signed";
const newestIssued = (a: EvrReportDetailDto, b: EvrReportDetailDto) =>
  (b.issuedDate ?? "").localeCompare(a.issuedDate ?? "") || b.reportId - a.reportId;

/** EvrSigningService.AwaitsMe. */
function awaitsMe(r: EvrReportDetailDto, who: number): boolean {
  const active = activeRequest(r);
  if (r.status !== "Issued" || !active) return false;
  return (active.headEmployeeId === who && !has(r, "Head")) || (r.employeeId === who && has(r, "Head") && !has(r, "Trainee"));
}

function history(r: EvrReportDetailDto, action: string, who: number, detail?: object) {
  r.history.unshift({ action, detail: detail ? JSON.stringify(detail) : null, performedBy: who, performedAt: nowStamp() });
}

/** Signs as `role` (EvrSignActions.SignAsHeadAsync / SignAsTraineeAsync); throws the server's refusal. */
function sign(request: Request, id: number, role: "Head" | "Trainee", signature: string, explanation?: string | null): string {
  const { r, role: mine, who } = related(request, id);
  if (mine === null || mine !== role) throw new Refusal(403, NOT_SIGNER);
  if (flag("evrRace", "1")) throw new Refusal(409, "You have already signed this EVR.");
  const block = blocker(r, role, who);
  if (block) throw block;
  const name = role === "Head" ? HEADS.find((h) => h.employeeId === who)?.name ?? "Immediate head" : r.employeeName;
  r.signatures.push({ role, signerName: name, signedAt: nowStamp() });
  signatures.set(`${r.reportId}:${role}`, signature);
  if (role === "Trainee") {
    r.status = "Signed";
    r.traineeExplanation = explanation?.trim() || undefined;
    Object.assign(activeRequest(r)!, { status: "Completed", completedAt: nowStamp() });
  }
  history(r, role === "Head" ? "HeadSigned" : "TraineeSigned", who);
  settle(r);
  return role === "Head" ? "Signed. The employee has been asked to acknowledge the EVR." : "Thank you. Your acknowledgement has been recorded.";
}

async function single(run: () => Response | string): Promise<Response> {
  await delay(300);
  try {
    const result = run();
    return typeof result === "string" ? ok(undefined, result) : result;
  } catch (error) {
    if (error instanceof Refusal) return fail(error.status, error.message);
    throw error;
  }
}

function bulk(ids: number[], run: (id: number, index: number) => void): EvrBulkResultDto {
  const result: EvrBulkResultDto = { doneCount: 0, failedCount: 0, failures: [], warnings: [] };
  ids.forEach((id, index) => {
    try {
      run(id, index);
      result.doneCount++;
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

/** `EvrRequestRules.Ids` + the signature / reason rules: the 400 a team bulk request would get, or null. */
function bulkError(ids: number[] | undefined, verb: string, extra: Record<string, string[]>) {
  const errors: Record<string, string[]> = { ...extra };
  if (!ids || ids.length === 0) errors.Ids = [`Select at least one EVR to ${verb}.`];
  else if (new Set(ids).size > 10) errors.Ids = [`${verb[0].toUpperCase()}${verb.slice(1)} at most 10 EVRs at a time.`];
  return Object.keys(errors).length > 0 ? invalid(errors) : null;
}

const signatureErrors = (signature?: string): Record<string, string[]> =>
  (!signature || !PNG.test(signature) ? { Signature: ["Draw your signature first."] } : {});

function teamRow(r: EvrReportDetailDto, who: number): EvrTeamReportDto {
  const t = traineeOf(r);
  const head = blocker(r, "Head", who);
  return {
    reportId: r.reportId, referenceCode: r.referenceCode, employeeId: r.employeeId, eid: r.eid, traineeName: r.employeeName,
    teamName: t?.teamName ?? r.teamName, teamLeadName: defaultHead(r)?.name, level: r.level, sanctionName: r.sanctionName,
    sanctionOverride: r.sanctionOverride, effectiveSanction: r.effectiveSanction, status: r.status, signingState: r.signingState,
    headName: activeRequest(r)?.headName, createdAt: r.createdAt, issuedDate: r.issuedDate, memoAvailable: r.status !== "Cancelled",
    canSign: head === null, canCancel: r.status === "Issued" && r.employeeId !== who,
  };
}

const memo = (r: EvrReportDetailDto) => new HttpResponse(PDF, {
  headers: { "Content-Type": "application/pdf", "Content-Disposition": `attachment; filename="${r.referenceCode} - ${r.employeeName}.pdf"` },
});

// ---- Rule sets (EvrRuleSetsController) ----------------------------------------------------------------------------

/** The rule set store; New rule set version adds to it until the page reloads. */
const ruleSets: EvrRuleSetDto[] = [RULE_SET_V1];
const noRules = () => flag("evrRules", "none") || flag("evrRun", "norules");

/** R12 for the global sets: effective on or before today, newest effective date then version. */
const activeRuleSet = () => ruleSets.filter((s) => s.departmentIds.length === 0 && s.effectiveDate <= today)
  .sort((a, b) => b.effectiveDate.localeCompare(a.effectiveDate) || b.version - a.version)[0];

/** EvrRuleSetValidator.Validate, as the server words it (every error at once). */
function ruleSetErrors(body: CreateEvrRuleSetRequest): string[] {
  const errors: string[] = [];
  if (body.effectiveDate < today) errors.push("Effective date cannot be in the past.");
  if (body.graceMinutes < 0) errors.push("Grace minutes cannot be negative.");
  if (body.settlementDays < 0) errors.push("Settlement days cannot be negative.");
  if (body.scoreWeightPercent <= 0 || body.scoreWeightPercent > 100) errors.push("Score weight must be above 0 and at most 100.");
  const levels = [...(body.levels ?? [])].sort((a, b) => a.level - b.level);
  if (levels.map((l) => l.level).join() !== "1,2,3,4") return [...errors, "Levels 1 to 4 must each be given exactly once."];
  if (levels.slice(0, 3).some((l) => l.scorePercent === null)) errors.push("Levels 1 to 3 need a score.");
  if (levels[3].scorePercent !== null) errors.push("Level 4 has no score (Below Certification Threshold).");
  if (levels.some((l) => blank(l.sanctionName))) errors.push("Every level needs a sanction name.");
  return errors;
}

export const evrSigningHandlers = [
  // ---- My EVRs and the sign page (evr.acknowledge) ----------------------------------------------------------------
  http.get(`${evr}/signing/my`, async ({ request }) => {
    const denied = refused(request, "evr.acknowledge");
    if (denied) return denied;
    await delay(200);
    const who = me(request);
    return ok(reports.filter((r) => r.employeeId === who && issuedOrSigned(r)).sort(newestIssued).map(myRow));
  }),

  http.get(`${evr}/signing/to-sign`, async ({ request }) => {
    const denied = refused(request, "evr.acknowledge");
    if (denied) return denied;
    await delay(200);
    const who = me(request);
    const includeSigned = new URL(request.url).searchParams.get("includeSigned") === "true";
    const mine = reports.filter((r) => issuedOrSigned(r) && (r.employeeId === who
      || r.signingRequests.some((s) => s.headEmployeeId === who && s.status !== "Voided")));
    return ok(mine.filter((r) => includeSigned || awaitsMe(r, who)).sort(newestIssued).map(myRow));
  }),

  http.get(`${evr}/signing/:id/memo`, ({ request, params }) => refused(request, "evr.acknowledge") ?? single(() => {
    const { r, role } = related(request, Number(params.id));
    if (role === null) throw new Refusal(403, NOT_SIGNER);
    return memo(r);
  })),

  http.get(`${evr}/signing/:id`, ({ request, params }) => refused(request, "evr.acknowledge") ?? single(() => {
    const { r, role, who } = related(request, Number(params.id));
    if (role === null) throw new Refusal(403, NOT_SIGNER);
    return ok(signPage(r, role, who));
  })),

  http.post(`${evr}/signing/:id/sign-head`, async ({ request, params }) => {
    const denied = refused(request, "evr.acknowledge");
    if (denied) return denied;
    const body = (await request.json()) as SignEvrRequest;
    const bad = signatureErrors(body.signature);
    if (Object.keys(bad).length > 0) return invalid(bad);
    return single(() => sign(request, Number(params.id), "Head", body.signature));
  }),

  http.post(`${evr}/signing/:id/sign-trainee`, async ({ request, params }) => {
    const denied = refused(request, "evr.acknowledge");
    if (denied) return denied;
    const body = (await request.json()) as SignEvrRequest;
    const errors = signatureErrors(body.signature);
    if ((body.explanation ?? "").trim().length > 2000) errors.Explanation = ["The explanation is limited to 2000 characters."];
    if (Object.keys(errors).length > 0) return invalid(errors);
    return single(() => sign(request, Number(params.id), "Trainee", body.signature, body.explanation));
  }),

  // ---- Team Violation Reports (evr.team) --------------------------------------------------------------------------
  http.get(`${evr}/team/reports`, async ({ request }) => {
    const denied = refused(request, "evr.team");
    if (denied) return denied;
    await delay(250);
    const who = actor(request);
    const status = (new URL(request.url).searchParams.get("status") ?? "").trim();
    const rows = flag("evrEmpty", "1") ? [] : reports.filter((r) => reaches(who, r)
      // Ruling R11: no status hides Cancelled; "All" shows every status; any other value is that status only.
      && (status === "" ? r.status !== "Cancelled" : status.toLowerCase() === "all" || r.status === status));
    return ok([...rows].sort((a, b) => b.createdAt.localeCompare(a.createdAt)).map((r) => teamRow(r, me(request))));
  }),

  http.get(`${evr}/team/:id/memo`, ({ request, params }) => refused(request, "evr.team") ?? single(() => {
    const r = reports.find((x) => x.reportId === Number(params.id) && reaches(actor(request), x));
    if (!r) throw new Refusal(404, `EVR with id ${String(params.id)} was not found.`);
    if (r.status === "Cancelled") throw new Refusal(409, "A cancelled EVR has no memo.");
    return memo(r);
  })),

  http.post(`${evr}/team/sign-many`, async ({ request }) => {
    const denied = refused(request, "evr.team");
    if (denied) return denied;
    const body = (await request.json()) as TeamSignManyEvrRequest;
    const bad = bulkError(body.ids, "sign", signatureErrors(body.signature));
    if (bad) return bad;
    await delay(500);
    const result = bulk(body.ids, (id, index) => {
      if (index === 0 && flag("evrRace", "1")) throw new Refusal(409, "You have already signed this EVR.");
      sign(request, id, "Head", body.signature);
    });
    return ok(result, bulkMessage(result, "signed"));
  }),

  http.post(`${evr}/team/cancel-many`, async ({ request }) => {
    const denied = refused(request, "evr.team");
    if (denied) return denied;
    const body = (await request.json()) as TeamCancelManyEvrRequest;
    const reason: Record<string, string[]> = blank(body.reason) ? { Reason: ["A reason is required."] }
      : body.reason.trim().length > 500 ? { Reason: ["The reason is limited to 500 characters."] } : {};
    const bad = bulkError(body.ids, "cancel", reason);
    if (bad) return bad;
    await delay(500);
    const who = me(request);
    const result = bulk(body.ids, (id, index) => {
      const r = reports.find((x) => x.reportId === id && reaches(actor(request), x));
      if (!r) throw new Refusal(404, `EVR with id ${id} was not found.`);
      if (r.employeeId === who) throw new Refusal(409, "You cannot change a record about yourself.");
      if (r.status === "Cancelled") throw new Refusal(409, "This EVR is already cancelled.");
      // The race switch: the EVR was signed meanwhile, so it is no longer Issued.
      if (r.status !== "Issued" || (index === 0 && flag("evrRace", "1"))) throw new Refusal(409, "Team leads can cancel issued EVRs only.");
      const active = activeRequest(r);
      if (active) Object.assign(active, { status: "Voided", voidedBy: who, voidedAt: nowStamp(), voidReason: body.reason.trim() });
      r.signatures = r.signatures.filter((s) => s.role === "Approver");
      Object.assign(r, { status: "Cancelled", cancelledBy: who, cancelledAt: nowStamp(), cancelReason: body.reason.trim() });
      history(r, "Cancelled", who, { from: "Issued", reason: body.reason.trim(), referenceCode: r.referenceCode });
      settle(r);
    });
    return ok(result, bulkMessage(result, "cancelled"));
  }),

  // ---- Rule sets (reads evr.view; create evr.settings + reach All) ------------------------------------------------
  http.get(`${evr}/rule-sets/active`, ({ request }) => {
    const denied = refused(request, "evr.view");
    if (denied) return denied;
    const active = noRules() ? undefined : activeRuleSet();
    return active ? ok(active) : fail(404, "No rule set is effective today.");
  }),

  http.get(`${evr}/rule-sets`, ({ request }) =>
    refused(request, "evr.view") ?? ok(noRules() ? [] : [...ruleSets].sort((a, b) => b.version - a.version))),

  http.post(`${evr}/rule-sets`, async ({ request }) => {
    const denied = refused(request, "evr.settings");
    if (denied) return denied;
    const body = (await request.json()) as CreateEvrRuleSetRequest;
    await delay(400);
    if (flag("evrRuleSet400", "1")) {
      sessionStorage.removeItem("coretrack.mock.evrRuleSet400");
      return invalid({
        RuleSet: ["Effective date cannot be in the past.", "The absences bounds must increase from level to level.", "Levels 1 to 3 need a score."],
        "Levels[1].SanctionName": ["The sanction name is limited to 200 characters."],
        "Levels[3].CertificationEffectText": ["The certification effect text is limited to 1000 characters."],
      });
    }
    const errors = ruleSetErrors(body);
    if (errors.length > 0) return invalid({ RuleSet: errors });
    if (flag("evrRace", "1")) return fail(409, "Another rule set version was created at the same time. Reload and try again.");
    const created: EvrRuleSetDto = {
      ruleSetId: Math.max(...ruleSets.map((s) => s.ruleSetId)) + 1, version: Math.max(...ruleSets.map((s) => s.version)) + 1,
      effectiveDate: body.effectiveDate, graceMinutes: body.graceMinutes, settlementDays: body.settlementDays,
      scoreWeightPercent: body.scoreWeightPercent, draftOnSameLevelOccurrence: body.draftOnSameLevelOccurrence, isActive: true,
      createdAt: nowStamp(), departmentIds: [],
      levels: body.levels.map((l) => ({ ...l, sanctionName: l.sanctionName.trim() })),
    };
    ruleSets.push(created);
    return ok(created, `Rule set version ${created.version} created.`);
  }),
];
