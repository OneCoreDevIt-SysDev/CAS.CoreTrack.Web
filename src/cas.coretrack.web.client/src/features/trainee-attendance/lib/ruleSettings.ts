/**
 * Rule Settings (old RuleSettings.jsx / NewRuleSetDialog.jsx): the form of a new rule set version, its request, the
 * client copy of BR-EVR-006's cross-level rules, and where the server's 400 messages land. Pure.
 */
import type { CreateEvrRuleSetRequest, EvrRuleLevelDto, EvrRuleSetDto } from "@features/trainee-attendance/types";

/** One level row of the form; the number inputs hold text ("" = the counter is off at this level). */
export interface RuleLevelValues {
  level: number;
  minAbsences: string;
  minLateCount: string;
  minLateMinutesExclusive: string;
  scorePercent: string;
  sanctionName: string;
}

export interface RuleSetValues {
  effectiveDate: string;
  graceMinutes: string;
  settlementDays: string;
  scoreWeightPercent: string;
  levels: RuleLevelValues[];
}

/** The top-level fields (the level rows are `levels.{i}.{field}`). */
export const RULE_SET_FIELDS = ["effectiveDate", "graceMinutes", "settlementDays", "scoreWeightPercent"] as const;

/** `CreateEvrRuleSetRequestValidator.MaxSanctionNameLength`. */
export const SANCTION_NAME_LIMIT = 200;

const text = (value: number | null | undefined) => (value === null || value === undefined ? "" : String(value));
const numberOrNull = (value: string) => (value.trim() === "" ? null : Number(value));

/** The version a new one starts from: the one in effect today, else the newest (old NewRuleSetDialog `baseRuleSet`). */
export const baseRuleSet = (sets: readonly EvrRuleSetDto[], active: EvrRuleSetDto | null | undefined) => active ?? sets[0] ?? null;

/**
 * A copy of the base version to edit, effective today (old `fromRuleSet`; the old defaults when there is no version yet:
 * grace 0, settlement 2 days, weight 40 %).
 */
export function ruleSetFormValues(base: EvrRuleSetDto | null, today: string): RuleSetValues {
  return {
    effectiveDate: today,
    graceMinutes: text(base?.graceMinutes ?? 0),
    settlementDays: text(base?.settlementDays ?? 2),
    scoreWeightPercent: text(base?.scoreWeightPercent ?? 40),
    levels: [1, 2, 3, 4].map((level) => {
      const l: Partial<EvrRuleLevelDto> = base?.levels.find((x) => x.level === level) ?? {};
      return {
        level,
        minAbsences: text(l.minAbsences),
        minLateCount: text(l.minLateCount),
        minLateMinutesExclusive: text(l.minLateMinutesExclusive),
        scorePercent: level === 4 ? "" : text(l.scorePercent),
        sanctionName: l.sanctionName ?? "",
      };
    }),
  };
}

/**
 * The POST body. DraftOnSameLevelOccurrence and each level's certification effect text are not on the form (ruling
 * R13 (bp); the old dialog did not edit the text either): they are carried from the base version. Level 4 has no score.
 */
export function toCreateRuleSetRequest(values: RuleSetValues, base: EvrRuleSetDto | null): CreateEvrRuleSetRequest {
  return {
    effectiveDate: values.effectiveDate,
    graceMinutes: Number(values.graceMinutes),
    settlementDays: Number(values.settlementDays),
    scoreWeightPercent: Number(values.scoreWeightPercent),
    draftOnSameLevelOccurrence: base?.draftOnSameLevelOccurrence ?? false,
    levels: values.levels.map((l) => ({
      level: l.level,
      minAbsences: numberOrNull(l.minAbsences),
      minLateCount: numberOrNull(l.minLateCount),
      minLateMinutesExclusive: numberOrNull(l.minLateMinutesExclusive),
      scorePercent: l.level === 4 ? null : numberOrNull(l.scorePercent),
      sanctionName: l.sanctionName.trim(),
      certificationEffectText: base?.levels.find((x) => x.level === l.level)?.certificationEffectText ?? null,
    })),
  };
}

/** One counter's bounds across the levels (`EvrRuleSetValidator.CheckCounter`); returns whether it is switched on. */
function checkCounter(bounds: (number | null)[], name: string, minimumAtLevel1: number, errors: string[]): boolean {
  if (bounds.every((b) => b === null)) return false;
  if (bounds.some((b) => b === null)) {
    errors.push(`The ${name} bounds must be set for every level, or left empty for every level to switch the counter off.`);
    return true;
  }
  const set = bounds as number[];
  if (set[0] < minimumAtLevel1) errors.push(`The ${name} bound for level 1 must be at least ${minimumAtLevel1}.`);
  if (set.some((b, i) => i > 0 && b <= set[i - 1])) errors.push(`The ${name} bounds must increase from level to level.`);
  return true;
}

/**
 * BR-EVR-006's rules across the levels, as `EvrRuleSetValidator.Validate` words them, so they show before the POST.
 * The single-field rules are the form schema's; the server checks everything again.
 *
 * @example ruleLevelProblems(levelsWithAbsences([1, 2, 2, 5])) // → ["The absences bounds must increase from level to level."]
 */
export function ruleLevelProblems(levels: CreateEvrRuleSetRequest["levels"]): string[] {
  const errors: string[] = [];
  const pick = (key: "minAbsences" | "minLateCount" | "minLateMinutesExclusive") => levels.map((l) => l[key]);
  const absences = checkCounter(pick("minAbsences"), "absences", 1, errors);
  const lateCount = checkCounter(pick("minLateCount"), "tardiness count", 1, errors);
  const lateMinutes = checkCounter(pick("minLateMinutesExclusive"), "late minutes", 0, errors);
  if (!absences && !lateCount && !lateMinutes) errors.push("At least one counter must be switched on.");
  // A missing score of levels 1 to 3 is the field's own message ("Levels 1 to 3 need a score."); then one score message.
  const [s1, s2, s3] = levels.map((l) => l.scorePercent);
  if (s1 !== null && s2 !== null && s3 !== null) {
    if (!(s1 > s2 && s2 > s3)) errors.push("Scores must decrease from level 1 to level 3.");
    else if (s1 > 100 || s3 <= 0) errors.push("Scores must be above 0 and at most 100.");
  }
  return errors;
}

/** `EvrRuleSetValidator` messages that name exactly one field of the form. */
const MESSAGE_FIELD: Record<string, (typeof RULE_SET_FIELDS)[number]> = {
  "Effective date cannot be in the past.": "effectiveDate",
  "Grace minutes cannot be negative.": "graceMinutes",
  "Settlement days cannot be negative.": "settlementDays",
  "Score weight must be above 0 and at most 100.": "scoreWeightPercent",
};

const LEVEL_KEY = /^levels\[(\d+)\]\.(\w+)$/i;
const LEVEL_FIELDS = new Set(["minAbsences", "minLateCount", "minLateMinutesExclusive", "scorePercent", "sanctionName"]);

export interface RuleSetServerErrors {
  /** Messages that land on one field: a top-level field, or `levels.{i}.{field}`. */
  fields: { path: string; message: string }[];
  /** Messages about the version as a whole (the cross-level rules), shown above the dialog's buttons. */
  general: string[];
  /** Any other key, left to `applyServerErrors` (it lands a known top-level key on its field and toasts the rest). */
  rest: Record<string, string[]>;
}

/**
 * Sorts the server's 400 keys. `RuleSet` carries every BR-EVR-006 message at once (EvrRuleSetService); the four that
 * name one field go to it, the rest are general. `Levels[i].SanctionName` (CreateEvrRuleSetRequestValidator) goes to
 * that level's field; `Levels[i].CertificationEffectText` has no field on the form, so it is general.
 *
 * @example
 * splitRuleSetErrors({ RuleSet: ["Effective date cannot be in the past.", "Levels 1 to 3 need a score."],
 *   "Levels[2].SanctionName": ["The sanction name is limited to 200 characters."] })
 * // → { fields: [{ path: "effectiveDate", ... }, { path: "levels.2.sanctionName", ... }], general: ["Levels 1 to 3 need a score."], rest: {} }
 */
export function splitRuleSetErrors(errors: Record<string, string[]>): RuleSetServerErrors {
  const result: RuleSetServerErrors = { fields: [], general: [], rest: {} };
  for (const [key, messages] of Object.entries(errors)) {
    const level = LEVEL_KEY.exec(key);
    if (key.toLowerCase() === "ruleset") {
      for (const message of messages) {
        if (MESSAGE_FIELD[message]) result.fields.push({ path: MESSAGE_FIELD[message], message });
        else result.general.push(message);
      }
    } else if (level) {
      const field = level[2].charAt(0).toLowerCase() + level[2].slice(1);
      if (LEVEL_FIELDS.has(field)) result.fields.push({ path: `levels.${level[1]}.${field}`, message: messages[0] });
      else result.general.push(...messages.map((m) => `Level ${Number(level[1]) + 1}: ${m}`));
    } else {
      result.rest[key] = messages;
    }
  }
  return result;
}

/** A counter bound as the old table showed it: "≥ 2", "> 60 min", or "off". */
export function boundText(value: number | null | undefined, prefix: string, suffix = ""): string {
  return value === null || value === undefined ? "off" : `${prefix} ${value}${suffix}`;
}
