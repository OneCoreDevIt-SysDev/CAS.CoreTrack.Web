import { Select, SelectContent, SelectItem, SelectTrigger, SelectValue } from "@shared/components/ui/select";
import { GRAINS, grainCopy, parseGrain } from "@features/sfr3/lib/grain";
import { periodsNewestFirst } from "@features/sfr3/lib/period";
import type { Sfr3CoverageDto, Sfr3Grain, Sfr3PeriodOptionDto } from "@features/sfr3/types";

interface PeriodFilterProps {
  grain: Sfr3Grain;
  onGrainChange: (grain: Sfr3Grain) => void;
  /** The server's periods at this grain, oldest first. */
  periods: readonly Sfr3PeriodOptionDto[];
  /** The period the server answered for. */
  period?: string;
  onPeriodChange: (period: string) => void;
  /** The selected period's coverage; its note shows when the period is partial. */
  coverage?: Sfr3CoverageDto;
  disabled?: boolean;
}

/**
 * The reporting period (prototype §2): grain and period dropdowns, short and side by side, right-aligned in the
 * header, with the partial-period note ("1 of 3 months") underneath; on phones the group and the note sit left.
 */
export function PeriodFilter({ grain, onGrainChange, periods, period, onPeriodChange, coverage, disabled }: PeriodFilterProps) {
  const note = coverage?.isPartial && coverage.note ? `Partial ${grainCopy(grain).noun}: ${coverage.note}` : null;
  return (
    <div role="group" aria-label="Reporting period" className="flex shrink-0 flex-col items-start gap-1 sm:items-end">
      <div className="flex items-center gap-2">
        <Select value={grain} onValueChange={(value) => { const next = parseGrain(value); if (next) onGrainChange(next); }} disabled={disabled}>
          <SelectTrigger className="w-28" aria-label="Reporting grain">
            <SelectValue />
          </SelectTrigger>
          <SelectContent>
            {GRAINS.map((g) => <SelectItem key={g.value} value={g.value}>{g.label}</SelectItem>)}
          </SelectContent>
        </Select>
        <Select value={period ?? ""} onValueChange={onPeriodChange} disabled={disabled || periods.length === 0}>
          <SelectTrigger className="w-32" aria-label="Reporting period">
            <SelectValue placeholder="Period" />
          </SelectTrigger>
          <SelectContent>
            {periodsNewestFirst(periods).map((p) => <SelectItem key={p.key} value={p.key}>{p.label}</SelectItem>)}
          </SelectContent>
        </Select>
      </div>
      {note ? <p className="text-xs text-muted-foreground" aria-live="polite">{note}</p> : null}
    </div>
  );
}
