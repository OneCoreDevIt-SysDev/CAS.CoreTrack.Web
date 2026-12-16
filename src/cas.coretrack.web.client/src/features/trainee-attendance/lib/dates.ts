/**
 * Calendar-date arithmetic on `yyyy-MM-dd` strings, in UTC so the device's time zone can never shift a date. "Today"
 * is the Manila date (ADR 0009), as the server's clock reads it. Pure apart from `manilaToday`, which reads the clock.
 */

/** @example addDays("2026-11-30", 2) // → "2026-12-02" */
export function addDays(isoDate: string, days: number): string {
  const [y, m, d] = isoDate.slice(0, 10).split("-").map(Number);
  return new Date(Date.UTC(y, m - 1, d + days)).toISOString().slice(0, 10);
}

/** The first day of the date's month. @example monthStart("2026-12-14") // → "2026-12-01" */
export const monthStart = (isoDate: string) => `${isoDate.slice(0, 8)}01`;

/** Today in Manila as `yyyy-MM-dd` (en-CA formats as ISO). */
export function manilaToday(now: Date = new Date()): string {
  return new Intl.DateTimeFormat("en-CA", { timeZone: "Asia/Manila" }).format(now);
}
