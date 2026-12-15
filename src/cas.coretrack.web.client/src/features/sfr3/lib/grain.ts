/**
 * Reporting grain options and the grain-aware words the tabs print (old `constants/analytics.js` GRAINS and
 * GRAIN_COPY). Pure: no React.
 */
import type { Sfr3Grain } from "@features/sfr3/types";

export const GRAINS: readonly { value: Sfr3Grain; label: string }[] = [
  { value: "Month", label: "Month" },
  { value: "Quarter", label: "Quarter" },
  { value: "Year", label: "Year" },
];

export const DEFAULT_GRAIN: Sfr3Grain = "Month";

export interface GrainCopy {
  noun: string;
  plural: string;
  /** Column heading for a delta: MoM / QoQ / YoY. */
  deltaAbbr: string;
  deltaLong: string;
  /** "previous month" when there is no previous period with data. */
  previous: string;
  /** Months in one period (old `monthsPerPeriod`): 1, 3 or 12, as the server's `Sfr3CoverageDto.MonthsInPeriod`. */
  monthsPerPeriod: number;
}

const COPY: Record<Sfr3Grain, GrainCopy> = {
  Month: { noun: "month", plural: "months", deltaAbbr: "MoM", deltaLong: "Month-over-month", previous: "previous month", monthsPerPeriod: 1 },
  Quarter: { noun: "quarter", plural: "quarters", deltaAbbr: "QoQ", deltaLong: "Quarter-over-quarter", previous: "previous quarter", monthsPerPeriod: 3 },
  Year: { noun: "year", plural: "years", deltaAbbr: "YoY", deltaLong: "Year-over-year", previous: "previous year", monthsPerPeriod: 12 },
};

/**
 * The words for a grain; an unknown value reads as Month.
 *
 * @example
 * grainCopy("Quarter").deltaAbbr // → "QoQ"
 */
export function grainCopy(grain: string | null | undefined): GrainCopy {
  return COPY[grain as Sfr3Grain] ?? COPY.Month;
}

/**
 * A grain from the URL or a select, or null.
 *
 * @example
 * parseGrain("Year")  // → "Year"
 * parseGrain("week")  // → null
 */
export function parseGrain(value: string | null | undefined): Sfr3Grain | null {
  return GRAINS.find((g) => g.value === value)?.value ?? null;
}
