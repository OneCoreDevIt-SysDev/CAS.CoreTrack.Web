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
