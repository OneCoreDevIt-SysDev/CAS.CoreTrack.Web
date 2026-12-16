import { createCrudApi } from "@shared/api/crudFactory";
import { request, requestBlob, requestMessage, requestVoid } from "@shared/api/httpClient";
import type { DropDownDto } from "@shared/types/api.types";
import type {
  AddEvrNoteRequest,
  AddEvrRemarkRequest,
  ApproveEvrRequest,
  ApproveManyEvrRequest,
  CreateEvrRuleSetRequest,
  CreateManualEvrRequest,
  EnrolEvrTraineeRequest,
  EvrMyReportDto,
  EvrSignPageDto,
  EvrTeamReportDto,
  EvrTeamReportFilter,
  SignEvrRequest,
  TeamCancelManyEvrRequest,
  TeamSignManyEvrRequest,
  EvrBulkResultDto,
  EvrHeadCandidateDto,
  EvrManualResultDto,
  EvrMemoStateDto,
  EvrReasonRequest,
  EvrReportDetailDto,
  EvrReportFilter,
  EvrReportNoteDto,
  EvrReportRowDto,
  EvrSigningPreviewDto,
  OverrideEvrRequest,
  EvrSigningPreviewRequest,
  SendEvrForSigningRequest,
  SendManyEvrForSigningRequest,
  AssignEvrEmployeeRosterRequest,
  EvrCapabilitiesDto,
  EvrCertificationDetailDto,
  EvrCertificationFilter,
  EvrCertificationRowDto,
  EvrDetectionRunDto,
  EvrEmployeeRosterDto,
  EvrEnrolmentResultDto,
  EvrRosterFilter,
  EvrRosterRowDto,
  EvrRosterTeamDto,
  EvrRuleSetDto,
  EvrTraineeDayDto,
  EvrTraineeDetailDto,
  EvrTraineeRemarkDto,
  EvrTrackerDto,
  EvrTrackerFilter,
  ExcludeEvrTraineeRequest,
  ExtendEvrTraineeRequest,
  RecomputeEvrCertificationRequest,
  RunEvrDetectionRequest,
  SaveEvrRosterTeamRequest,
  UpdateEvrEmployeeRosterRequest,
} from "@features/trainee-attendance/types";

const evr = "/api/evr";
const trainees = `${evr}/trainees`;
const reports = `${evr}/reports`;
const signing = `${evr}/signing`;
const team = `${evr}/team`;

/**
 * A run re-scores every trainee in the range in one request; the shared client's 30 s default would give up while the
 * server is still working (the run then finishes unseen). The dialog still handles a no-response as "still running".
 */
const DETECTION_TIMEOUT_MS = 300_000;

/** A bulk approve renders a memo per EVR and a bulk send mails each head; both run one item at a time on the server. */
const BULK_TIMEOUT_MS = 120_000;

/**
 * `EvrTraineesController` (`api/evr/trainees`). The factory covers `getById` (GET /{id}, the Trainee Detail, ruling
 * R21). Its `create` is NOT used: POST / answers `EvrEnrolmentResultDto`, not the detail, so `enrol` below types it.
 * `getAll`, `getDropDown`, `getTable`, `update` and `remove` are not endpoints (BR-EVR-008: no DELETE; a trainee
 * leaves the Tracker through `exclude`).
 */
const crud = createCrudApi<EvrTraineeDetailDto, never, never>("evr/trainees");

/**
 * `EvrRosterTeamsController` (`api/evr/roster-teams`, evr.roster, Task 4a): a plain resource. `getAll` is the Teams
 * tab, `create` / `update` the team form, `remove` Delete Team (soft: the team is no longer available; 409 while it has
 * members). `getDropDown` and `getTable` are not endpoints.
 */
const rosterTeams = createCrudApi<EvrRosterTeamDto, SaveEvrRosterTeamRequest, SaveEvrRosterTeamRequest>("evr/roster-teams");

/**
 * `EvrEmployeeRostersController` (`api/evr/employee-rosters`, evr.roster, Task 4a): `getAll` is the Employees tab (every
 * operations employee, unassigned ones included; the page filters it), `create` Assign to Team, `update` Edit
 * Assignment (team and lead only), `remove` Remove from Team (soft). `getDropDown` and `getTable` are not endpoints.
 */
const employeeRosters = createCrudApi<EvrEmployeeRosterDto, AssignEvrEmployeeRosterRequest, UpdateEvrEmployeeRosterRequest>(
  "evr/employee-rosters",
);

/**
 * Every Trainee Attendance endpoint the client calls. Typed functions next to the factory, one per route whose shape
 * the factory does not cover; Tasks 3b, 4a and 4b add theirs here (reports, signing, rosters, rule set create).
 */
export const evrApi = {
  ...crud,

  // ---- Tracker and Trainee Detail (EvrTraineesController) --------------------------------------------------------

  /** GET / (evr.view): the Tracker rows and level tiles. Status defaults to Active on the server. */
  getTracker: (params: EvrTrackerFilter) => request<EvrTrackerDto>({ url: trainees, method: "GET", params }),

  /** GET /permissions (evr.view): the caller's capability flags, for button state only. */
  getCapabilities: () => request<EvrCapabilitiesDto>({ url: `${trainees}/permissions`, method: "GET" }),

  /** GET /{id}/days (evr.view): the Day by day tab. */
  getDays: (enrolmentId: number) => request<EvrTraineeDayDto[]>({ url: `${trainees}/${enrolmentId}/days`, method: "GET" }),

  /** POST / (evr.enrol): manual enrolment, or reinstates an Excluded row with the same start date. 400 / 409. */
  enrol: (body: EnrolEvrTraineeRequest) => request<EvrEnrolmentResultDto>({ url: trainees, method: "POST", data: body }),

  /** PUT /{id}/exclude (evr.enrol): Remove from Tracker (Status Excluded, BR-EVR-008). 400 / 404 / 409. */
  exclude: (enrolmentId: number, body: ExcludeEvrTraineeRequest) =>
    requestVoid({ url: `${trainees}/${enrolmentId}/exclude`, method: "PUT", data: body }),

  /** PUT /{id}/extend (evr.enrol): extend training by 1 to 90 days. 400 / 404 / 409. */
  extend: (enrolmentId: number, body: ExtendEvrTraineeRequest) =>
    requestVoid({ url: `${trainees}/${enrolmentId}/extend`, method: "PUT", data: body }),

  /** POST /{id}/remarks (evr.note): a remark of at most 2,000 characters. 400 / 404 / 409. */
  addRemark: (enrolmentId: number, body: AddEvrRemarkRequest) =>
    request<EvrTraineeRemarkDto>({ url: `${trainees}/${enrolmentId}/remarks`, method: "POST", data: body }),

  // ---- Detection (EvrDetectionController, evr.detect) -----------------------------------------------------------

  /** POST /detection/run: always 200 with the run; the caller branches on `run.status` (ruling R26). 409 busy / no rule set. */
  runDetection: (body: RunEvrDetectionRequest) =>
    request<EvrDetectionRunDto>({ url: `${evr}/detection/run`, method: "POST", data: body, timeout: DETECTION_TIMEOUT_MS }),

  /** GET /detection/runs: the latest 50 runs, newest first. */
  getDetectionRuns: () => request<EvrDetectionRunDto[]>({ url: `${evr}/detection/runs`, method: "GET" }),

  // ---- Rule sets and certification (evr.view reads) --------------------------------------------------------------

  /** GET /rule-sets: every version, newest first, with its levels and campaign map. */
  getRuleSets: () => request<EvrRuleSetDto[]>({ url: `${evr}/rule-sets`, method: "GET" }),

  /** GET /rule-sets/active: the global set effective today; 404 when there is none. */
  getActiveRuleSet: () => request<EvrRuleSetDto>({ url: `${evr}/rule-sets/active`, method: "GET" }),

  /**
   * POST /rule-sets (evr.settings, reach All; Task 4b): the next version, never an edit. 400 with every rule error at
   * once under `RuleSet`, and the text bounds under `Levels[i].SanctionName` / `Levels[i].CertificationEffectText`; 409
   * when another version was created at the same time.
   */
  createRuleSet: (body: CreateEvrRuleSetRequest) =>
    request<EvrRuleSetDto>({ url: `${evr}/rule-sets`, method: "POST", data: body }),

  /** GET /certifications/{enrolmentId}: the frozen summary with its history; 404 before it is finalised. */
  getCertification: (enrolmentId: number) =>
    request<EvrCertificationDetailDto>({ url: `${evr}/certifications/${enrolmentId}`, method: "GET" }),

  /**
   * GET /certifications (evr.view, Task 4a): one row per trainee in scope, frozen once finalised (`isFinalised`), live
   * before. End type, level and score come from the server. The Excel export is deferred (ruling R24).
   */
  getCertifications: (params: EvrCertificationFilter) =>
    request<EvrCertificationRowDto[]>({ url: `${evr}/certifications`, method: "GET", params }),

  /**
   * POST /certifications/{enrolmentId}/recompute (evr.settings, reach All): re-evaluates a frozen summary with the
   * enrolment's own rule set; the reason is required (≤ 500). 404 "This trainee has no certification summary yet.".
   */
  recomputeCertification: (enrolmentId: number, body: RecomputeEvrCertificationRequest) =>
    request<EvrCertificationDetailDto>({ url: `${evr}/certifications/${enrolmentId}/recompute`, method: "POST", data: body }),

  // ---- Roster lookups (evr.roster: Admin, OM, BPM; ruling R27). Never called for DL/STL/TL. -----------------------

  /** GET /roster-teams/departments: active HRIS departments. */
  getRosterDepartments: () => request<DropDownDto[]>({ url: `${evr}/roster-teams/departments`, method: "GET" }),

  /** GET /roster-teams: active Team Roster teams, sorted by name, each with its department. */
  getRosterTeams: () => request<EvrRosterTeamDto[]>({ url: `${evr}/roster-teams`, method: "GET" }),

  /** GET /roster: active operations employees (the employees who may be enrolled), by department, team or search. */
  getRoster: (params: EvrRosterFilter) => request<EvrRosterRowDto[]>({ url: `${evr}/roster`, method: "GET", params }),

  // ---- Team Roster (evr.roster plus reach All: Admin, OM, BPM; rulings R27-R29, Task 4a) --------------------------
  // The writes answer 409 for a taken team name, a team that still has members, a deleted team, or an employee, lead
  // or department that is no longer active; the dialogs show that text.

  rosterTeams,
  employeeRosters,

  /** GET /employee-rosters/team-lead-candidates: active HRIS employees, for Team Lead and Default Team Lead. */
  getTeamLeadCandidates: () =>
    request<DropDownDto[]>({ url: `${evr}/employee-rosters/team-lead-candidates`, method: "GET" }),

  // ---- Violation Reports and the EVR detail (EvrReportsController, Task 3b) ---------------------------------------
  // The lifecycle moves answer a message-only envelope; `requestMessage` hands that message back, because a 200 can
  // carry a follow-up the user must read (a memo that did not render, an e-mail that did not go: ruling R30).

  /** GET /reports (evr.view): no `status` hides Cancelled, "All" shows every status (ruling R11). */
  getReports: (params: EvrReportFilter) => request<EvrReportRowDto[]>({ url: reports, method: "GET", params }),

  /** GET /reports/{id} (evr.view): the EVR with its signatures, signing requests, notes and history. 404 out of scope. */
  getReport: (reportId: number) => request<EvrReportDetailDto>({ url: `${reports}/${reportId}`, method: "GET" }),

  /** POST /reports (evr.edit): Raise EVR, a manual Draft Ready with a DRAFT- code. 400 / 404 / 409. */
  createManual: (body: CreateManualEvrRequest) => request<EvrManualResultDto>({ url: reports, method: "POST", data: body }),

  /**
   * PUT /reports/{id}/override (evr.edit): set the sanction / policy basis override of a Draft Ready EVR, or clear all
   * three when both overrides are empty. Resolves to the server message ("Override saved." / "Override cleared.").
   */
  override: (reportId: number, body: OverrideEvrRequest) =>
    requestMessage({ url: `${reports}/${reportId}/override`, method: "PUT", data: body }),

  /** POST /reports/{id}/notes (evr.note): a note of at most 2,000 characters, on any status. */
  addNote: (reportId: number, body: AddEvrNoteRequest) =>
    request<EvrReportNoteDto>({ url: `${reports}/${reportId}/notes`, method: "POST", data: body }),

  /** POST /reports/{id}/approve (evr.approve): the Approver signature; the message carries a memo warning, if any. */
  approve: (reportId: number, body: ApproveEvrRequest) =>
    requestMessage({ url: `${reports}/${reportId}/approve`, method: "POST", data: body }),

  /** POST /reports/approve-many (evr.approve): 1 to 10 ids; always 200 with each item's outcome. */
  approveMany: (body: ApproveManyEvrRequest) =>
    request<EvrBulkResultDto>({ url: `${reports}/approve-many`, method: "POST", data: body, timeout: BULK_TIMEOUT_MS }),

  /** POST /reports/{id}/issue (evr.approve): 409 until the memo is Generated. There is no bulk issue endpoint. */
  issue: (reportId: number) => requestMessage({ url: `${reports}/${reportId}/issue`, method: "POST" }),

  /** POST /reports/{id}/revert (evr.approve): Approved or Issued back to Draft Ready; the EVR- number is kept. */
  revert: (reportId: number, body: EvrReasonRequest) =>
    requestMessage({ url: `${reports}/${reportId}/revert`, method: "POST", data: body }),

  /** POST /reports/{id}/cancel (evr.approve): any status but Cancelled (BR-EVR-008: nothing is deleted). */
  cancel: (reportId: number, body: EvrReasonRequest) =>
    requestMessage({ url: `${reports}/${reportId}/cancel`, method: "POST", data: body }),

  /** POST /reports/{id}/mark-reviewed (evr.edit): a flagged Approved, Issued or Signed EVR. */
  markReviewed: (reportId: number, body: EvrReasonRequest) =>
    requestMessage({ url: `${reports}/${reportId}/mark-reviewed`, method: "POST", data: body }),

  /** GET /reports/{id}/memo (evr.view): the memo PDF, rendered on demand (ruling R6). 409 for a cancelled EVR. */
  downloadMemo: (reportId: number) => requestBlob({ url: `${reports}/${reportId}/memo`, method: "GET" }),

  /** POST /reports/{id}/memo/regenerate (evr.edit): renders again and records Generated or Failed. */
  regenerateMemo: (reportId: number) =>
    request<EvrMemoStateDto>({ url: `${reports}/${reportId}/memo/regenerate`, method: "POST" }),

  // ---- Signing requests (EvrReportsController, evr.edit) ----------------------------------------------------------

  /** POST /reports/{id}/signing/send: an Issued EVR to its head (the default unless one is chosen), with Cc. */
  sendForSigning: (reportId: number, body: SendEvrForSigningRequest) =>
    requestMessage({ url: `${reports}/${reportId}/signing/send`, method: "POST", data: body }),

  /** POST /reports/signing/send-many: 1 to 10 ids, each to its default head; always 200 with each item's outcome. */
  sendManyForSigning: (body: SendManyEvrForSigningRequest) =>
    request<EvrBulkResultDto>({ url: `${reports}/signing/send-many`, method: "POST", data: body, timeout: BULK_TIMEOUT_MS }),

  /** POST /reports/signing/preview: 1 to 50 ids; the default head and the blocker of each. */
  previewSigning: (body: EvrSigningPreviewRequest) =>
    request<EvrSigningPreviewDto[]>({ url: `${reports}/signing/preview`, method: "POST", data: body }),

  /** GET /reports/{id}/signing/head-candidates?search=: at most 20 employees who could sign as head. */
  getHeadCandidates: (reportId: number, search: string) =>
    request<EvrHeadCandidateDto[]>({
      url: `${reports}/${reportId}/signing/head-candidates`, method: "GET", params: { search: search || undefined },
    }),

  /** POST /reports/{id}/signing/resend: e-mails the head until they sign, then the trainee. */
  resendSigning: (reportId: number) => requestMessage({ url: `${reports}/${reportId}/signing/resend`, method: "POST" }),

  /** POST /reports/{id}/signing/void: ends the Active request and removes the signatures it gathered. */
  voidSigning: (reportId: number, body: EvrReasonRequest) =>
    requestMessage({ url: `${reports}/${reportId}/signing/void`, method: "POST", data: body }),

  // ---- My EVRs and the EVR sign page (EvrSigningController, evr.acknowledge; Task 4b) ------------------------------
  // The sign page serves both signers: the head named on the request first, then the trainee (BR-EVR-004). The server
  // answers 404 when the EVR is out of reach or not Issued / Signed, and 403 when the caller is not its signer.

  /** GET /signing/my: the caller's own Issued and Signed EVRs (ruling R13 (bt)), newest issued first. */
  getMyEvrs: () => request<EvrMyReportDto[]>({ url: `${signing}/my`, method: "GET" }),

  /** GET /signing/to-sign?includeSigned=: EVRs waiting on the caller (as head, or as trainee after the head). */
  getEvrsToSign: (includeSigned: boolean) =>
    request<EvrMyReportDto[]>({ url: `${signing}/to-sign`, method: "GET", params: { includeSigned } }),

  /** GET /signing/{id}: the sign page, with the caller's role, `canSign` and the waiting message. */
  getSignPage: (reportId: number) => request<EvrSignPageDto>({ url: `${signing}/${reportId}`, method: "GET" }),

  /** GET /signing/{id}/memo: the memo PDF for a signer, rendered on demand with the signatures so far (ruling R6). */
  downloadSignMemo: (reportId: number) => requestBlob({ url: `${signing}/${reportId}/memo`, method: "GET" }),

  /** POST /signing/{id}/sign-head: the head named on the Active request signs; 409 once signed (a race included). */
  signAsHead: (reportId: number, signature: string) =>
    requestMessage({ url: `${signing}/${reportId}/sign-head`, method: "POST", data: { signature } satisfies SignEvrRequest }),

  /** POST /signing/{id}/sign-trainee: the trainee acknowledges after the head, with an optional explanation (≤ 2,000). */
  signAsTrainee: (reportId: number, body: SignEvrRequest) =>
    requestMessage({ url: `${signing}/${reportId}/sign-trainee`, method: "POST", data: body }),

  // ---- Team Violation Reports (EvrTeamController, evr.team; Task 4b) -----------------------------------------------

  /** GET /team/reports: the team's EVRs, each with `canSign` / `canCancel`. No `status` hides Cancelled (ruling R11). */
  getTeamReports: (params: EvrTeamReportFilter) =>
    request<EvrTeamReportDto[]>({ url: `${team}/reports`, method: "GET", params }),

  /** GET /team/{id}/memo: the memo PDF of a team EVR (404 out of reach, 409 for a cancelled EVR). */
  downloadTeamMemo: (reportId: number) => requestBlob({ url: `${team}/${reportId}/memo`, method: "GET" }),

  /** POST /team/sign-many: 1 to 10 ids, signed as immediate head; always 200 with each item's outcome. */
  teamSignMany: (body: TeamSignManyEvrRequest) =>
    request<EvrBulkResultDto>({ url: `${team}/sign-many`, method: "POST", data: body, timeout: BULK_TIMEOUT_MS }),

  /** POST /team/cancel-many: 1 to 10 Issued ids with one reason; always 200 with each item's outcome. */
  teamCancelMany: (body: TeamCancelManyEvrRequest) =>
    request<EvrBulkResultDto>({ url: `${team}/cancel-many`, method: "POST", data: body, timeout: BULK_TIMEOUT_MS }),
};
