/**
 * Band presentation for the SFR3 dashboard. The band itself always comes from the server DTO (BR-SFR3-002); nothing
 * here decides one. Colours are the repo's SFR3 tone family (`SFR3_TONE_ROW_CLASSES` in shared/coretrack/lib/sfr3.ts,
 * and the status tones in shared/coretrack/lib/status.ts): Tailwind emerald / amber, the `destructive` token for Red
 * and `muted` for Grey, each pair chosen to clear WCAG AA in light and dark. Every coloured mark also carries text
 * (the score, the band word or a count), so nothing reads by colour alone.
 *
 * Pure: no React.
 */
import type { Sfr3Tone } from "@shared/coretrack/lib/sfr3";
import type { Sfr3Band } from "@features/sfr3/types";

/**
 * The band boundaries, as `Sfr3Bands.GreenFrom` / `YellowFrom` on the server (BR-SFR3-002). For the Guide's WORDS
 * only, so its copy reads from one place: nothing on the client compares a score with them.
 */
export const BAND_THRESHOLDS = { green: 80, yellow: 60 } as const;

/** Fixed display order (old `BANDS`). */
export const BANDS: readonly Sfr3Band[] = ["Green", "Yellow", "Red", "Grey"];

/**
 * The shared tone of a band; anything unknown is grey.
 *
 * @example
 * bandTone("Red")    // → "red"
 * bandTone("Purple") // → "grey"
 */
export function bandTone(band: string | null | undefined): Sfr3Tone {
  switch (band) {
    case "Green": return "green";
    case "Yellow": return "yellow";
    case "Red": return "red";
    default: return "grey";
  }
}

/** Tinted surface + text: heatmap cells and health pills (AA in both modes). */
export const BAND_CELL_CLASSES: Record<Sfr3Tone, string> = {
  green: "bg-emerald-50 text-emerald-800 dark:bg-emerald-950/60 dark:text-emerald-300",
  yellow: "bg-amber-50 text-amber-800 dark:bg-amber-950/60 dark:text-amber-300",
  red: "bg-destructive/10 text-destructive dark:bg-destructive/20",
  grey: "bg-muted text-muted-foreground",
};

/** Band-coloured text on a card surface: big figures, streak counts, delta badges. */
export const BAND_TEXT_CLASSES: Record<Sfr3Tone, string> = {
  green: "text-emerald-700 dark:text-emerald-400",
  yellow: "text-amber-700 dark:text-amber-400",
  red: "text-destructive",
  grey: "text-muted-foreground",
};

/** Solid fills for areas (mix bar segments, ranking bars, stacked columns); each sits beside its printed figure. */
export const BAND_FILL_CLASSES: Record<Sfr3Tone, string> = {
  green: "bg-emerald-600 dark:bg-emerald-500",
  yellow: "bg-amber-500 dark:bg-amber-400",
  red: "bg-destructive",
  grey: "bg-muted-foreground/50",
};

/** SVG marks (points, scatter dots): `fill` follows the band. */
export const BAND_SVG_FILL_CLASSES: Record<Sfr3Tone, string> = {
  green: "fill-emerald-600 dark:fill-emerald-400",
  yellow: "fill-amber-500 dark:fill-amber-400",
  red: "fill-destructive",
  grey: "fill-muted-foreground",
};


/** The selected period's column: a NEUTRAL inset ring, never red (a red outline on a health grid reads as "bad"). */
export const SELECTED_COLUMN_RING = "ring-2 ring-inset ring-foreground/30";
