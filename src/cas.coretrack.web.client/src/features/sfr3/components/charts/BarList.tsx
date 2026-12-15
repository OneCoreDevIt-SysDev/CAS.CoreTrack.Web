import { cn } from "@shared/lib/cn";
import { BAND_FILL_CLASSES, bandTone } from "@features/sfr3/lib/bands";
import { formatScore } from "@features/sfr3/lib/format";
import type { Sfr3Band } from "@features/sfr3/types";

export interface BarItem {
  key: string;
  label: string;
  value: number;
  /** The server's band for the bar's colour. */
  band: Sfr3Band | string;
}

interface BarListProps {
  items: readonly BarItem[];
  /** Accessible name, e.g. "Average score by team". */
  label: string;
  /** Scale maximum; scores are 0–100. */
  max?: number;
  /** A dashed reference line across every bar (the organisation average). */
  reference?: { value: number; label: string };
  className?: string;
}

/**
 * Horizontal bars with the value printed at the end (old team-ranking bar chart): label | bar | value. Plain HTML so
 * it reflows at any width; the dashed reference sits at the same x in every row.
 */
export function BarList({ items, label, max = 100, reference, className }: BarListProps) {
  const pct = (value: number) => `${Math.min(100, Math.max(0, (value / max) * 100))}%`;
  return (
    <ul aria-label={label} className={cn("space-y-1.5", className)}>
      {items.map((item) => (
        <li key={item.key} className="grid grid-cols-[minmax(0,8rem)_1fr_3rem] items-center gap-2 sm:grid-cols-[minmax(0,11rem)_1fr_3.5rem]">
          <span className="truncate text-xs font-medium" title={item.label}>{item.label}</span>
          <span className="relative h-5 rounded-sm bg-muted/60">
            <span
              className={cn("absolute inset-y-0 left-0 rounded-sm", BAND_FILL_CLASSES[bandTone(item.band)])}
              style={{ width: pct(item.value) }}
              title={`${item.label}: ${formatScore(item.value)} (${item.band})`}
            />
            {reference ? (
              <span aria-hidden className="absolute -inset-y-1 border-l border-dashed border-foreground/60" style={{ left: pct(reference.value) }} />
            ) : null}
          </span>
          <span className="text-right text-xs font-semibold tabular-nums">
            {formatScore(item.value)}<span className="sr-only"> ({item.band})</span>
          </span>
        </li>
      ))}
    </ul>
  );
}
