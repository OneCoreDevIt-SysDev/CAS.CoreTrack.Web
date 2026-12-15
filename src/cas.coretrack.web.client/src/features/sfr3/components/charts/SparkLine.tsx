import { cn } from "@shared/lib/cn";
import { areaPath, linearScale, linePath } from "@features/sfr3/components/charts/scale";

interface SparkLineProps {
  /** One value per period; null / undefined = no score there. Draws nothing below two values. */
  values: readonly (number | null | undefined)[];
  width?: number;
  height?: number;
  /** Fills under the line at low opacity (the KPI card's spark). */
  area?: boolean;
  /** The line's colour as a TEXT colour class (it draws in currentColor), e.g. a BAND_TEXT_CLASSES entry. */
  colorClassName?: string;
  /** Accessible name; without one the spark is decorative (the figure beside it says the same). */
  label?: string;
}

/**
 * A tiny inline trend (old SparkLine): no axes, a dot on the latest value. Gaps are joined, as in the old one, since a
 * spark shows a shape, not values.
 */
export function SparkLine({ values, width = 96, height = 28, area = false, colorClassName, label }: SparkLineProps) {
  const present = values.flatMap((v, i) => (v === null || v === undefined ? [] : [{ i, v }]));
  if (present.length < 2) return null;

  const min = Math.min(...present.map((p) => p.v));
  const max = Math.max(...present.map((p) => p.v));
  const x = linearScale([0, Math.max(1, values.length - 1)], [2, width - 3]);
  const y = linearScale(max === min ? [min - 1, max + 1] : [min, max], [height - 3, 3]);
  const points = present.map((p) => ({ x: x(p.i), y: y(p.v) }));
  const last = points[points.length - 1];

  return (
    <svg
      width={width}
      height={height}
      viewBox={`0 0 ${width} ${height}`}
      className={cn("shrink-0 overflow-visible", colorClassName)}
      role={label ? "img" : undefined}
      aria-label={label}
      aria-hidden={label ? undefined : true}
    >
      {area ? <path d={areaPath(points, height)} fill="currentColor" fillOpacity={0.14} stroke="none" /> : null}
      <path d={linePath(points)} fill="none" stroke="currentColor" strokeWidth={2} strokeLinejoin="round" strokeLinecap="round" />
      <circle cx={last.x} cy={last.y} r={2.5} fill="currentColor" />
    </svg>
  );
}
