import { cn } from "@shared/lib/cn";
import { BAND_SVG_FILL_CLASSES, bandTone } from "@features/sfr3/lib/bands";
import { formatScore } from "@features/sfr3/lib/format";
import { areaPath, labelStride, linearScale, linePath, ticks, type Domain } from "@features/sfr3/components/charts/scale";
import { useElementWidth } from "@features/sfr3/components/charts/useElementWidth";
import type { Sfr3Band } from "@features/sfr3/types";

export interface TrendCategory {
  key: string;
  /** Axis label ("Jun"). */
  label: string;
  /** Title / screen-reader label ("Jun 2026"). */
  longLabel?: string;
}

export interface TrendSeries {
  key: string;
  name: string;
  /** One per category; null / undefined = no value (the line breaks there). */
  values: readonly (number | null | undefined)[];
  /** The server's band per category: tints each point. Without it points take the line colour. */
  bands?: readonly (Sfr3Band | string)[];
  /** The line's colour as a TEXT colour class (drawn in currentColor). Default: muted foreground ink. */
  colorClassName?: string;
  /** Line width in px (default 2): a highlighted series draws thicker, the rest thinner. */
  strokeWidth?: number;
  /** Draws a dot per value (default true). Off for background lines; an isolated value always keeps its dot. */
  points?: boolean;
  /** Dashed line (e.g. an organisation average under team lines). */
  dashed?: boolean;
}

interface TrendChartProps {
  categories: readonly TrendCategory[];
  series: readonly TrendSeries[];
  /** Accessible name, e.g. "Average score by month". */
  label: string;
  /** Y range; scores are 0–100 (old charts' `yaxis: { min: 0, max: 100 }`). */
  yDomain?: Domain;
  /** Gridline intervals on the y axis (default 4); pass the round step count of a `niceAxis` for other measures. */
  yTicks?: number;
  height?: number;
  /** Shades the selected period. */
  highlightKey?: string;
  /** Fills under a single series. */
  area?: boolean;
  /** Draws a legend of series names (for 2+ series). */
  showLegend?: boolean;
  className?: string;
}

const PAD = { top: 10, right: 12, bottom: 24, left: 34 };

/**
 * A line / area trend over the periods (old ApexChart `type="line"`), drawn as SVG at the container's real width.
 * Multi-series ready for the Trends tab (team trajectories); points can carry the server's band. Every point has a
 * title with its value, and the SVG has a text description of the series for screen readers.
 */
export function TrendChart({
  categories, series, label, yDomain = [0, 100], yTicks = 4, height = 220, highlightKey, area = false, showLegend = false, className,
}: TrendChartProps) {
  const [ref, width] = useElementWidth<HTMLDivElement>();
  const innerWidth = Math.max(0, width - PAD.left - PAD.right);
  const x = linearScale([0, Math.max(1, categories.length - 1)], [PAD.left, PAD.left + innerWidth]);
  const y = linearScale(yDomain, [height - PAD.bottom, PAD.top]);
  const stride = labelStride(categories.length, innerWidth, 40);
  const step = categories.length > 1 ? innerWidth / (categories.length - 1) : innerWidth;
  const highlight = categories.findIndex((c) => c.key === highlightKey);
  const description = series
    .map((s) => `${s.name}: ${categories.map((c, i) => `${c.longLabel ?? c.label} ${formatScore(s.values[i])}`).join(", ")}`)
    .join(". ");

  return (
    <div className={className}>
      <div ref={ref} className="w-full">
        {width > 0 ? (
          <svg width={width} height={height} role="img" aria-label={label} className="block text-muted-foreground">
            <desc>{description}</desc>
            {highlight >= 0 ? (
              <rect
                x={Math.max(PAD.left, x(highlight) - step / 2)}
                y={PAD.top}
                width={Math.min(PAD.left + innerWidth, x(highlight) + step / 2) - Math.max(PAD.left, x(highlight) - step / 2)}
                height={height - PAD.top - PAD.bottom}
                className="fill-muted"
              />
            ) : null}
            {ticks(yDomain[0], yDomain[1], yTicks).map((t) => (
              <g key={t}>
                <line x1={PAD.left} x2={PAD.left + innerWidth} y1={y(t)} y2={y(t)} stroke="currentColor" strokeOpacity={0.15} />
                <text x={PAD.left - 6} y={y(t)} dy="0.32em" textAnchor="end" fontSize={10} fill="currentColor">{t}</text>
              </g>
            ))}
            {categories.map((c, i) => (i % stride === 0 || i === categories.length - 1 ? (
              <text key={c.key} x={x(i)} y={height - 6} textAnchor="middle" fontSize={10} fill="currentColor" className={cn(c.key === highlightKey && "fill-foreground font-semibold")}>
                {c.label}
              </text>
            ) : null))}
            {series.map((s) => {
              const points = categories.map((_, i) => {
                const v = s.values[i];
                return v === null || v === undefined ? null : { x: x(i), y: y(v) };
              });
              // Without dots, a value with no neighbour on either side would draw nothing, so an isolated one keeps its dot.
              const dot = (i: number) => s.points !== false || ((points[i - 1] ?? null) === null && (points[i + 1] ?? null) === null);
              return (
                <g key={s.key} className={s.colorClassName ?? "text-foreground/70"}>
                  {area && series.length === 1 ? <path d={areaPath(points, y(yDomain[0]))} fill="currentColor" fillOpacity={0.1} stroke="none" /> : null}
                  <path d={linePath(points)} fill="none" stroke="currentColor" strokeWidth={s.strokeWidth ?? 2} strokeLinejoin="round" strokeLinecap="round" strokeDasharray={s.dashed ? "5 4" : undefined} />
                  {points.map((p, i) => (p === null || !dot(i) ? null : (
                    <circle
                      key={categories[i].key}
                      cx={p.x}
                      cy={p.y}
                      r={3.5}
                      fill={s.bands ? undefined : "currentColor"}
                      className={cn(s.bands && BAND_SVG_FILL_CLASSES[bandTone(s.bands[i])], "stroke-card")}
                      strokeWidth={1.5}
                    >
                      <title>{`${s.name} · ${categories[i].longLabel ?? categories[i].label}: ${formatScore(s.values[i])}${s.bands ? ` (${s.bands[i]})` : ""}`}</title>
                    </circle>
                  )))}
                </g>
              );
            })}
          </svg>
        ) : (
          <div style={{ height }} aria-hidden />
        )}
      </div>
      {showLegend && series.length > 1 ? (
        <ul className="mt-2 flex flex-wrap gap-x-4 gap-y-1 text-xs text-muted-foreground">
          {series.map((s) => (
            <li key={s.key} className="inline-flex items-center gap-1.5">
              <span aria-hidden className={cn("h-0.5 w-4 rounded bg-current", s.colorClassName ?? "text-foreground/70")} />
              {s.name}
            </li>
          ))}
        </ul>
      ) : null}
    </div>
  );
}
