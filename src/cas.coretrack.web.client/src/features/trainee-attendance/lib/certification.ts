/**
 * The certification summary's text (old CertificationCard). Pure. History details are the server's JSON
 * (`EvrHistories.Create`): `{ reason, before, after }` for a recompute, with PascalCase snapshot fields.
 */
import type { EvrCertificationRowDto, EvrHistoryDto } from "@features/trainee-attendance/types";

type Snapshot = Record<string, unknown>;

const pick = (o: Snapshot | undefined, name: string) => o?.[name] ?? o?.[name.charAt(0).toLowerCase() + name.slice(1)];
const levelText = (v: unknown) => (v === null || v === undefined ? "none" : `Level ${String(v)}`);
const percentText = (v: unknown) => (v === null || v === undefined ? "below threshold" : `${Number(v)}%`);
const countText = (v: unknown) => String(v ?? 0);

const FIELDS: readonly [string, (v: unknown) => string, string][] = [
  ["FinalLevel", levelText, "level"],
  ["ScorePercent", percentText, "score"],
  ["AbsenceCount", countText, "absences"],
  ["LateCount", countText, "lates"],
  ["LateMinutesTotal", countText, "late minutes"],
];

/** "absences 2 → 3, score 90% → 80%", or "no change". */
function changes(before: Snapshot | undefined, after: Snapshot | undefined): string {
  if (!before || !after) return "";
  const parts = FIELDS.flatMap(([name, show, label]) => {
    const b = pick(before, name);
    const a = pick(after, name);
    return b === a ? [] : [`${label} ${show(b)} → ${show(a)}`];
  });
  return parts.length > 0 ? parts.join(", ") : "no change";
}

/** The detail JSON, `{}` when there is none, null when it is not JSON. */
function parseDetail(text: string | null | undefined): Snapshot | null {
  if (!text) return {};
  try {
    return JSON.parse(text) as Snapshot;
  } catch {
    return null;
  }
}

/**
 * One history row as a sentence.
 *
 * @example historyLine({ action: "PeriodEndedEarly", detail: '{"reason":"Resigned"}', performedAt: "…" }) // → "Period ended early — Resigned"
 */
export function historyLine(entry: EvrHistoryDto): string {
  const detail = parseDetail(entry.detail);
  if (detail === null) return entry.action;
  const reason = typeof detail.reason === "string" ? detail.reason : "";
  switch (entry.action) {
    case "SummaryRecomputed": {
      const changed = changes(detail.before as Snapshot | undefined, detail.after as Snapshot | undefined);
      return `Recomputed — ${reason}${changed ? `: ${changed}` : ""}`;
    }
    case "PeriodEndedEarly":
      return `Period ended early — ${reason}`;
    case "Finalised":
      return "Finalised";
    case "Extended":
      return `Training extended${reason ? ` — ${reason}` : ""}`;
    default:
      return entry.action;
  }
}

/** Score and points, or the threshold text. */
export function certificationScore(s: Pick<EvrCertificationRowDto, "scorePercent" | "scorePoints">): string {
  return s.scorePercent === null || s.scorePercent === undefined
    ? "Below Certification Threshold"
    : `${Number(s.scorePercent)}% · ${Number(s.scorePoints ?? 0)} pts`;
}
