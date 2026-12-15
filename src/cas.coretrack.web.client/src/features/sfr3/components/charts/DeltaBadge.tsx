import { cn } from "@shared/lib/cn";
import { BAND_TEXT_CLASSES } from "@features/sfr3/lib/bands";
import { NO_VALUE } from "@features/sfr3/lib/format";

interface DeltaBadgeProps {
  /** As sent (1 decimal); absent = no basis to compare. */
  delta?: number | null;
  /** E.g. " MoM" or " pts". */
  suffix?: string;
  className?: string;
}

/** A signed movement (old DeltaBadge): up in green, down in red, flat or none muted; the arrow has a spoken word. */
export function DeltaBadge({ delta, suffix = "", className }: DeltaBadgeProps) {
  if (delta === null || delta === undefined) {
    return (
      <span className={cn("text-xs font-medium text-muted-foreground", className)}>
        {NO_VALUE}<span className="sr-only"> no comparison</span>
      </span>
    );
  }
  const up = delta > 0;
  const flat = delta === 0;
  return (
    <span
      className={cn(
        "inline-flex items-center gap-0.5 text-xs font-semibold whitespace-nowrap tabular-nums",
        flat ? "text-muted-foreground" : up ? BAND_TEXT_CLASSES.green : BAND_TEXT_CLASSES.red,
        className,
      )}
    >
      <span aria-hidden>{flat ? "–" : up ? "▲" : "▼"}</span>
      <span className="sr-only">{flat ? "no change" : up ? "up" : "down"}</span>
      {Math.abs(delta).toFixed(1)}
      {suffix}
    </span>
  );
}
