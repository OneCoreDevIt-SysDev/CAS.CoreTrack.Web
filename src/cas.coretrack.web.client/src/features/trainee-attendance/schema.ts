import * as yup from "yup";

/**
 * Immediate feedback that mirrors `EvrValidators.cs` (same rules, the server's wording); the server checks everything
 * again. Its 400s come back keyed by the request property (`Reason`, `Days`, `Remark`, `EmployeeId`, `RangeEnd`), so
 * `applyServerErrors` lands them on these fields.
 */

export const EVR_LIMITS = {
  /** evr.Enrolments.Reason NVARCHAR(1000): Add trainee and Remove from Tracker. */
  enrolReason: 1000,
  /** Extension and recompute reasons. */
  reason: 500,
  /** evr.TraineeRemarks.Remark NVARCHAR(2000). */
  remark: 2000,
  /** `EvrExtensionRules.MaxDays`. */
  extendDays: 90,
} as const;

export const EVR_MESSAGES = {
  reasonRequired: "A reason is required.",
  reasonTooLong: (max: number) => `The reason is limited to ${max} characters.`,
  remarkEmpty: "The remark is empty.",
  remarkTooLong: `Remarks are limited to ${EVR_LIMITS.remark} characters.`,
  employeeRequired: "Employee is required.",
  departmentRequired: "Choose the employee's department.",
  extendDays: `Extend by 1 to ${EVR_LIMITS.extendDays} days.`,
  rangeOrder: "The start date must be on or before the end date.",
  dateRequired: "Choose a date.",
} as const;

/** A required reason of at most `max` characters (Remove from Tracker: 1,000; 3b's reason dialogs pass theirs). */
export const reasonSchema = (max: number) =>
  yup.object({
    reason: yup.string().trim().required(EVR_MESSAGES.reasonRequired).max(max, EVR_MESSAGES.reasonTooLong(max)),
  });

export type ReasonValues = yup.InferType<ReturnType<typeof reasonSchema>>;

/** `ExtendEvrTraineeRequestValidator`. */
export const extendSchema = yup.object({
  days: yup
    .number()
    .typeError(EVR_MESSAGES.extendDays)
    .required(EVR_MESSAGES.extendDays)
    .integer(EVR_MESSAGES.extendDays)
    .min(1, EVR_MESSAGES.extendDays)
    .max(EVR_LIMITS.extendDays, EVR_MESSAGES.extendDays),
  reason: yup.string().trim().required(EVR_MESSAGES.reasonRequired).max(EVR_LIMITS.reason, EVR_MESSAGES.reasonTooLong(EVR_LIMITS.reason)),
});

export type ExtendValues = yup.InferType<typeof extendSchema>;

/** `AddEvrRemarkRequestValidator`. */
export const remarkSchema = yup.object({
  remark: yup.string().trim().required(EVR_MESSAGES.remarkEmpty).max(EVR_LIMITS.remark, EVR_MESSAGES.remarkTooLong),
});

export type RemarkValues = yup.InferType<typeof remarkSchema>;

/** `EnrolEvrTraineeRequestValidator`; the department only narrows the employee list (old AddTraineeDialog). */
export const enrolSchema = yup.object({
  departmentId: yup.number().defined().min(1, EVR_MESSAGES.departmentRequired),
  employeeId: yup.number().defined().min(1, EVR_MESSAGES.employeeRequired),
  /** Blank = the date hired (the server's default). */
  startDate: yup.string().defined(),
  reason: yup
    .string()
    .trim()
    .required(EVR_MESSAGES.reasonRequired)
    .max(EVR_LIMITS.enrolReason, EVR_MESSAGES.reasonTooLong(EVR_LIMITS.enrolReason)),
});

export type EnrolValues = yup.InferType<typeof enrolSchema>;

export const enrolDefaults: EnrolValues = { departmentId: 0, employeeId: 0, startDate: "", reason: "" };

/** `RunEvrDetectionRequestValidator`: start on or before end. Department and team are optional (0 = all). */
export const runDetectionSchema = yup.object({
  rangeStart: yup.string().required(EVR_MESSAGES.dateRequired),
  rangeEnd: yup
    .string()
    .required(EVR_MESSAGES.dateRequired)
    .test("order", EVR_MESSAGES.rangeOrder, function order(value) {
      const start = this.parent.rangeStart as string | undefined;
      return !start || !value || start <= value;
    }),
  departmentId: yup.number().defined(),
  teamId: yup.number().defined(),
});

export type RunDetectionValues = yup.InferType<typeof runDetectionSchema>;

// ---- Violation Reports (Task 3b; EvrReportValidators.cs, EvrReportMessages, EvrSigningRules, EvrCcEmails) ---------

export const EVR_REPORT_LIMITS = {
  /** `EvrSigningRules.MaxReasonLength`: revert, cancel, void, mark reviewed. */
  reason: 500,
  /** `EvrReportMessages.MaxNoteLength`. */
  note: 2000,
  /** `EvrReportMessages.MaxJustificationLength`. */
  justification: 1000,
  /** `EvrReportMessages.MaxSanctionLength`. */
  sanction: 200,
  /** `EvrReportMessages.MaxPolicyBasisLength`. */
  policyBasis: 1000,
  /** `EvrReportMessages.MaxOverrideReasonLength`. */
  overrideReason: 1000,
  /** `EvrCcEmails.Max`. */
  cc: 10,
} as const;

export const EVR_REPORT_MESSAGES = {
  noteEmpty: "The note is empty.",
  noteTooLong: `Notes are limited to ${EVR_REPORT_LIMITS.note} characters.`,
  manualLevel: "Choose a level from 1 to 4.",
  justificationRequired: "A justification is required for a manual EVR.",
  justificationTooLong: `The justification is limited to ${EVR_REPORT_LIMITS.justification} characters.`,
  sanctionTooLong: `The sanction is limited to ${EVR_REPORT_LIMITS.sanction} characters.`,
  policyBasisTooLong: `The policy basis is limited to ${EVR_REPORT_LIMITS.policyBasis} characters.`,
  overrideReasonTooLong: `The reason is limited to ${EVR_REPORT_LIMITS.overrideReason} characters.`,
  overrideReasonRequired: "A reason is required for an override.",
  ccInvalid: (email: string) => `'${email}' is not a valid email address.`,
  ccTooMany: `Add at most ${EVR_REPORT_LIMITS.cc} Cc addresses.`,
} as const;

/** `AddEvrNoteRequestValidator`. */
export const evrNoteSchema = yup.object({
  note: yup.string().trim().required(EVR_REPORT_MESSAGES.noteEmpty).max(EVR_REPORT_LIMITS.note, EVR_REPORT_MESSAGES.noteTooLong),
});

export type EvrNoteValues = yup.InferType<typeof evrNoteSchema>;

const filled = (value: string | undefined) => Boolean(value?.trim());

/**
 * `OverrideEvrRequestValidator` + `EvrReportService.OverrideAsync`: each value within its limit; both overrides empty
 * clears the override (no reason needed), otherwise a reason is required.
 */
export const evrOverrideSchema = yup.object({
  sanctionOverride: yup.string().defined().trim().max(EVR_REPORT_LIMITS.sanction, EVR_REPORT_MESSAGES.sanctionTooLong),
  policyBasisOverride: yup.string().defined().trim().max(EVR_REPORT_LIMITS.policyBasis, EVR_REPORT_MESSAGES.policyBasisTooLong),
  reason: yup
    .string()
    .defined()
    .trim()
    .max(EVR_REPORT_LIMITS.overrideReason, EVR_REPORT_MESSAGES.overrideReasonTooLong)
    .test("reason-required", EVR_REPORT_MESSAGES.overrideReasonRequired, function check(value) {
      const { sanctionOverride, policyBasisOverride } = this.parent as { sanctionOverride?: string; policyBasisOverride?: string };
      return !(filled(sanctionOverride) || filled(policyBasisOverride)) || filled(value);
    }),
});

export type EvrOverrideValues = yup.InferType<typeof evrOverrideSchema>;

/** `CreateManualEvrRequestValidator` (the enrolment comes from the Trainee Detail, not the form). */
export const manualEvrSchema = yup.object({
  level: yup.number().defined().min(1, EVR_REPORT_MESSAGES.manualLevel).max(4, EVR_REPORT_MESSAGES.manualLevel),
  sanctionOverride: yup.string().defined().trim().max(EVR_REPORT_LIMITS.sanction, EVR_REPORT_MESSAGES.sanctionTooLong),
  justification: yup
    .string()
    .trim()
    .required(EVR_REPORT_MESSAGES.justificationRequired)
    .max(EVR_REPORT_LIMITS.justification, EVR_REPORT_MESSAGES.justificationTooLong),
});

export type ManualEvrValues = yup.InferType<typeof manualEvrSchema>;

export const manualEvrDefaults: ManualEvrValues = { level: 0, sanctionOverride: "", justification: "" };

/** "a@x.com, b@y.org; c@z.net" → the addresses, as the old portal split them (the server checks them again). */
export const splitEmails = (text: string): string[] =>
  text.split(/[,;\s]+/).map((part) => part.trim()).filter(Boolean);

/** The server's `EvrCcEmails.Parse` pattern. */
const EMAIL = /^[^@\s;,]+@[^@\s;,]+\.[^@\s;,]+$/;

/** `SendEvrForSigningRequestValidator` (the Cc list); `ccEmails` is the typed text, split on send. */
export const sendForSigningSchema = yup.object({
  headEmployeeId: yup.number().defined(),
  ccEmails: yup
    .string()
    .defined()
    .test("cc", function cc(value) {
      const emails = splitEmails(value ?? "");
      const bad = emails.find((email) => !EMAIL.test(email));
      if (bad) return this.createError({ message: EVR_REPORT_MESSAGES.ccInvalid(bad) });
      const distinct = new Set(emails.map((email) => email.toLowerCase()));
      return distinct.size <= EVR_REPORT_LIMITS.cc || this.createError({ message: EVR_REPORT_MESSAGES.ccTooMany });
    }),
});

export type SendForSigningValues = yup.InferType<typeof sendForSigningSchema>;

// ---- Team Roster (Task 4a; EvrRosterValidators.cs, EvrRosterRules) -------------------------------------------------
// The 400s come back keyed `TeamName`, `TeamId`, `TeamLeadId`, `EmployeeId`, so `applyServerErrors` lands them on these
// fields. Every 409 (taken name, deleted team, inactive employee, lead or department) is the server's alone.

export const ROSTER_LIMITS = {
  /** `EvrRosterRules.MaxTeamNameLength` (app.RosterTeams.TeamName NVARCHAR(100)), after trimming. */
  teamName: 100,
} as const;

export const ROSTER_MESSAGES = {
  teamNameRequired: "Team name is required.",
  teamNameTooLong: "Team name must be 100 characters or fewer.",
  teamRequired: "Team is required.",
  ownTeamLead: "An employee cannot be their own team lead.",
} as const;

/** `SaveEvrRosterTeamRequestValidator`; department and default lead are optional (0 = none). */
export const rosterTeamSchema = yup.object({
  teamName: yup.string().trim().required(ROSTER_MESSAGES.teamNameRequired).max(ROSTER_LIMITS.teamName, ROSTER_MESSAGES.teamNameTooLong),
  departmentId: yup.number().defined(),
  defaultTeamLeadId: yup.number().defined(),
});

export type RosterTeamValues = yup.InferType<typeof rosterTeamSchema>;

/**
 * `AssignEvrEmployeeRosterRequestValidator` / `UpdateEvrEmployeeRosterRequestValidator`: a team is required and nobody
 * is their own team lead (0 = no own lead: the team's default applies). The employee is fixed by the row.
 */
export const assignmentSchema = yup.object({
  employeeId: yup.number().defined(),
  teamId: yup.number().defined().min(1, ROSTER_MESSAGES.teamRequired),
  teamLeadId: yup
    .number()
    .defined()
    .test("not-self", ROSTER_MESSAGES.ownTeamLead, function notSelf(value) {
      return !value || value !== (this.parent as { employeeId: number }).employeeId;
    }),
});

export type AssignmentValues = yup.InferType<typeof assignmentSchema>;
