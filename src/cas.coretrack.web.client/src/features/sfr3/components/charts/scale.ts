/**
 * Geometry for the SFR3 SVG charts (ruling R17: no chart library). Pure: no React, no DOM.
 */

export type Domain = readonly [number, number];

/**
 * A linear map from a data domain to pixels. A zero-width domain maps everything to the start of the range.
 *
 * @example
 * linearScale([0, 100], [0, 200])(25) // → 50
 * linearScale([0, 100], [200, 0])(25) // → 150 (an SVG y axis)
 */
export function linearScale(domain: Domain, range: Domain): (value: number) => number {
  const [d0, d1] = domain;
  const [r0, r1] = range;
  const span = d1 - d0;
  return (value) => (span === 0 ? r0 : r0 + ((value - d0) / span) * (r1 - r0));
}

/**
 * An SVG path through the points; a null point breaks the line (a period with no score is a gap, never a dip to 0).
 *
 * @example
 * linePath([{ x: 0, y: 10 }, { x: 5, y: 20 }, null, { x: 15, y: 5 }]) // → "M0 10 L5 20 M15 5"
 */
export function linePath(points: readonly ({ x: number; y: number } | null)[]): string {
  let path = "";
  let pen = false;
  for (const point of points) {
    if (point === null) { pen = false; continue; }
    path += `${path ? " " : ""}${pen ? "L" : "M"}${round(point.x)} ${round(point.y)}`;
    pen = true;
  }
  return path;
}

/**
 * The same path closed down to `baseline` under each unbroken run (an area fill).
 *
 * @example
 * areaPath([{ x: 0, y: 10 }, { x: 5, y: 20 }], 30) // → "M0 10 L5 20 L5 30 L0 30 Z"
 */
export function areaPath(points: readonly ({ x: number; y: number } | null)[], baseline: number): string {
  const runs: { x: number; y: number }[][] = [[]];
  for (const point of points) {
    if (point === null) { if (runs[runs.length - 1].length > 0) runs.push([]); continue; }
    runs[runs.length - 1].push(point);
  }
  return runs
    .filter((run) => run.length > 1)
    .map((run) => `${linePath(run)} L${round(run[run.length - 1].x)} ${round(baseline)} L${round(run[0].x)} ${round(baseline)} Z`)
    .join(" ");
}

/**
 * Evenly spaced ticks from `min` to `max` inclusive.
 *
 * @example
 * ticks(0, 100, 5) // → [0, 20, 40, 60, 80, 100]
 */
export function ticks(min: number, max: number, intervals: number): number[] {
  const step = (max - min) / Math.max(1, intervals);
  return Array.from({ length: Math.max(1, intervals) + 1 }, (_, i) => round(min + step * i));
}

/**
 * A round axis from 0 to just above `max` in at most five round steps (old scatter: y from 0 to the data's max), so
 * every tick label is a round number.
 *
 * @example
 * niceAxis(13.2) // → { max: 15, step: 3 }
 * niceAxis(11.6) // → { max: 12, step: 3 }  (never 12.5 / 3.1)
 * niceAxis(0)    // → { max: 5, step: 1 }
 */
export function niceAxis(max: number): { max: number; step: number } {
  if (!(max > 0)) return { max: 5, step: 1 };
  const magnitude = 10 ** (Math.floor(Math.log10(max)) - 1);
  const step = [1, 2, 3, 5, 10, 20, 30, 50].map((s) => s * magnitude).find((s) => Math.ceil(max / s) <= 5) ?? magnitude * 100;
  const clean = (value: number) => Number(value.toPrecision(6));
  return { max: clean(Math.ceil(max / step) * step), step: clean(step) };
}

/**
 * Which of `count` axis labels to print so they do not collide in `width` pixels (always the first and the last).
 *
 * @example
 * labelStride(12, 240, 40) // → 2 (every second label)
 */
export function labelStride(count: number, width: number, minLabelWidth: number): number {
  if (count <= 1 || width <= 0) return 1;
  return Math.max(1, Math.ceil((count * minLabelWidth) / width));
}

function round(value: number): number {
  return Math.round(value * 10) / 10;
}
