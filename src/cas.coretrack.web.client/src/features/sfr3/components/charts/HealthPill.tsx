import { cn } from "@shared/lib/cn";
import { BAND_CELL_CLASSES, bandTone } from "@features/sfr3/lib/bands";
import { formatScore } from "@features/sfr3/lib/format";
import type { Sfr3Band } from "@features/sfr3/types";

interface HealthPillProps {
  score?: number | null;
  /** From the server DTO; never derived here. */
  band: Sfr3Band | string;
  /** Adds the band word ("72.3 · Yellow"). Without it the band is in the accessible name. */
  showLabel?: boolean;
  className?: string;
}

/** A score in its band's tint (old HealthPill). The number always shows, so the band never reads by colour alone. */
export function HealthPill({ score, band, showLabel = false, className }: HealthPillProps) {
  const tone = bandTone(band);
  const word = tone === "grey" ? "Grey" : band;
  return (
    <span
      className={cn(
        "inline-flex items-center gap-1 rounded-full px-2 py-0.5 text-xs font-semibold whitespace-nowrap tabular-nums",
        BAND_CELL_CLASSES[tone],
        className,
      )}
    >
      {score === null || score === undefined ? "n/a" : formatScore(score)}
      {showLabel ? <span className="font-medium opacity-80">· {word}</span> : <span className="sr-only">({word})</span>}
    </span>
  );
}
