import { cn } from "@shared/lib/cn";
import { BAND_FILL_CLASSES, BANDS, bandTone } from "@features/sfr3/lib/bands";
import { percentOf } from "@features/sfr3/lib/format";
import type { Sfr3Band, Sfr3HealthMixDto } from "@features/sfr3/types";
import { BandLegend } from "@features/sfr3/components/charts/BandLegend";

type MixCounts = Pick<Sfr3HealthMixDto, "members" | "green" | "yellow" | "red" | "grey">;

const COUNT: Record<Sfr3Band, (mix: MixCounts) => number> = {
  Green: (m) => m.green,
  Yellow: (m) => m.yellow,
  Red: (m) => m.red,
  Grey: (m) => m.grey,
};

interface RagBarProps {
  /** The server's mix (people by band). */
  mix: MixCounts | undefined;
  /** Bar thickness, e.g. "h-2" or "h-6". */
  heightClassName?: string;
  showLegend?: boolean;
  className?: string;
}

/** The segmented health mix (old RagBar): one segment per band in proportion, with a legend of shares. */
export function RagBar({ mix, heightClassName = "h-5", showLegend = true, className }: RagBarProps) {
  const total = mix?.members ?? 0;
  const segments = BANDS.map((band) => ({ band, count: mix ? COUNT[band](mix) : 0 })).filter((s) => s.count > 0);
  const summary = BANDS.map((band) => `${band} ${mix ? COUNT[band](mix) : 0}`).join(", ");

  return (
    <div className={className}>
      <div role="img" aria-label={`Health mix of ${total}: ${summary}`} className={cn("flex w-full gap-0.5 overflow-hidden rounded-md", heightClassName)}>
        {segments.length > 0 ? (
          segments.map(({ band, count }) => (
            <div
              key={band}
              className={cn("rounded-[3px]", BAND_FILL_CLASSES[bandTone(band)])}
              style={{ width: `${(count / total) * 100}%` }}
              title={`${band}: ${count} (${percentOf(count, total)}%)`}
            />
          ))
        ) : (
          <div className="w-full rounded-[3px] bg-muted" />
        )}
      </div>
      {showLegend ? <BandLegend className="mt-2" valueFor={(band) => `${percentOf(mix ? COUNT[band](mix) : 0, total)}%`} /> : null}
    </div>
  );
}
