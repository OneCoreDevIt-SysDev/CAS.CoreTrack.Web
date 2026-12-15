/**
 * Pure helpers for the SFR3 Summary Report cards (Scorecard, and Performance Evaluation in Plan 03).
 * No React. Parity source: the old portal's `features/scorecard/components/sections/SummaryReport.jsx`,
 * `constants/index.js` (SFR3_COLUMNS_*) and `utils/helpers.js` (getTierClass).
 */
import { format, isValid, parseISO } from "date-fns";

/**
 * One SFR3 score line as the API sends it (`ScorecardScoreDto`; the PEV snapshot has the same
 * shape). `notes` carries the "PPH: … Points: … Hours: …" or "Total Win Rate = …" text of a metric;
 * an aggregate line has `cadence` and `color` instead.
 */
export interface Sfr3ScoreRow {
  sourceRecordId?: number | null;
  /** `YYYY-MM-DD`: the metric's start of period, or the aggregate's month. */
  periodStartDate: string;
  cadence?: string | null;
  performanceScore?: number | null;
  color?: string | null;
  notes?: string | null;
}

export interface Sfr3MetricColumn {
  key: string;
  label: string;
  pattern: RegExp;
}

/** PPH / Points / Hours, read out of the notes (old SFR3_COLUMNS_PPH). */
export const SFR3_PPH_COLUMNS: readonly Sfr3MetricColumn[] = [
  { key: "pph", label: "PPH", pattern: /PPH:\s*([0-9.]+)/i },
  { key: "points", label: "Points", pattern: /Points:\s*([0-9.]+)/i },
  { key: "hours", label: "Hours", pattern: /Hours:\s*([0-9.]+)/i },
];

/** Total Win Rate / Fair Sign Rate / Move In Success, read out of the notes (old SFR3_COLUMNS_WIN_RATE). */
export const SFR3_WIN_RATE_COLUMNS: readonly Sfr3MetricColumn[] = [
  { key: "totalWinRate", label: "Total Win Rate", pattern: /Total Win Rate\s*=\s*([0-9.]+%?)/i },
  { key: "fairSignRate", label: "Fair Sign Rate", pattern: /Fair Sign Rate\s*=\s*([0-9.]+%?)/i },
  { key: "moveInSuccess", label: "Move In Success", pattern: /Move In Success\s*=\s*([0-9.]+%?)/i },
];

/**
 * The extra metric columns to show, decided from the first row that has notes (old behaviour).
 * Both groups show when the sample mentions both; neither when it mentions none.
 *
 * @example
 * metricColumns([{ periodStartDate: "2026-11-02", notes: "PPH: 1.2 Points: 30 Hours: 25" }])
 * // → SFR3_PPH_COLUMNS
 * metricColumns([{ periodStartDate: "2026-11-02", notes: "Total Win Rate = 40%" }])
 * // → SFR3_WIN_RATE_COLUMNS
 * metricColumns([]) // → []
 */
export function metricColumns(rows: readonly Sfr3ScoreRow[]): Sfr3MetricColumn[] {
  const sample = rows.find((row) => row.notes && row.notes.length > 0)?.notes ?? "";
  const pph = /PPH:\s*[0-9.]+/i.test(sample) || /Points:\s*[0-9.]+/i.test(sample);
  const winRate = /Total Win Rate/i.test(sample) || /Fair Sign Rate/i.test(sample);
  return [...(pph ? SFR3_PPH_COLUMNS : []), ...(winRate ? SFR3_WIN_RATE_COLUMNS : [])];
}

/**
 * One value out of a metric's notes, or null.
 *
 * @example
 * extractMetric("PPH: 1.25 Points: 30", SFR3_PPH_COLUMNS[0].pattern) // → "1.25"
 * extractMetric(null, SFR3_PPH_COLUMNS[0].pattern)                    // → null
 */
export function extractMetric(notes: string | null | undefined, pattern: RegExp): string | null {
  if (!notes) return null;
  return notes.match(pattern)?.[1] ?? null;
}

/** Row tints. Text always carries the same meaning (the tier in the notes, the Color column). */
export type Sfr3Tone = "green" | "yellow" | "red" | "grey";

export const SFR3_TONE_ROW_CLASSES: Record<Sfr3Tone, string> = {
  green: "bg-emerald-50 hover:bg-emerald-100 dark:bg-emerald-950/40 dark:hover:bg-emerald-950/60",
  yellow: "bg-amber-50 hover:bg-amber-100 dark:bg-amber-950/40 dark:hover:bg-amber-950/60",
  red: "bg-destructive/10 hover:bg-destructive/15 dark:bg-destructive/20",
  grey: "bg-muted hover:bg-muted",
};

/**
 * A metric's tier, written in its notes as "Tier: red" (old getTierClass). Null for none.
 *
 * @example
 * metricTone("Tier: Green · PPH: 1.4") // → "green"
 * metricTone("PPH: 1.4")               // → null
 */
export function metricTone(notes: string | null | undefined): Sfr3Tone | null {
  const tier = notes?.match(/tier[:\-\s]*(red|green|yellow)/i)?.[1];
  return tier ? (tier.toLowerCase() as Sfr3Tone) : null;
}

/**
 * An aggregate line's tint from its Color column (old getAggregateRowClass).
 *
 * @example
 * aggregateTone("Gray")   // → "grey"
 * aggregateTone("Purple") // → null
 */
export function aggregateTone(color: string | null | undefined): Sfr3Tone | null {
  const key = (color ?? "").trim().toLowerCase();
  if (key === "gray") return "grey";
  return key === "green" || key === "yellow" || key === "red" || key === "grey" ? key : null;
}

function formatIsoDate(value: string, pattern: string): string {
  const date = parseISO(value);
  return isValid(date) ? format(date, pattern) : value;
}

/**
 * A metric's start of period, as the old table showed it.
 *
 * @example
 * formatStartOfPeriod("2026-11-02") // → "11/02/2026"
 */
export function formatStartOfPeriod(value: string): string {
  return formatIsoDate(value, "MM/dd/yyyy");
}

/**
 * An aggregate's month, as the old table showed it.
 *
 * @example
 * formatAggregateMonth("2026-11-01") // → "Nov 2026"
 */
export function formatAggregateMonth(value: string): string {
  return formatIsoDate(value, "MMM yyyy");
}

/** The tag every SFR3 card carries (prototype). */
export const SFR3_TAG_TEXT = "SFR3 department only";
