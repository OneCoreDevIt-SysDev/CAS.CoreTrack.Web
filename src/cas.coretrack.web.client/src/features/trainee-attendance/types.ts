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
