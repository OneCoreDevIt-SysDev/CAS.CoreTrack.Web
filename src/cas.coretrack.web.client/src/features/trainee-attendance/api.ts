import { createCrudApi } from "@shared/api/crudFactory";
import { request, requestVoid } from "@shared/api/httpClient";
import type { DropDownDto } from "@shared/types/api.types";
import type {
  AddEvrRemarkRequest,
  EnrolEvrTraineeRequest,
  EvrCapabilitiesDto,
  EvrCertificationDetailDto,
  EvrDetectionRunDto,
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
  RunEvrDetectionRequest,
} from "@features/trainee-attendance/types";

const evr = "/api/evr";
const trainees = `${evr}/trainees`;

/**
 * A run re-scores every trainee in the range in one request; the shared client's 30 s default would give up while the
 * server is still working (the run then finishes unseen). The dialog still handles a no-response as "still running".
 */
const DETECTION_TIMEOUT_MS = 300_000;

/**
 * `EvrTraineesController` (`api/evr/trainees`). The factory covers `getById` (GET /{id}, the Trainee Detail, ruling
 * R21). Its `create` is NOT used: POST / answers `EvrEnrolmentResultDto`, not the detail, so `enrol` below types it.
 * `getAll`, `getDropDown`, `getTable`, `update` and `remove` are not endpoints (BR-EVR-008: no DELETE; a trainee
 * leaves the Tracker through `exclude`).
 */
const crud = createCrudApi<EvrTraineeDetailDto, never, never>("evr/trainees");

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

  /** GET /certifications/{enrolmentId}: the frozen summary with its history; 404 before it is finalised. */
  getCertification: (enrolmentId: number) =>
    request<EvrCertificationDetailDto>({ url: `${evr}/certifications/${enrolmentId}`, method: "GET" }),

  // ---- Roster lookups (evr.roster: Admin, OM, BPM; ruling R27). Never called for DL/STL/TL. -----------------------

  /** GET /roster-teams/departments: active HRIS departments. */
  getRosterDepartments: () => request<DropDownDto[]>({ url: `${evr}/roster-teams/departments`, method: "GET" }),

  /** GET /roster-teams: active Team Roster teams, sorted by name, each with its department. */
  getRosterTeams: () => request<EvrRosterTeamDto[]>({ url: `${evr}/roster-teams`, method: "GET" }),

  /** GET /roster: active operations employees (the employees who may be enrolled), by department, team or search. */
  getRoster: (params: EvrRosterFilter) => request<EvrRosterRowDto[]>({ url: `${evr}/roster`, method: "GET", params }),
};
