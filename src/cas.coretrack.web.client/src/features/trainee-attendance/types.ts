/**
 * Mirrors the Trainee Attendance (EVR) DTOs in `CAS.CoreTrack.Application/Features/Evr/EvrDtos.cs` and
 * `EvrRosterDtos.cs` field for field (JSON is camelCase). The server omits null properties, so every `string?` /
 * `int?` there is optional here.
 *
 * Wire format: `DateOnly` is `yyyy-MM-dd`; `DateTime` is Manila wall-clock time without an offset (ADR 0009). Status
 * strings are typed as unions widened with `(string & {})`, so a value from a newer server still renders.
 */

// ---- Tracker and Trainee Detail --------------------------------------------------------------------------------

/** The Tracker's status filter (`EvrTrackerStatus`). Excluded is shown as "Removed". */
export type EvrTrackerStatus = "Active" | "Finalising" | "Completed" | "Excluded" | "All";

/** The Day column's training stages (`EvrDayStage`). */
export type EvrDayStage = "1-30" | "31-60" | "61-90" | "91+";

/** `EvrTrackerFilter`, sent as the query string of GET api/evr/trainees. */
export interface EvrTrackerFilter {
  startFrom?: string;
  startTo?: string;
  status?: EvrTrackerStatus;
  stage?: EvrDayStage;
  departmentId?: number;
  teamId?: number;
}

/** `EvrTraineeRowDto`: one enrolment as the Tracker shows it. */
export interface EvrTraineeRowDto {
  enrolmentId: number;
  employeeId: number;
  eid?: string | null;
  employeeName: string;
  departmentId?: number | null;
  departmentName?: string | null;
  /** The trainee's current Team Roster team (Business Unit), absent when not rostered. */
  teamId?: number | null;
  teamName?: string | null;
  dateHired: string;
  windowStart: string;
  windowEnd: string;
  periodEndDate?: string | null;
  endReason?: string | null;
  /** Day of the window today (0 before it starts, capped at the window's length). */
  dayNumber: number;
  windowDays: number;
  enrolmentStatus: "Active" | "Completed" | "Excluded" | (string & {});
  /** Active, Finalising (derived, never stored), Completed or Excluded. */
  trackerStatus: Exclude<EvrTrackerStatus, "All"> | (string & {});
  source: "Auto" | "Manual" | (string & {});
  hasBeenEvaluated: boolean;
  absenceCount: number;
  lateCount: number;
  lateMinutesTotal: number;
  currentLevel: number;
  scorePercent?: number | null;
  scorePoints?: number | null;
  evaluatedThroughDate?: string | null;
  latestEventLevel?: number | null;
  latestEventStatus?: string | null;
  /** The highest-level EVR that is not Cancelled. */
  latestEvrId?: number | null;
  latestEvrReference?: string | null;
  latestEvrLevel?: number | null;
  latestEvrStatus?: string | null;
}

/** `EvrLevelTileDto`: how many listed trainees are at `level` now (0 = no level reached). */
export interface EvrLevelTileDto {
  level: number;
  count: number;
}

/** `EvrTrackerDto`. */
export interface EvrTrackerDto {
  rows: EvrTraineeRowDto[];
  levelTiles: EvrLevelTileDto[];
}

/** `EvrCapabilitiesDto`: GET api/evr/trainees/permissions, for button state only (the server checks every call). */
export interface EvrCapabilitiesDto {
  canView: boolean;
  canEnrol: boolean;
  canDetect: boolean;
  canEdit: boolean;
  canApprove: boolean;
  canNote: boolean;
  canTeam: boolean;
  canRoster: boolean;
  canSettings: boolean;
  canAcknowledge: boolean;
}

/** `EvrRuleLevelDto`. */
export interface EvrRuleLevelDto {
  level: number;
  minAbsences?: number | null;
  minLateCount?: number | null;
  minLateMinutesExclusive?: number | null;
  scorePercent?: number | null;
  sanctionName: string;
  certificationEffectText?: string | null;
}

/** Level event statuses (`EvrLevelEventStatus`). */
export type EvrLevelEventStatus = "Pending" | "Consumed" | "NeedsReview" | "Withdrawn";

/** `EvrLevelEventDto`. */
export interface EvrLevelEventDto {
  levelEventId: number;
  level: number;
  previousLevel: number;
  skippedLevels?: string | null;
  triggerCounters: string;
  absenceCount: number;
  lateCount: number;
  lateMinutesTotal: number;
  status: EvrLevelEventStatus | (string & {});
  createdAt: string;
  alertSentAt?: string | null;
}

/** EVR states (ruling R1). */
export type EvrReportStatus = "Draft Ready" | "Approved" | "Issued" | "Signed" | "Cancelled";

/** `EvrSigningState`: absent when the EVR has no signing workflow yet. */
export type EvrSigningState = "Not sent" | "Awaiting head" | "Awaiting trainee" | "Signed";

/** `EvrTraineeReportDto`: an EVR of the trainee (Trainee Detail's Violation reports tab). */
export interface EvrTraineeReportDto {
  reportId: number;
  referenceCode: string;
  level: number;
  /** The override when set, else the rule level's sanction. */
  effectiveSanction: string;
  status: EvrReportStatus | (string & {});
  memoStatus: "None" | "Generated" | "Failed" | (string & {});
  needsReview: boolean;
  isManual: boolean;
  cancelReason?: string | null;
  signingState?: EvrSigningState | (string & {}) | null;
  createdAt: string;
}

/** `EvrTraineeRemarkDto`. */
export interface EvrTraineeRemarkDto {
  traineeRemarkId: number;
  remark: string;
  createdBy: number;
  createdByName?: string | null;
  createdAt: string;
}

/** `EvrTraineeExtensionDto`: one training extension, from its history row. */
export interface EvrTraineeExtensionDto {
  days: number;
  reason?: string | null;
  previousEnd?: string | null;
  newEnd?: string | null;
  performedBy?: number | null;
  performedByName?: string | null;
  performedAt: string;
}

/** `EvrTraineeDetailDto`: GET api/evr/trainees/{enrolmentId}. */
export interface EvrTraineeDetailDto {
  trainee: EvrTraineeRowDto;
  /** The day the period will be finalised, when the Tracker status is Finalising. */
  finaliseOn?: string | null;
  ruleSetId: number;
  ruleSetVersion: number;
  levels: EvrRuleLevelDto[];
  nextAbsenceBound?: number | null;
  nextLateCountBound?: number | null;
  nextLateMinutesBound?: number | null;
  events: EvrLevelEventDto[];
  reports: EvrTraineeReportDto[];
  remarks: EvrTraineeRemarkDto[];
  extensions: EvrTraineeExtensionDto[];
  /** The frozen certification summary, once the enrolment is Completed. */
  certification?: EvrCertificationRowDto | null;
}

/** Day classifications (`DayClassification`). */
export type EvrDayClassification = "NoShift" | "Excused" | "Compliant" | "NotCounted" | "Absence" | "Late" | "OnTime";

/** `EvrTraineeDayDto`: one shift date on the Day by day tab. */
export interface EvrTraineeDayDto {
  shiftDate: string;
  mnlShiftDate?: string | null;
  scheduledStart?: string | null;
  effectiveStart?: string | null;
  actualClockIn?: string | null;
  minutesLate?: number | null;
  classification: EvrDayClassification | (string & {});
  scheduleTagId?: number | null;
  scheduleTagName?: string | null;
  /** On or before the cutoff (today minus the settlement days, at most the period end). */
  isSettled: boolean;
  /** Settled and an Absence or Late day. */
  counted: boolean;
}

/** `EnrolEvrTraineeRequest`: Add trainee. `startDate` defaults to the date hired on the server. */
export interface EnrolEvrTraineeRequest {
  employeeId: number;
  startDate?: string | null;
  reason: string;
}

/** `EvrEnrolmentResultDto`. */
export interface EvrEnrolmentResultDto {
  enrolmentId: number;
  reinstated: boolean;
}

/** `ExcludeEvrTraineeRequest`: Remove from Tracker. */
export interface ExcludeEvrTraineeRequest {
  reason: string;
}

/** `ExtendEvrTraineeRequest`: 1 to 90 days. */
export interface ExtendEvrTraineeRequest {
  days: number;
  reason: string;
}

/** `AddEvrRemarkRequest`. */
export interface AddEvrRemarkRequest {
  remark: string;
}

// ---- Detection -------------------------------------------------------------------------------------------------

/** `RunEvrDetectionRequest`: department is HRIS, team is a Team Roster team; both optional. */
export interface RunEvrDetectionRequest {
  rangeStart: string;
  rangeEnd: string;
  departmentId?: number | null;
  teamId?: number | null;
}

/** `EvrDetectionRunStatus` (ruling R26: a Failed run is still a 200 with the run). */
export type EvrDetectionRunStatus = "Running" | "Completed" | "CompletedWithErrors" | "Failed";

/** `EvrDetectionRunDto`. */
export interface EvrDetectionRunDto {
  detectionRunId: number;
  triggerType: string;
  rangeStart: string;
  rangeEnd: string;
  departmentId?: number | null;
  teamId?: number | null;
  status: EvrDetectionRunStatus | (string & {});
  startedBy?: number | null;
  startedAt: string;
  finishedAt?: string | null;
  traineesProcessed: number;
  traineesFinalised: number;
  eventsCreated: number;
  eventsFlagged: number;
  eventsWithdrawn: number;
  draftsCreated: number;
  draftsUpdated: number;
  /** Drafts cancelled by detection as the system actor (ruling R11). */
  draftsRemoved: number;
  draftsSuperseded: number;
  errors: string[];
}

// ---- Rule sets -------------------------------------------------------------------------------------------------

/** `EvrRuleSetDto`. `draftOnSameLevelOccurrence` is stored but never shown (ruling R13 (bp)). */
export interface EvrRuleSetDto {
  ruleSetId: number;
  version: number;
  effectiveDate: string;
  graceMinutes: number;
  settlementDays: number;
  scoreWeightPercent: number;
  draftOnSameLevelOccurrence: boolean;
  isActive: boolean;
  createdAt: string;
  /** The campaigns mapped to this set; empty = a global set. */
  departmentIds: number[];
  levels: EvrRuleLevelDto[];
}

// ---- Certification ---------------------------------------------------------------------------------------------

/** `EvrEndType`. */
export type EvrEndType = "Completed" | "Ended early" | "In training" | "Finalising";

/** `EvrCertificationRowDto`: a frozen summary (`isFinalised`) or a live row. */
export interface EvrCertificationRowDto {
  /** The summary id; 0 for a live row. */
  certificationSummaryId: number;
  enrolmentId: number;
  employeeId: number;
  eid?: string | null;
  traineeName: string;
  departmentId?: number | null;
  departmentName?: string | null;
  teamId?: number | null;
  teamName?: string | null;
  position?: string | null;
  dateHired?: string | null;
  windowStart: string;
  windowEnd: string;
  periodEnd: string;
  dayNumber: number;
  windowDays: number;
  endType: EvrEndType | (string & {});
  endReason?: string | null;
  ruleSetVersion: number;
  finalLevel: number;
  sanctionName?: string | null;
  scorePercent?: number | null;
  scorePoints?: number | null;
  absenceCount: number;
  lateCount: number;
  lateMinutesTotal: number;
  triggerCounters?: string | null;
  isFinalised: boolean;
  hasBeenEvaluated: boolean;
  evaluatedThrough?: string | null;
  finalisedAt?: string | null;
  recomputeCount: number;
  lastRecomputedAt?: string | null;
  lastRecomputeReason?: string | null;
  evrsIssued: number;
  evrsSigned: number;
  evrsOpen: number;
  evrsCancelled: number;
  highestLevelIssued?: number | null;
}

/** `EvrHistoryDto`; `detail` is JSON. */
export interface EvrHistoryDto {
  action: string;
  detail?: string | null;
  performedBy?: number | null;
  performedAt: string;
}

/** `EvrCertificationDetailDto`: GET api/evr/certifications/{enrolmentId}. */
export interface EvrCertificationDetailDto extends EvrCertificationRowDto {
  history: EvrHistoryDto[];
}

/**
 * `EvrCertificationFilter`, the query string of GET api/evr/certifications. `teamId` is a Team Roster team; the
 * period-end range applies to every row the server returns (live rows included).
 */
export interface EvrCertificationFilter {
  departmentId?: number;
  teamId?: number;
  periodEndFrom?: string;
  periodEndTo?: string;
  hiredFrom?: string;
  hiredTo?: string;
  /** Completed, Ended early, In training or Finalising. */
  endType?: EvrEndType;
  finalLevel?: number;
  stage?: EvrDayStage;
  search?: string;
}

/** `RecomputeEvrCertificationRequest`: POST api/evr/certifications/{enrolmentId}/recompute; reason required, ≤ 500. */
export interface RecomputeEvrCertificationRequest {
  reason: string;
}

// ---- Roster (evr.roster: Admin, OM, BPM only, ruling R27) -------------------------------------------------------

/** `EvrRosterFilter`, the query string of GET api/evr/roster. */
export interface EvrRosterFilter {
  departmentId?: number;
  teamId?: number;
  search?: string;
}

/** `EvrRosterRowDto`: one active operations employee. */
export interface EvrRosterRowDto {
  employeeId: number;
  eid?: string | null;
  /** "First Last". */
  name: string;
  /** "Last, First". */
  sortName: string;
  position?: string | null;
  departmentId?: number | null;
  departmentName?: string | null;
  teamId?: number | null;
  teamName?: string | null;
  dateHired: string;
  regularizationDate?: string | null;
}

/** `EvrRosterTeamDto`: an active Team Roster team. */
export interface EvrRosterTeamDto {
  teamId: number;
  teamName: string;
  departmentId?: number | null;
  departmentName?: string | null;
  defaultTeamLeadId?: number | null;
  defaultTeamLeadName?: string | null;
  memberCount: number;
}

/** `SaveEvrRosterTeamRequest`: POST / PUT api/evr/roster-teams. The server trims the name. */
export interface SaveEvrRosterTeamRequest {
  teamName: string;
  departmentId: number | null;
  defaultTeamLeadId: number | null;
}

/** `EvrEmployeeRosterDto`: one employee on the Team Roster's Employees tab, assigned or not. */
export interface EvrEmployeeRosterDto {
  /** The active assignment; absent when the employee is unassigned. The id of PUT / DELETE. */
  employeeRosterId?: number | null;
  employeeId: number;
  employeeName: string;
  position?: string | null;
  departmentId?: number | null;
  departmentName?: string | null;
  /** False when HRIS has the employee inactive (a leaver) but the assignment is still active. */
  isActiveEmployee: boolean;
  teamId?: number | null;
  teamName?: string | null;
  /** The assignment's own team lead; absent when the team's default lead applies. */
  teamLeadId?: number | null;
  teamLeadName?: string | null;
  /** Who reaches the employee: the own lead, else the team's default lead. */
  effectiveTeamLeadId?: number | null;
  effectiveTeamLeadName?: string | null;
}

/** `AssignEvrEmployeeRosterRequest`: POST api/evr/employee-rosters (Assign to Team). */
export interface AssignEvrEmployeeRosterRequest {
  employeeId: number;
  teamId: number;
  /** Null: the team's default lead is the effective lead. */
  teamLeadId: number | null;
}

/** `UpdateEvrEmployeeRosterRequest`: PUT api/evr/employee-rosters/{id}. The employee is fixed; only team and lead change. */
export interface UpdateEvrEmployeeRosterRequest {
  teamId: number;
  teamLeadId: number | null;
}

// ---- Violation Reports, the EVR detail and signing requests (Task 3b; EvrReportDtos.cs) ---------------------------

/** The memo's state (`EvrMemoStatus`): Issue needs Generated. */
export type EvrMemoStatus = "None" | "Generated" | "Failed";

/**
 * The list's `status` query value (ruling R11): absent = every status but Cancelled, "All" = every status, any state
 * = that state only (so "Cancelled" lists only cancelled EVRs).
 */
export type EvrReportStatusFilter = EvrReportStatus | "All";

/** `EvrReportFilter`, the query string of GET api/evr/reports. Department and team are filtered on the rows (R27). */
export interface EvrReportFilter {
  status?: EvrReportStatusFilter;
  level?: number;
  /** Created date range, inclusive (`yyyy-MM-dd`). */
  from?: string;
  to?: string;
  needsReview?: boolean;
  signingState?: EvrSigningState;
}

/** `EvrReportRowDto`: one EVR on Violation Reports. Department and team are frozen on the EVR at creation. */
export interface EvrReportRowDto {
  reportId: number;
  referenceCode: string;
  enrolmentId: number;
  employeeId: number;
  eid?: string | null;
  employeeName: string;
  departmentName?: string | null;
  teamName?: string | null;
  level: number;
  sanctionName: string;
  sanctionOverride?: string | null;
  /** The override when set, else the rule level's sanction. */
  effectiveSanction: string;
  policyBasis: string;
  policyBasisOverride?: string | null;
  overrideReason?: string | null;
  /** "Absence, LateCount" as stored, or "Manual". */
  triggerCounters: string;
  /** `yyyy-MM-dd`, ascending. */
  occurrenceDates: string[];
  status: EvrReportStatus | (string & {});
  needsReview: boolean;
  isManual: boolean;
  memoStatus: EvrMemoStatus | (string & {});
  createdAt: string;
  issuedDate?: string | null;
  /** Absent when signing does not apply (Draft Ready, Approved, Cancelled before both signatures). */
  signingState?: EvrSigningState | (string & {}) | null;
  /** The head named on the Active signing request. */
  headName?: string | null;
}

/** `EvrReportSignatureDto` (no image on the OPS detail). */
export interface EvrReportSignatureDto {
  role: "Approver" | "Head" | "Trainee" | (string & {});
  signerName: string;
  signedAt: string;
}

/** `EvrSigningRequestDto`. */
export interface EvrSigningRequestDto {
  signingRequestId: number;
  headEmployeeId: number;
  headName: string;
  headEmail: string;
  ccEmails: string[];
  status: "Active" | "Completed" | "Voided" | (string & {});
  sentBy: number;
  sentByName?: string | null;
  sentAt: string;
  lastSentAt: string;
  completedAt?: string | null;
  voidedBy?: number | null;
  voidedByName?: string | null;
  voidedAt?: string | null;
  voidReason?: string | null;
}

/** `EvrReportNoteDto`. */
export interface EvrReportNoteDto {
  reportNoteId: number;
  note: string;
  createdBy: number;
  createdByName?: string | null;
  createdAt: string;
}

/** `EvrReportDetailDto`: GET api/evr/reports/{id}. */
export interface EvrReportDetailDto extends EvrReportRowDto {
  employeePosition?: string | null;
  previousLevel: number;
  skippedLevels?: string | null;
  supersededLevels?: string | null;
  absenceCount: number;
  lateCount: number;
  lateMinutesTotal: number;
  scorePercent?: number | null;
  scorePoints?: number | null;
  manualJustification?: string | null;
  memoError?: string | null;
  approvedBy?: number | null;
  approvedAt?: string | null;
  cancelledBy?: number | null;
  cancelledAt?: string | null;
  cancelReason?: string | null;
  reviewedAt?: string | null;
  traineeExplanation?: string | null;
  signatures: EvrReportSignatureDto[];
  signingRequests: EvrSigningRequestDto[];
  notes: EvrReportNoteDto[];
  /** Newest first; `detail` is JSON. */
  history: EvrHistoryDto[];
}

/** `CreateManualEvrRequest`: Raise EVR. */
export interface CreateManualEvrRequest {
  enrolmentId: number;
  level: number;
  sanctionOverride?: string | null;
  justification: string;
}

/** `EvrManualResultDto`. */
export interface EvrManualResultDto {
  reportId: number;
  referenceCode: string;
}

/** `AddEvrNoteRequest`. */
export interface AddEvrNoteRequest {
  note: string;
}

/** `OverrideEvrRequest`: both overrides empty clears all three; otherwise the reason is required. */
export interface OverrideEvrRequest {
  sanctionOverride?: string | null;
  policyBasisOverride?: string | null;
  reason?: string | null;
}

/** `ApproveEvrRequest`: the Approver signature, a PNG data URL. */
export interface ApproveEvrRequest {
  signature: string;
}

/** `ApproveManyEvrRequest`: 1 to 10 ids, one signature. */
export interface ApproveManyEvrRequest {
  ids: number[];
  signature: string;
}

/** `EvrReasonRequest`: revert, cancel, void and mark reviewed (required, at most 500). */
export interface EvrReasonRequest {
  reason: string;
}

/** `EvrMemoStateDto`: after Regenerate. */
export interface EvrMemoStateDto {
  memoStatus: EvrMemoStatus | (string & {});
  memoError?: string | null;
}

/** `EvrBulkItemDto`. */
export interface EvrBulkItemDto {
  reportId: number;
  message: string;
}

/** `EvrBulkResultDto`: always a 200; one item's failure never undoes another. Warnings are items done with a follow-up. */
export interface EvrBulkResultDto {
  doneCount: number;
  failedCount: number;
  failures: EvrBulkItemDto[];
  warnings: EvrBulkItemDto[];
}

/** `SendEvrForSigningRequest`: no head = the trainee's default head. */
export interface SendEvrForSigningRequest {
  headEmployeeId?: number | null;
  ccEmails?: string[];
}

/** `SendManyEvrForSigningRequest`: 1 to 10 ids, each to its default head. */
export interface SendManyEvrForSigningRequest {
  ids: number[];
  ccEmails?: string[];
}

/** `EvrSigningPreviewRequest`: 1 to 50 ids. */
export interface EvrSigningPreviewRequest {
  ids: number[];
}

/** `EvrSigningPreviewDto`: the default head of one EVR and why it cannot be sent (`blocker`), if so. */
export interface EvrSigningPreviewDto {
  reportId: number;
  referenceCode: string;
  traineeName?: string | null;
  headEmployeeId?: number | null;
  headName?: string | null;
  headEmail?: string | null;
  blocker?: string | null;
}

/** `EvrHeadCandidateDto`: an employee who could sign as head (at most 20 per search). */
export interface EvrHeadCandidateDto {
  employeeId: number;
  name: string;
  eid?: string | null;
  departmentName?: string | null;
  position?: string | null;
  email?: string | null;
  hasLogin: boolean;
  isHrisHead: boolean;
  isTeamLead: boolean;
  /**
   * Ruling R37: a send accepts this person as head - the trainee's default head, or someone whose CoreTrack access
   * covers the trainee. Anyone else is refused with 409.
   */
  canBeHead: boolean;
}

// ---- My EVRs, the EVR sign page and Team Violation Reports (Task 4b; EvrReportDtos.cs) -----------------------------

/** `EvrMyReportDto`: one row of My EVRs (GET api/evr/signing/my) or EVRs to sign (GET api/evr/signing/to-sign). */
export interface EvrMyReportDto {
  reportId: number;
  referenceCode: string;
  traineeName: string;
  eid?: string | null;
  departmentName?: string | null;
  level: number;
  /** The override when set, else the rule level's sanction. */
  sanction: string;
  issuedDate?: string | null;
  /** Issued or Signed only (ruling R13 (bt)). */
  status: EvrReportStatus | (string & {});
  signingState?: EvrSigningState | (string & {}) | null;
  memoAvailable: boolean;
  headSignedAt?: string | null;
  traineeSignedAt?: string | null;
}

/** `EvrSignPageSignatureDto`: the head's or the trainee's signature, with its image. */
export interface EvrSignPageSignatureDto {
  role: "Head" | "Trainee" | (string & {});
  signerName: string;
  signedAt: string;
  /** The PNG data URL. */
  signature: string;
}

/** How the caller relates to an EVR on the sign page. */
export type EvrSignerRole = "Head" | "Trainee";

/**
 * `EvrSignPageDto`: GET api/evr/signing/{id}, for the head named on the request or the EVR's trainee. 404 when the EVR
 * is out of reach or not Issued / Signed; 403 when the caller can see it but is not a signer.
 */
export interface EvrSignPageDto {
  reportId: number;
  referenceCode: string;
  traineeName: string;
  eid?: string | null;
  position?: string | null;
  departmentName?: string | null;
  teamName?: string | null;
  level: number;
  sanction: string;
  policyBasis: string;
  /** `yyyy-MM-dd`, ascending. */
  occurrenceDates: string[];
  absenceCount: number;
  lateCount: number;
  lateMinutesTotal: number;
  issuedDate?: string | null;
  status: EvrReportStatus | (string & {});
  signingState?: EvrSigningState | (string & {}) | null;
  headName?: string | null;
  myRole: EvrSignerRole | (string & {});
  canSign: boolean;
  /** Why the caller cannot sign now (the server's 409 / 403 text), shown as is. */
  waitingMessage?: string | null;
  traineeExplanation?: string | null;
  memoAvailable: boolean;
  /** Head and Trainee only, oldest first. */
  signatures: EvrSignPageSignatureDto[];
}

/** `SignEvrRequest`: the explanation (at most 2,000 characters) is the trainee's only. */
export interface SignEvrRequest {
  signature: string;
  explanation?: string | null;
}

/** `EvrTeamReportDto`: one EVR on Team Violation Reports (GET api/evr/team/reports). */
export interface EvrTeamReportDto {
  reportId: number;
  referenceCode: string;
  employeeId: number;
  eid?: string | null;
  traineeName: string;
  /** The trainee's current Team Roster team and its effective lead. */
  teamName?: string | null;
  teamLeadName?: string | null;
  level: number;
  sanctionName: string;
  sanctionOverride?: string | null;
  effectiveSanction: string;
  status: EvrReportStatus | (string & {});
  signingState?: EvrSigningState | (string & {}) | null;
  /** The head named on the Active request. */
  headName?: string | null;
  createdAt: string;
  issuedDate?: string | null;
  memoAvailable: boolean;
  /** The caller is the head named on the Active request and has not signed yet. */
  canSign: boolean;
  /** The EVR is Issued and not the caller's own (a team lead cancels Issued EVRs only). */
  canCancel: boolean;
}

/** The query string of GET api/evr/team/reports: no `status` hides Cancelled, "All" shows every status (ruling R11). */
export interface EvrTeamReportFilter {
  status?: EvrReportStatusFilter;
}

/** `TeamSignManyEvrRequest`: 1 to 10 ids, one head signature. */
export interface TeamSignManyEvrRequest {
  ids: number[];
  signature: string;
}

/** `TeamCancelManyEvrRequest`: 1 to 10 ids, a reason of at most 500 characters. */
export interface TeamCancelManyEvrRequest {
  ids: number[];
  reason: string;
}

// ---- Rule Settings (Task 4b; EvrDtos.cs) ---------------------------------------------------------------------------

/** `EvrRuleLevelRequest`: a null bound switches that counter off at this level. */
export interface EvrRuleLevelRequest {
  level: number;
  minAbsences: number | null;
  minLateCount: number | null;
  minLateMinutesExclusive: number | null;
  scorePercent: number | null;
  sanctionName: string;
  certificationEffectText: string | null;
}

/**
 * `CreateEvrRuleSetRequest`: POST api/evr/rule-sets (evr.settings, reach All), validated by `EvrRuleSetValidator` (every
 * error at once, 400 under `RuleSet`) and `CreateEvrRuleSetRequestValidator` (`Levels[i].SanctionName`, ...).
 * `draftOnSameLevelOccurrence` is never shown (ruling R13 (bp)): the new version carries the base version's value.
 */
export interface CreateEvrRuleSetRequest {
  effectiveDate: string;
  graceMinutes: number;
  settlementDays: number;
  scoreWeightPercent: number;
  draftOnSameLevelOccurrence: boolean;
  levels: EvrRuleLevelRequest[];
}
