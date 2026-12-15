import { cn } from "@shared/lib/cn";
import { BAND_FILL_CLASSES, BANDS, bandTone } from "@features/sfr3/lib/bands";
import type { Sfr3Band } from "@features/sfr3/types";
import { BandLegend } from "@features/sfr3/components/charts/BandLegend";

export interface StackedColumn {
  key: string;
  /** Axis label ("Jun"). */
  label: string;
  longLabel?: string;
  /** Count per band (headcounts, never person-months). */
  counts: Readonly<Record<Sfr3Band, number>>;
}

interface StackedColumnsProps {
  columns: readonly StackedColumn[];
  /** Accessible name, e.g. "Members by health band per month". */
  label: string;
  /** The selected period: its axis label is bold. */
  highlightKey?: string;
  /** Plot height in pixels. */
  height?: number;
  className?: string;
}

/**
 * One stacked column per period, a segment per band (old "Members by health band" stacked bar). Plain HTML: each
 * column says its counts in its title and to screen readers; the legend names the bands.
 */
export function StackedColumns({ columns, label, highlightKey, height = 180, className }: StackedColumnsProps) {
  const totals = columns.map((c) => BANDS.reduce((sum, b) => sum + c.counts[b], 0));
  const max = Math.max(1, ...totals);

  return (
    <div className={className}>
      <div className="overflow-x-auto">
        <ul aria-label={label} className="flex min-w-fit items-end gap-1.5" style={{ height: height + 40 }}>
          {columns.map((col, i) => {
            const summary = `${col.longLabel ?? col.label}: ${BANDS.map((b) => `${b} ${col.counts[b]}`).join(", ")}`;
            return (
              <li key={col.key} className="flex h-full min-w-8 flex-1 flex-col items-center justify-end gap-1" title={summary}>
                <span className="sr-only">{summary}</span>
                <span className="text-[10px] font-medium text-muted-foreground tabular-nums" aria-hidden>{totals[i] || ""}</span>
                <span
                  aria-hidden
                  className="flex w-full max-w-10 flex-col-reverse gap-px overflow-hidden rounded-sm"
                  style={{ height: `${(totals[i] / max) * height}px` }}
                >
                  {BANDS.filter((b) => col.counts[b] > 0).map((b) => (
                    <span key={b} className={BAND_FILL_CLASSES[bandTone(b)]} style={{ flexGrow: col.counts[b], flexBasis: 0 }} />
                  ))}
                </span>
                <span aria-hidden className={cn("text-[10px] text-muted-foreground", col.key === highlightKey && "font-semibold text-foreground")}>
                  {col.label}
                </span>
              </li>
            );
          })}
        </ul>
      </div>
      <BandLegend className="mt-2" />
    </div>
  );
}
