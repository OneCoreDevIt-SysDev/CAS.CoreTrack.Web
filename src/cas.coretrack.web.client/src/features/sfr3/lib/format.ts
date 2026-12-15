/**
 * Display helpers for SFR3 figures. They format what the server sent; they never round a score into another band
 * (a 79.999 shows as 79.999, not 80.0, because 80 would claim Green). Pure: no React.
 */

/** The dash shown for "no value" across the dashboard (old portal: "–"). */
export const NO_VALUE = "–";

/**
 * A score or an average as sent: whole numbers bare, others with up to three decimals (DECIMAL(6,3)).
 *
 * @example
 * formatScore(80)      // → "80"
 * formatScore(72.3)    // → "72.3"
 * formatScore(79.999)  // → "79.999"
 * formatScore(undefined) // → "–"
 */
export function formatScore(value: number | null | undefined): string {
  if (value === null || value === undefined || !Number.isFinite(value)) return NO_VALUE;
  return Number.isInteger(value) ? String(value) : String(Number(value.toFixed(3)));
}

/**
 * A whole-number share for a label ("42%"), as the old `pctOf`: 0 when there is no total.
 *
 * @example
 * percentOf(3, 8) // → 38
 * percentOf(1, 0) // → 0
 */
export function percentOf(part: number, total: number): number {
  return total > 0 ? Math.round((part / total) * 100) : 0;
}

/**
 * Up to two initials for the employee dialog's avatar.
 *
 * @example
 * initialsOf("Maria  dela Cruz") // → "Md"
 */
export function initialsOf(name: string): string {
  return name.split(" ").filter(Boolean).slice(0, 2).map((word) => word[0]).join("");
}
