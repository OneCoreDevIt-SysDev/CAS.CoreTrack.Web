import { useCallback } from "react";
import { cn } from "@shared/lib/cn";
import { BAND_CELL_CLASSES, SELECTED_COLUMN_RING, bandTone } from "@features/sfr3/lib/bands";
import { formatScore, NO_VALUE } from "@features/sfr3/lib/format";
import type { Sfr3Band } from "@features/sfr3/types";

export interface HeatmapColumn {
  key: string;
  label: string;
  /** Full label for titles and screen readers ("Jun 2026"); the short one is shown. */
  longLabel?: string;
}

export interface HeatmapCell {
  /** Absent = no score (or no row): a dash on grey. */
  score?: number | null;
  band: Sfr3Band | string;
}

export interface HeatmapRow {
  key: string;
  label: string;
  /** Cell per column key; a missing key renders as no data. */
  cells: ReadonlyMap<string, HeatmapCell>;
  /** Makes the row label a button (a drill-down). */
  onSelect?: () => void;
}

interface HeatmapGridProps {
  columns: readonly HeatmapColumn[];
  rows: readonly HeatmapRow[];
  /** The selected period: an accent label and a neutral inset ring on its cells. */
  highlightKey?: string;
  /** Accessible name of the grid, e.g. "Team average score by month". */
  label: string;
  className?: string;
}

/**
 * Rows × period columns of scores in their band tint (old HeatmapGrid): team × period, cohort member × period, or one
 * employee's health strip. Every cell prints its value, so the tint is secondary. Scrolls sideways when the periods
 * do not fit; the row labels stay put.
 */
export function HeatmapGrid({ columns, rows, highlightKey, label, className }: HeatmapGridProps) {
  // Brings the selected period into view when the grid scrolls (on a phone the newest periods start off-screen).
  const scrollRef = useCallback((node: HTMLDivElement | null) => {
    if (!node || !highlightKey) return;
    const head = Array.from(node.querySelectorAll<HTMLElement>("[data-column]")).find((el) => el.dataset.column === highlightKey);
    if (head) node.scrollLeft = Math.max(0, head.offsetLeft + head.offsetWidth + 8 - node.clientWidth);
  }, [highlightKey]);

  if (columns.length === 0 || rows.length === 0) return null;
  const template = `minmax(7.5rem, 12rem) repeat(${columns.length}, minmax(2.75rem, 1fr))`;
  // The pinned name column covers the whole row height and the gap after it, so cells scrolled under it never show
  // through. Dialogs sit on bg-popover, which has the same token value as bg-card in both themes.
  const pinned = "sticky left-0 z-10 flex min-w-0 items-center self-stretch bg-card pr-2 shadow-[0.375rem_0_0_var(--color-card)]";

  return (
    <div ref={scrollRef} className={cn("relative overflow-x-auto", className)}>
      <div role="table" aria-label={label} className="min-w-fit pr-1.5 pb-1">
        <div role="row" className="grid items-center gap-1.5" style={{ gridTemplateColumns: template }}>
          <span role="columnheader" className={pinned}><span className="sr-only">Name</span></span>
          {columns.map((col) => (
            <span
              key={col.key}
              data-column={col.key}
              role="columnheader"
              title={col.longLabel}
              aria-label={col.longLabel ?? col.label}
              className={cn(
                "text-center text-[11px] font-semibold tracking-wide uppercase",
                col.key === highlightKey ? "text-primary dark:text-sidebar-primary" : "text-muted-foreground",
              )}
            >
              {col.label}
            </span>
          ))}
        </div>
        {rows.map((row) => (
          <div key={row.key} role="row" className="mt-1.5 grid items-center gap-1.5" style={{ gridTemplateColumns: template }}>
            <span role="rowheader" className={pinned}>
              {row.onSelect ? (
                <button
                  type="button"
                  onClick={row.onSelect}
                  title={row.label}
                  className="block w-full min-w-0 truncate rounded-sm text-left text-xs font-medium outline-none hover:text-primary focus-visible:ring-2 focus-visible:ring-ring dark:hover:text-sidebar-primary"
                >
                  {row.label}
                </button>
              ) : (
                <span title={row.label} className="block min-w-0 truncate text-xs font-medium">{row.label}</span>
              )}
            </span>
            {columns.map((col) => {
              const cell = row.cells.get(col.key);
              const hasScore = cell?.score !== null && cell?.score !== undefined;
              const title = `${row.label} · ${col.longLabel ?? col.label}: ${hasScore ? formatScore(cell?.score) : "no score"}`;
              return (
                <span
                  key={col.key}
                  role="cell"
                  title={title}
                  aria-label={title}
                  className={cn(
                    "flex h-9 items-center justify-center rounded-md text-xs font-semibold tabular-nums",
                    BAND_CELL_CLASSES[bandTone(cell?.band)],
                    col.key === highlightKey && SELECTED_COLUMN_RING,
                  )}
                >
                  {hasScore ? formatScore(cell?.score) : NO_VALUE}
                </span>
              );
            })}
          </div>
        ))}
      </div>
    </div>
  );
}
