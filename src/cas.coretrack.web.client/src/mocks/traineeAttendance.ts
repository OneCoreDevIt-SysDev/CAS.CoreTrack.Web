import { HttpResponse, delay, http } from "msw";
import { PREVIEW_HEADER } from "@shared/coretrack/lib/preview";
import type {
  AddEvrRemarkRequest, EnrolEvrTraineeRequest, EvrCapabilitiesDto, EvrCertificationRowDto, EvrDetectionRunDto, EvrTraineeRowDto,
  ExcludeEvrTraineeRequest, ExtendEvrTraineeRequest, RecomputeEvrCertificationRequest, RunEvrDetectionRequest,
} from "@features/trainee-attendance/types";
import { MOCK_ROLE, mockUser } from "./fixtures";
import {
  ROSTER, RULE_SET_V1, addDays, certificationOf, daysOf, detailOf, extensions, nowStamp, recomputes, remarks, today, trainees,
} from "./evrData";
import { traineeReportsOf } from "./evrReportData";

/**
 * Mirrors the Trainee Attendance controllers Task 3a calls (EvrTraineesController, EvrDetectionController, the
 * evr.view reads of EvrRuleSetsController, and EvrCertificationsController with Task 4a's list and recompute): the
 * envelope, the 400 field keys and messages of EvrValidators.cs, the 404s and the old portal's 409 texts. The roster
 * endpoints (Add trainee, Run detection, the Roster and Team Roster pages) are in evrRosters.ts. Shapes only: scope,
 * counting and the contract are the server's and are checked against the API.
 *
 * Roles: the full fixture role is an Admin (every evr.* code, reach All). VITE_MOCK_ROLE=hr or readonly, or a preview
 * as HR, holds no evr code (403, ruling R13 (bm)). A preview as Agent holds evr.view and evr.acknowledge: an empty
 * Tracker and a 404 on every trainee (2b decision 9). Switches, in sessionStorage:
 * - `coretrack.mock.evrRole = "TEAM_LEAD"`: a TL with evr.view/note/team/acknowledge who reaches team Alpha only; no
 *   Add trainee or Run detection, and the roster endpoints answer 403 (ruling R27). `"AGENT"` (Task 4b): an Agent
 *   without a preview, so the trainee can sign on the sign page (see mocks/evrSigning.ts).
 * The rule-set reads and the create are in mocks/evrSigning.ts (Task 4b), over a store a new version is added to.
 * - `coretrack.mock.evrRun = "errors" | "failed" | "busy" | "norules"`: the next runs answer CompletedWithErrors,
 *   Failed (both 200, ruling R26), or the 409 of a run in progress / no rule set.
 * - `coretrack.mock.evrEmpty = "1"`: no trainees at all (the empty states).
 */
const evr = "/api/evr";

export const ok = <T,>(data?: T, message = "") => HttpResponse.json({ isSuccess: true, message, data });
export const fail = (status: number, message: string, errors?: Record<string, string[]>) => HttpResponse.json({ isSuccess: false, message, errors }, { status });
export const invalid = (errors: Record<string, string[]>) => fail(400, "One or more validation errors occurred.", errors);
const notFound = (id: number) => fail(404, `Enrolment with id ${id} was not found.`);

export type Actor = "ADMIN" | "TEAM_LEAD" | "AGENT" | "NONE";

/** Who the mock caller is (see the header). */
export function actor(request: Request): Actor {
  const preview = mockUser.canPreview ? request.headers.get(PREVIEW_HEADER) : null;
  if (MOCK_ROLE !== "full" || preview === "HR_PERSONNEL") return "NONE";
  if (preview === "AGENT") return "AGENT";
  const role = sessionStorage.getItem("coretrack.mock.evrRole");
  // "AGENT" without a preview (Task 4b): the trainee who signs on the sign page (a preview is read-only, so cannot).
  return role === "TEAM_LEAD" ? "TEAM_LEAD" : role === "AGENT" ? "AGENT" : "ADMIN";
}

const GRANTS: Record<Actor, readonly string[]> = {
  ADMIN: ["evr.view", "evr.enrol", "evr.detect", "evr.edit", "evr.approve", "evr.note", "evr.roster", "evr.settings", "evr.team", "evr.acknowledge"],
  TEAM_LEAD: ["evr.view", "evr.note", "evr.team", "evr.acknowledge"],
  AGENT: ["evr.view", "evr.acknowledge"],
  NONE: [],
};

/** The [HasPermission] check: null when allowed. */
export function refused(request: Request, permission: string) {
  return GRANTS[actor(request)].includes(permission) ? null : fail(403, `Missing permission '${permission}'.`);
}

/** ScopePolicies.Evr: Admin all, a TL their roster team (Alpha), an Agent nobody else. */
function visible(request: Request): EvrTraineeRowDto[] {
  if (sessionStorage.getItem("coretrack.mock.evrEmpty") === "1") return [];
  const who = actor(request);
  if (who === "AGENT") return [];
  return who === "TEAM_LEAD" ? trainees.filter((t) => t.teamId === 101) : trainees;
}

function find(request: Request, id: number) {
  return visible(request).find((t) => t.enrolmentId === id);
}

const stageOf = (day: number) => (day <= 30 ? "1-30" : day <= 60 ? "31-60" : day <= 90 ? "61-90" : "91+");

export const blank = (value: string | null | undefined) => !value || value.trim() === "";

let nextRunId = 41;
let nextRemarkId = 100;

export const traineeAttendanceHandlers = [
  // ---- EvrTraineesController ---------------------------------------------------------------------------------------
  http.get(`${evr}/trainees/permissions`, ({ request }) => {
    const denied = refused(request, "evr.view");
    if (denied) return denied;
    const has = (code: string) => GRANTS[actor(request)].includes(code);
    const caps: EvrCapabilitiesDto = {
      canView: has("evr.view"), canEnrol: has("evr.enrol"), canDetect: has("evr.detect"), canEdit: has("evr.edit"),
      canApprove: has("evr.approve"), canNote: has("evr.note"), canTeam: has("evr.team"), canRoster: has("evr.roster"),
      canSettings: has("evr.settings"), canAcknowledge: has("evr.acknowledge"),
    };
    return ok(caps);
  }),

  http.get(`${evr}/trainees`, async ({ request }) => {
    const denied = refused(request, "evr.view");
    if (denied) return denied;
    await delay(250);
    const q = new URL(request.url).searchParams;
    const status = q.get("status") || "Active";
    const rows = visible(request).filter((t) =>
      (status === "All" || t.trackerStatus === status)
      && (!q.get("stage") || stageOf(t.dayNumber) === q.get("stage"))
      && (!q.get("startFrom") || t.windowStart >= q.get("startFrom")!)
      && (!q.get("startTo") || t.windowStart <= q.get("startTo")!)
      && (!q.get("departmentId") || t.departmentId === Number(q.get("departmentId")))
      && (!q.get("teamId") || t.teamId === Number(q.get("teamId"))));
    const levelTiles = [0, 1, 2, 3, 4].map((level) => ({ level, count: rows.filter((r) => r.currentLevel === level).length }));
    return ok({ rows, levelTiles });
  }),

  http.get(`${evr}/trainees/:id/days`, async ({ request, params }) => {
    const denied = refused(request, "evr.view");
    if (denied) return denied;
    const trainee = find(request, Number(params.id));
    if (!trainee) return notFound(Number(params.id));
    await delay(200);
    return ok(daysOf(trainee));
  }),

  http.get(`${evr}/trainees/:id`, async ({ request, params }) => {
    const denied = refused(request, "evr.view");
    if (denied) return denied;
    const trainee = find(request, Number(params.id));
    if (!trainee) return notFound(Number(params.id));
    await delay(200);
    // The Violation reports tab reads the report store (mocks/evrReportData.ts), so its links open the same EVRs.
    return ok({ ...detailOf(trainee), reports: traineeReportsOf(trainee.enrolmentId) });
  }),

  http.post(`${evr}/trainees`, async ({ request }) => {
    const denied = refused(request, "evr.enrol");
    if (denied) return denied;
    const body = (await request.json()) as EnrolEvrTraineeRequest;
    const errors: Record<string, string[]> = {};
    if (!(body.employeeId > 0)) errors.EmployeeId = ["Employee is required."];
    if (blank(body.reason)) errors.Reason = ["A reason is required."];
    else if (body.reason.trim().length > 1000) errors.Reason = ["The reason is limited to 1000 characters."];
    if (Object.keys(errors).length > 0) return invalid(errors);
    const employee = ROSTER.find((e) => e.employeeId === body.employeeId);
    if (!employee) return fail(409, "Only employees in an OPS department can be enrolled.");
    const start = body.startDate || employee.dateHired;
    if (addDays(start, 89) < today) return fail(409, `The 90-day window starting ${start} has already ended.`);
    const existing = trainees.find((t) => t.employeeId === body.employeeId);
    if (existing && existing.trackerStatus !== "Excluded") return fail(409, "This employee is already enrolled for that start date.");
    await delay(300);
    if (existing) {
      Object.assign(existing, { trackerStatus: "Active", enrolmentStatus: "Active" });
      return ok({ enrolmentId: existing.enrolmentId, reinstated: true }, "Trainee reinstated.");
    }
    const enrolmentId = Math.max(...trainees.map((t) => t.enrolmentId)) + 1;
    const dayNumber = Math.max(0, Math.round((Date.parse(today) - Date.parse(start)) / 86_400_000) + 1);
    trainees.push({
      enrolmentId, employeeId: employee.employeeId, eid: employee.eid, employeeName: employee.name,
      departmentId: employee.departmentId, departmentName: employee.departmentName, teamId: employee.teamId, teamName: employee.teamName,
      dateHired: employee.dateHired, windowStart: start, windowEnd: addDays(start, 89), dayNumber, windowDays: 90,
      enrolmentStatus: "Active", trackerStatus: "Active", source: "Manual", hasBeenEvaluated: false,
      absenceCount: 0, lateCount: 0, lateMinutesTotal: 0, currentLevel: 0,
    });
    return ok({ enrolmentId, reinstated: false }, "Trainee enrolled.");
  }),

  http.put(`${evr}/trainees/:id/exclude`, async ({ request, params }) => {
    const denied = refused(request, "evr.enrol");
    if (denied) return denied;
    const body = (await request.json()) as ExcludeEvrTraineeRequest;
    if (blank(body.reason)) return invalid({ Reason: ["A reason is required."] });
    if (body.reason.trim().length > 1000) return invalid({ Reason: ["The reason is limited to 1000 characters."] });
    const trainee = find(request, Number(params.id));
    if (!trainee) return notFound(Number(params.id));
    if (trainee.enrolmentStatus !== "Active") return fail(409, "Only an active trainee can be removed.");
    await delay(300);
    Object.assign(trainee, { trackerStatus: "Excluded", enrolmentStatus: "Excluded" });
    return ok(undefined, "Trainee removed from attendance tracking.");
  }),

  http.put(`${evr}/trainees/:id/extend`, async ({ request, params }) => {
    const denied = refused(request, "evr.enrol");
    if (denied) return denied;
    const body = (await request.json()) as ExtendEvrTraineeRequest;
    const errors: Record<string, string[]> = {};
    if (!Number.isInteger(body.days) || body.days < 1 || body.days > 90) errors.Days = ["Extend by 1 to 90 days."];
    if (blank(body.reason)) errors.Reason = ["A reason is required."];
    else if (body.reason.trim().length > 500) errors.Reason = ["The reason is limited to 500 characters."];
    if (Object.keys(errors).length > 0) return invalid(errors);
    const trainee = find(request, Number(params.id));
    if (!trainee) return notFound(Number(params.id));
    if (trainee.periodEndDate) return fail(409, `Not extended: ${trainee.endReason ?? "the period ended early"}. The period would end early at the next detection run.`);
    await delay(300);
    const previousEnd = trainee.windowEnd;
    Object.assign(trainee, {
      windowEnd: addDays(previousEnd, body.days), windowDays: trainee.windowDays + body.days, trackerStatus: "Active",
    });
    extensions.set(trainee.enrolmentId, [...(extensions.get(trainee.enrolmentId) ?? []), {
      days: body.days, reason: body.reason.trim(), previousEnd, newEnd: trainee.windowEnd,
      performedBy: mockUser.referenceId, performedByName: mockUser.fullName, performedAt: nowStamp(),
    }]);
    return ok(undefined, `Training extended by ${body.days} day(s), to ${trainee.windowEnd}.`);
  }),

  http.post(`${evr}/trainees/:id/remarks`, async ({ request, params }) => {
    const denied = refused(request, "evr.note");
    if (denied) return denied;
    const body = (await request.json()) as AddEvrRemarkRequest;
    if (blank(body.remark)) return invalid({ Remark: ["The remark is empty."] });
    if (body.remark.trim().length > 2000) return invalid({ Remark: ["Remarks are limited to 2000 characters."] });
    const trainee = find(request, Number(params.id));
    if (!trainee) return notFound(Number(params.id));
    await delay(250);
    const remark = {
      traineeRemarkId: nextRemarkId++, remark: body.remark.trim(), createdBy: mockUser.referenceId,
      createdByName: mockUser.fullName, createdAt: nowStamp(),
    };
    remarks.set(trainee.enrolmentId, [remark, ...(remarks.get(trainee.enrolmentId) ?? [])]);
    return ok(remark);
  }),

  // ---- EvrDetectionController -------------------------------------------------------------------------------------
  http.post(`${evr}/detection/run`, async ({ request }) => {
    const denied = refused(request, "evr.detect");
    if (denied) return denied;
    const body = (await request.json()) as RunEvrDetectionRequest;
    if (body.rangeStart > body.rangeEnd) return invalid({ RangeEnd: ["The start date must be on or before the end date."] });
    const mode = sessionStorage.getItem("coretrack.mock.evrRun");
    if (mode === "busy") return fail(409, "A detection run is already in progress. Try again in a few minutes.");
    if (mode === "norules") return fail(409, "No rule set exists. Create a rule set before running detection.");
    await delay(1200); // a real run re-scores every trainee; this keeps "Running…" on screen in dev
    const lastSettled = addDays(today, -RULE_SET_V1.settlementDays);
    const processed = trainees.filter((t) => t.enrolmentStatus === "Active" && (!body.departmentId || t.departmentId === body.departmentId)
      && (!body.teamId || t.teamId === body.teamId)).length;
    const failed = mode === "failed";
    const run: EvrDetectionRunDto = {
      detectionRunId: nextRunId++, triggerType: "Manual", rangeStart: body.rangeStart,
      rangeEnd: body.rangeEnd > lastSettled ? lastSettled : body.rangeEnd, departmentId: body.departmentId, teamId: body.teamId,
      status: failed ? "Failed" : mode === "errors" ? "CompletedWithErrors" : "Completed",
      startedBy: mockUser.referenceId, startedAt: nowStamp(), finishedAt: nowStamp(),
      traineesProcessed: failed ? 0 : processed, traineesFinalised: failed ? 0 : 1, eventsCreated: failed ? 0 : 2, eventsFlagged: failed ? 0 : 1,
      eventsWithdrawn: 0, draftsCreated: failed ? 0 : 2, draftsUpdated: failed ? 0 : 3, draftsRemoved: failed ? 0 : 1, draftsSuperseded: failed ? 0 : 1,
      errors: failed
        ? ["Run failed: The attendance source did not answer."]
        : mode === "errors" ? ["Enrolment 4: The attendance log for 2026-12-03 could not be read.", "Employee 5106: No rule set is effective on 2026-12-01."] : [],
    };
    return ok(run, failed ? "Detection run failed." : "Detection completed.");
  }),

  http.get(`${evr}/detection/runs`, ({ request }) => refused(request, "evr.detect") ?? ok([])),

  // ---- Certification (evr.view); the rule-set handlers moved to evrSigning.ts (Task 4b) -----------------------------

  http.get(`${evr}/certifications/:id`, ({ request, params }) => {
    const denied = refused(request, "evr.view");
    if (denied) return denied;
    const trainee = find(request, Number(params.id));
    const summary = trainee ? certificationOf(trainee) : undefined;
    return summary ? ok(summary) : fail(404, "This trainee has no certification summary yet.");
  }),

  // ---- Certification Summary (Task 4a; EvrCertificationsController) -----------------------------------------------
  // GET / (evr.view): frozen rows for Completed trainees, live rows for Active and Finalising ones; Excluded trainees
  // have no row. The server's filters, applied to every row (the period-end range included), sorted by period end.
  http.get(`${evr}/certifications`, async ({ request }) => {
    const denied = refused(request, "evr.view");
    if (denied) return denied;
    await delay(200);
    const q = new URL(request.url).searchParams;
    const num = (name: string) => (q.get(name) ? Number(q.get(name)) : null);
    const text = (name: string) => q.get(name) ?? "";
    const term = text("search").trim().toLowerCase();
    const rows = visible(request).flatMap((t) => {
      const row = certificationRowOf(t);
      return row ? [row] : [];
    });
    return ok(rows.filter((r) =>
      (num("departmentId") === null || r.departmentId === num("departmentId"))
      && (num("teamId") === null || r.teamId === num("teamId"))
      && (!text("periodEndFrom") || r.periodEnd >= text("periodEndFrom"))
      && (!text("periodEndTo") || r.periodEnd <= text("periodEndTo"))
      && (!text("hiredFrom") || (r.dateHired ?? "") >= text("hiredFrom"))
      && (!text("hiredTo") || (r.dateHired ?? "9999") <= text("hiredTo"))
      && (!text("endType") || r.endType.toLowerCase() === text("endType").toLowerCase())
      && (num("finalLevel") === null || r.finalLevel === num("finalLevel"))
      && (!text("stage") || stageOf(r.dayNumber) === text("stage"))
      && (!term || r.traineeName.toLowerCase().includes(term) || (r.eid ?? "").toLowerCase().includes(term)))
      .sort((a, b) => a.periodEnd.localeCompare(b.periodEnd) || a.traineeName.localeCompare(b.traineeName)));
  }),

  // POST /{id}/recompute (evr.settings, reach All): 404 before the summary is frozen; the reason is required (≤ 500).
  http.post(`${evr}/certifications/:id/recompute`, async ({ request, params }) => {
    const denied = refused(request, "evr.settings");
    if (denied) return denied;
    const body = (await request.json()) as RecomputeEvrCertificationRequest;
    await delay(300);
    const trainee = find(request, Number(params.id));
    if (!trainee || !certificationOf(trainee)) return fail(404, "This trainee has no certification summary yet.");
    const reason = body.reason?.trim() ?? "";
    if (!reason) return invalid({ Reason: ["A reason is required."] });
    if (reason.length > 500) return invalid({ Reason: ["The reason is limited to 500 characters."] });
    recomputes.set(trainee.enrolmentId, [...(recomputes.get(trainee.enrolmentId) ?? []), { at: nowStamp(), reason }]);
    return ok(certificationOf(trainee), "Certification summary recomputed.");
  }),
];

/** One Certification Summary row: the frozen summary once Completed, the live numbers while Active or Finalising. */
function certificationRowOf(t: EvrTraineeRowDto): EvrCertificationRowDto | null {
  if (t.trackerStatus === "Excluded") return null;
  const frozen = certificationOf(t);
  if (frozen) {
    const { history: _history, ...row } = frozen;
    return row;
  }
  const level = t.currentLevel;
  return {
    certificationSummaryId: 0, enrolmentId: t.enrolmentId, employeeId: t.employeeId, eid: t.eid, traineeName: t.employeeName,
    departmentId: t.departmentId, departmentName: t.departmentName, teamId: t.teamId, teamName: t.teamName,
    position: "Customer Service Representative", dateHired: t.dateHired, windowStart: t.windowStart, windowEnd: t.windowEnd,
    periodEnd: t.periodEndDate ?? t.windowEnd, dayNumber: t.dayNumber, windowDays: t.windowDays,
    endType: t.trackerStatus === "Finalising" ? "Finalising" : "In training", endReason: t.endReason, ruleSetVersion: 1,
    finalLevel: level, sanctionName: level > 0 ? RULE_SET_V1.levels[level - 1].sanctionName : undefined,
    scorePercent: t.scorePercent, scorePoints: t.scorePoints, absenceCount: t.absenceCount, lateCount: t.lateCount,
    lateMinutesTotal: t.lateMinutesTotal, isFinalised: false, hasBeenEvaluated: t.hasBeenEvaluated,
    evaluatedThrough: t.evaluatedThroughDate, recomputeCount: 0,
    evrsIssued: Math.max(0, level - 1), evrsSigned: Math.max(0, level - 2), evrsOpen: level > 0 ? 1 : 0, evrsCancelled: 0,
    highestLevelIssued: level > 1 ? level - 1 : undefined,
  };
}
