import { formatScore } from "@features/sfr3/lib/format";
import { DeltaBadge } from "@features/sfr3/components/charts/DeltaBadge";

export interface ComparisonBarRow {
  key: string;
  label: string;
  previous?: number;
  current?: number;
  /** The server's movement between the two; absent when either value is. */
  delta?: number;
}

interface ComparisonBarsProps {
  rows: readonly ComparisonBarRow[];
  /** "Sep 2026" and "Oct 2026": the legend and every row's spoken text. */
  previousLabel: string;
  currentLabel: string;
  /** Accessible name, e.g. "Average score by team, Oct 2026 against Sep 2026". */
  label: string;
  /** Scale maximum; scores are 0–100 (old `xaxis: { min: 0, max: 100 }`). */
  max?: number;
}

// These bars say WHICH PERIOD, not how healthy it is, so they stay neutral ink: a band colour here would read as a
// health status (old TrendsTab.jsx:136-138). The values are printed beside each bar.
const PREVIOUS_FILL = "bg-muted-foreground/40";
const CURRENT_FILL = "bg-foreground/75";

/**
 * Two bars per row, the previous period over the current one, each with its value, and the movement under the label
 * (old period-over-period grouped bar chart). Plain HTML so it reflows at any width.
 */
export function ComparisonBars({ rows, previousLabel, currentLabel, label, max = 100 }: ComparisonBarsProps) {
  const pct = (value: number | undefined) => `${value === undefined ? 0 : Math.min(100, Math.max(0, (value / max) * 100))}%`;
  return (
    <div>
      <ul aria-label={label} className="space-y-3">
        {rows.map((row) => (
          <li key={row.key} className="grid grid-cols-[minmax(0,7rem)_1fr] items-center gap-x-3 sm:grid-cols-[minmax(0,11rem)_1fr]">
            <span className="min-w-0">
              <span className="block truncate text-xs font-medium" title={row.label}>{row.label}</span>
              <DeltaBadge delta={row.delta} />
            </span>
            <span className="space-y-1" aria-hidden>
              {[
                { value: row.previous, fill: PREVIOUS_FILL, text: "text-muted-foreground", name: previousLabel },
                { value: row.current, fill: CURRENT_FILL, text: "font-semibold", name: currentLabel },
              ].map((bar) => (
                <span key={bar.name} className="grid grid-cols-[1fr_3rem] items-center gap-2">
                  <span className="relative h-2.5 rounded-sm bg-muted/60" title={`${row.label} · ${bar.name}: ${formatScore(bar.value)}`}>
                    <span className={`absolute inset-y-0 left-0 rounded-sm ${bar.fill}`} style={{ width: pct(bar.value) }} />
                  </span>
                  <span className={`text-right text-xs tabular-nums ${bar.text}`}>{formatScore(bar.value)}</span>
                </span>
              ))}
            </span>
            <span className="sr-only">
              {`${previousLabel} ${formatScore(row.previous)}, ${currentLabel} ${formatScore(row.current)}.`}
            </span>
          </li>
        ))}
      </ul>
      <ul className="mt-3 flex flex-wrap gap-x-4 gap-y-1 text-xs text-muted-foreground" aria-hidden>
        <li className="inline-flex items-center gap-1.5"><span className={`h-2 w-3 rounded-[2px] ${PREVIOUS_FILL}`} />{previousLabel}</li>
        <li className="inline-flex items-center gap-1.5"><span className={`h-2 w-3 rounded-[2px] ${CURRENT_FILL}`} />{currentLabel}</li>
      </ul>
    </div>
  );
}
