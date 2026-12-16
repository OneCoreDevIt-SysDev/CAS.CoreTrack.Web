/**
 * Attendance levels (BR-EVR-002): 0 = clean, 1 to 4 = the rule set's levels. Pure. The colours are a calm scale with
 * one red step, not four reds: Clean grey, Level 1 blue, Level 2 amber, Level 3 light red, and Level 4 (the alert
 * level, BR-EVR-005) solid red. Text always carries the level; colour only repeats it.
 */
import type { SummaryTileTone } from "@shared/coretrack/components/SummaryTiles";
import type { StatusTone } from "@shared/coretrack/lib/status";

/** The levels a tile row shows when the server sends no tiles (an empty Tracker). */
export const DEFAULT_LEVELS = [0, 1, 2, 3, 4] as const;

/** @example levelLabel(0) // → "Clean";  levelLabel(3) // → "Level 3" */
export const levelLabel = (level: number) => (level <= 0 ? "Clean" : `Level ${level}`);

const BADGE_TONE: Record<number, StatusTone> = { 0: "neutral", 1: "info", 2: "warning", 3: "danger", 4: "danger" };

export const levelTone = (level: number): StatusTone => BADGE_TONE[Math.min(Math.max(level, 0), 4)];

/** Level 4 is the solid step of the scale (the Level 4 alert). */
export const LEVEL4_SOLID_CLASS = "border-destructive bg-destructive text-white dark:bg-destructive dark:text-white";

/** The tile figure's colour: amber from Level 2, red only at Level 4. */
export function levelTileTone(level: number): SummaryTileTone {
  if (level >= 4) return "danger";
  return level >= 2 ? "warning" : "default";
}

/**
 * How many rows sit at each level, over the levels the server's tiles name (0 to 4 when it sends none).
 *
 * @example
 * levelCounts([{ currentLevel: 0 }, { currentLevel: 2 }, { currentLevel: 2 }], [0, 1, 2])
 * // → [{ level: 0, count: 1 }, { level: 1, count: 0 }, { level: 2, count: 2 }]
 */
export function levelCounts(rows: readonly { currentLevel: number }[], levels: readonly number[]): { level: number; count: number }[] {
  const shown = levels.length > 0 ? levels : DEFAULT_LEVELS;
  return shown.map((level) => ({ level, count: rows.filter((row) => (row.currentLevel ?? 0) === level).length }));
}
