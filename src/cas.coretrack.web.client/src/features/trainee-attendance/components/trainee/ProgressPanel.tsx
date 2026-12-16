import type { ReactNode } from "react";
import { cn } from "@shared/lib/cn";
import { dayOfWindow, formatScore, shortDate } from "@features/trainee-attendance/lib/format";
import type { EvrRuleLevelDto, EvrTraineeDetailDto } from "@features/trainee-attendance/types";

/** A thin progress bar; the label carries the value. */
function Bar({ value, label, tone = "default" }: { value: number; label: string; tone?: "default" | "warning" }) {
  const percent = Math.max(0, Math.min(100, Math.round(value)));
  return (
    <div role="progressbar" aria-label={label} aria-valuemin={0} aria-valuemax={100} aria-valuenow={percent} className="h-2 overflow-hidden rounded-full bg-muted">
      <div className={cn("h-full rounded-full", tone === "warning" ? "bg-amber-500" : "bg-foreground/70")} style={{ width: `${percent}%` }} />
    </div>
  );
}

function Tile({ children }: { children: ReactNode }) {
  return <div className="flex min-w-0 flex-col gap-1.5 rounded-xl bg-card p-4 ring-1 ring-foreground/10">{children}</div>;
}

interface CounterProps {
  label: string;
  value: number;
  /** The next level's bound, null at the highest level. */
  nextBound: number | null | undefined;
  /** Late minutes reach the level when they go PAST the bound. */
  exclusive?: boolean;
  unit?: string;
  /** Off when no level has a bound for this counter. */
  enabled: boolean;
}

/** One counter against its next level threshold (old CounterProgress). */
function Counter({ label, value, nextBound, exclusive = false, unit = "", enabled }: CounterProps) {
  if (!enabled) {
    return (
      <Tile>
        <span className="flex justify-between gap-2 text-sm"><span className="font-medium">{label}</span><span className="text-muted-foreground">Counter off</span></span>
      </Tile>
    );
  }
  const atMax = nextBound === null || nextBound === undefined;
  const target = atMax ? Math.max(value, 1) : exclusive ? nextBound + 1 : nextBound;
  const hint = atMax ? "Highest level reached" : exclusive ? `Next level above ${nextBound}${unit}` : `Next level at ${nextBound}${unit}`;
  return (
    <Tile>
      <span className="flex justify-between gap-2 text-sm">
        <span className="font-medium">{label}</span>
        <span className="font-semibold tabular-nums">{value}{unit}</span>
      </span>
      <Bar value={atMax ? 100 : (value / target) * 100} label={`${label}: ${value}${unit}. ${hint}`} />
      <span className="text-xs text-muted-foreground">{hint}</span>
    </Tile>
  );
}

const counterOn = (levels: readonly EvrRuleLevelDto[], key: "minAbsences" | "minLateCount" | "minLateMinutesExclusive") =>
  levels.some((level) => level[key] !== null && level[key] !== undefined);

/**
 * Where the trainee is in the window, then the three counters against their next level and the attendance score (old
 * TraineeDetail summary row).
 */
export function ProgressPanel({ detail }: { detail: EvrTraineeDetailDto }) {
  const t = detail.trainee;
  const where = dayOfWindow(t);
  return (
    <section aria-label="Progress and counters" className="space-y-4">
      <div className="space-y-1.5 rounded-xl bg-card p-4 ring-1 ring-foreground/10">
        <div className="flex flex-wrap items-center justify-between gap-2 text-sm">
          <span className="font-medium">{where}</span>
          <span className="text-muted-foreground">{shortDate(t.windowStart)} – {shortDate(t.periodEndDate ?? t.windowEnd)}</span>
        </div>
        <Bar value={(t.dayNumber / Math.max(t.windowDays, 1)) * 100} label={where} tone={t.trackerStatus === "Finalising" ? "warning" : "default"} />
      </div>
      <div className="grid gap-3 sm:grid-cols-2 xl:grid-cols-4">
        <Counter label="Absences" value={t.absenceCount} nextBound={detail.nextAbsenceBound} enabled={counterOn(detail.levels, "minAbsences")} />
        <Counter label="Tardiness" value={t.lateCount} nextBound={detail.nextLateCountBound} enabled={counterOn(detail.levels, "minLateCount")} />
        <Counter
          label="Late time" value={t.lateMinutesTotal} nextBound={detail.nextLateMinutesBound} exclusive unit=" min"
          enabled={counterOn(detail.levels, "minLateMinutesExclusive")}
        />
        <Tile>
          <span className="text-sm font-medium">Attendance score</span>
          <span className="text-xl font-semibold">{formatScore(t)}</span>
          <span className="text-xs text-muted-foreground">
            {t.evaluatedThroughDate ? `Evaluated through ${shortDate(t.evaluatedThroughDate)}` : "Not evaluated yet"}
          </span>
        </Tile>
      </div>
    </section>
  );
}
