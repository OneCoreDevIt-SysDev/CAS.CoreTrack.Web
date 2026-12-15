import { useId, useState, type KeyboardEvent } from "react";
import { cn } from "@shared/lib/cn";
import { BAND_SVG_FILL_CLASSES, BANDS, bandTone } from "@features/sfr3/lib/bands";
import { formatScore } from "@features/sfr3/lib/format";
import { linearScale, niceAxis, ticks, type Domain } from "@features/sfr3/components/charts/scale";
import { useElementWidth } from "@features/sfr3/components/charts/useElementWidth";
import { BandLegend } from "@features/sfr3/components/charts/BandLegend";
import type { Sfr3Band } from "@features/sfr3/types";

export interface ScatterPoint {
  key: string;
  /** Who the point is (its accessible name and title). */
  name: string;
  x: number;
  y: number;
  band: Sfr3Band | string;
}

interface ScatterPlotProps {
  points: readonly ScatterPoint[];
  /** Accessible name, e.g. "Consistency map". */
  label: string;
  xLabel: string;
  yLabel: string;
  /** X range; scores are 0–100. The y range runs from 0 to a round number above the data. */
  xDomain?: Domain;
  height?: number;
  /** Makes each point a button: ONE tab stop for the whole plot, arrow keys between points, Enter or Space opens. */
  onSelect?: (key: string) => void;
  className?: string;
}

const PAD = { top: 10, right: 14, bottom: 36, left: 44 };

/** Keys that move the roving focus: by one point along the x order, or to either end. */
const STEP: Record<string, number> = { ArrowRight: 1, ArrowDown: 1, ArrowLeft: -1, ArrowUp: -1 };

/**
 * Points on two value axes, tinted by the server's band (old consistency-map scatter). With `onSelect` the plot is a
 * roving-tabindex group: a real roster has hundreds of points, so only one of them is in the tab order and the arrow
 * keys walk the rest from left to right (Home / End jump to the ends).
 */
export function ScatterPlot({
  points, label, xLabel, yLabel, xDomain = [0, 100], height = 320, onSelect, className,
}: ScatterPlotProps) {
  const [ref, width] = useElementWidth<HTMLDivElement>();
  const [active, setActive] = useState(0);
  const hintId = useId();
  // Left to right (then bottom to top), so the arrow keys follow the picture.
  const ordered = [...points].sort((a, b) => a.x - b.x || a.y - b.y || a.name.localeCompare(b.name));
  const current = Math.min(active, Math.max(0, ordered.length - 1));
  const yAxis = niceAxis(Math.max(0, ...points.map((p) => p.y)));
  const x = linearScale(xDomain, [PAD.left, Math.max(PAD.left, width - PAD.right)]);
  const y = linearScale([0, yAxis.max], [height - PAD.bottom, PAD.top]);
  const present = BANDS.filter((b) => points.some((p) => bandTone(p.band) === bandTone(b)));
  const describe = (p: ScatterPoint) => `${p.name}: ${xLabel.toLowerCase()} ${formatScore(p.x)}, ${yLabel.toLowerCase()} ${formatScore(p.y)} (${p.band})`;

  const onKey = (event: KeyboardEvent<SVGCircleElement>, index: number) => {
    if (event.key === "Enter" || event.key === " ") { event.preventDefault(); onSelect?.(ordered[index].key); return; }
    const next = event.key === "Home" ? 0 : event.key === "End" ? ordered.length - 1 : event.key in STEP ? index + STEP[event.key] : null;
    if (next === null) return;
    event.preventDefault();
    const target = Math.min(ordered.length - 1, Math.max(0, next));
    setActive(target);
    event.currentTarget.ownerSVGElement?.querySelector<SVGCircleElement>(`[data-index="${target}"]`)?.focus();
  };

  return (
    <div className={className}>
      <div ref={ref} className="w-full">
        {width > 0 ? (
          <svg width={width} height={height} role="group" aria-label={label} aria-describedby={onSelect ? hintId : undefined} className="block text-muted-foreground">
            {ticks(xDomain[0], xDomain[1], 5).map((t) => (
              <g key={`x${t}`}>
                <line x1={x(t)} x2={x(t)} y1={PAD.top} y2={height - PAD.bottom} stroke="currentColor" strokeOpacity={0.12} />
                <text x={x(t)} y={height - PAD.bottom + 14} textAnchor="middle" fontSize={10} fill="currentColor">{t}</text>
              </g>
            ))}
            {ticks(0, yAxis.max, Math.round(yAxis.max / yAxis.step)).map((t) => (
              <g key={`y${t}`}>
                <line x1={PAD.left} x2={width - PAD.right} y1={y(t)} y2={y(t)} stroke="currentColor" strokeOpacity={0.12} />
                <text x={PAD.left - 6} y={y(t)} dy="0.32em" textAnchor="end" fontSize={10} fill="currentColor">{t}</text>
              </g>
            ))}
            <text x={PAD.left + (width - PAD.left - PAD.right) / 2} y={height - 4} textAnchor="middle" fontSize={11} fill="currentColor">{xLabel}</text>
            <text transform={`translate(12 ${PAD.top + (height - PAD.top - PAD.bottom) / 2}) rotate(-90)`} textAnchor="middle" fontSize={11} fill="currentColor">{yLabel}</text>
            {ordered.map((p, index) => (
              <circle
                key={p.key}
                data-index={index}
                cx={x(p.x)}
                cy={y(p.y)}
                r={6}
                strokeWidth={1.5}
                className={cn(
                  BAND_SVG_FILL_CLASSES[bandTone(p.band)],
                  "stroke-card outline-none",
                  onSelect && "cursor-pointer hover:stroke-foreground focus-visible:stroke-foreground focus-visible:[stroke-width:3]",
                )}
                fillOpacity={0.85}
                tabIndex={onSelect ? (index === current ? 0 : -1) : undefined}
                role={onSelect ? "button" : "img"}
                aria-label={describe(p)}
                onClick={onSelect ? () => { setActive(index); onSelect(p.key); } : undefined}
                onKeyDown={onSelect ? (event) => onKey(event, index) : undefined}
              >
                <title>{describe(p)}</title>
              </circle>
            ))}
          </svg>
        ) : (
          <div style={{ height }} aria-hidden />
        )}
      </div>
      {onSelect ? (
        <p id={hintId} className="sr-only">{`${points.length} people. Use the arrow keys to move between them, Home and End to jump to either end, and Enter to open one.`}</p>
      ) : null}
      {present.length > 0 ? <BandLegend bands={present} className="mt-2" /> : null}
    </div>
  );
}
