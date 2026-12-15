import { cn } from "@shared/lib/cn";
import { BAND_FILL_CLASSES, BANDS, bandTone } from "@features/sfr3/lib/bands";
import type { Sfr3Band } from "@features/sfr3/types";

interface BandLegendProps {
  /** Text after each band word, e.g. a count or a share; omit for the plain key. */
  valueFor?: (band: Sfr3Band) => string;
  bands?: readonly Sfr3Band[];
  className?: string;
}

/** The colour key under a chart: a swatch and the band word (and its figure), so colour is never the only cue. */
export function BandLegend({ valueFor, bands = BANDS, className }: BandLegendProps) {
  return (
    <ul className={cn("flex flex-wrap gap-x-4 gap-y-1 text-xs text-muted-foreground", className)}>
      {bands.map((band) => (
        <li key={band} className="inline-flex items-center gap-1.5">
          <span aria-hidden className={cn("size-2 rounded-[2px]", BAND_FILL_CLASSES[bandTone(band)])} />
          {band}{valueFor ? ` ${valueFor(band)}` : ""}
        </li>
      ))}
    </ul>
  );
}
