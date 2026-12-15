import { Button } from "@shared/components/ui/button";
import { Input } from "@shared/components/ui/input";
import {
  Select, SelectContent, SelectItem, SelectTrigger, SelectValue,
} from "@shared/components/ui/select";
import type { Sfr3RowTable } from "@features/sfr3/hooks/useSfr3RowTable";
import { CADENCE_OPTIONS, MONTH_OPTIONS, hasRowFilters, yearOptions } from "@features/sfr3/lib/dataTabs";

/** Radix Select cannot hold "", so "no filter" is this sentinel (as ScorecardFilters). */
const ALL = "__all";
const toFilter = (value: string) => (value === ALL ? "" : value);

function ClearButton({ rows }: { rows: Sfr3RowTable }) {
  return hasRowFilters(rows.filters) ? (
    <Button type="button" variant="ghost" size="sm" onClick={rows.clearFilters}>Clear filters</Button>
  ) : null;
}

/** Performance Metrics (old Sfr3DashboardTable.jsx:262-283): a Start Period date and Cadence (All, Weekly, Monthly). */
export function MetricFilters({ rows }: { rows: Sfr3RowTable }) {
  return (
    <>
      <Input
        type="date" className="w-40" aria-label="Start Period" title="Start Period"
        value={rows.filters.date} onChange={(event) => rows.changeFilters({ date: event.target.value })}
      />
      <Select value={rows.filters.cadence || ALL} onValueChange={(value) => rows.changeFilters({ cadence: toFilter(value) })}>
        <SelectTrigger className="w-36" aria-label="Cadence">
          <SelectValue placeholder="Select Cadence" />
        </SelectTrigger>
        <SelectContent>
          <SelectItem value={ALL}>All cadences</SelectItem>
          {CADENCE_OPTIONS.map((cadence) => <SelectItem key={cadence} value={cadence}>{cadence}</SelectItem>)}
        </SelectContent>
      </Select>
      <ClearButton rows={rows} />
    </>
  );
}

/**
 * Scorecard Aggregate (old ScorecardAggregateTable.jsx:104-145): Month and Year (the old one needed both; a year alone
 * now filters that year, a month alone waits for its year). The old
 * "Pick specific date" mode is left out: a Month is always the first of its month, so any other day found nothing.
 */
export function AggregateFilters({ rows }: { rows: Sfr3RowTable }) {
  const years = yearOptions(new Date().getFullYear());
  return (
    <>
      <Select value={rows.filters.month || ALL} onValueChange={(value) => rows.changeFilters({ month: toFilter(value) })}>
        <SelectTrigger className="w-36" aria-label="Month">
          <SelectValue placeholder="Select Month" />
        </SelectTrigger>
        <SelectContent>
          <SelectItem value={ALL}>Any month</SelectItem>
          {MONTH_OPTIONS.map((month) => <SelectItem key={month.value} value={month.value}>{month.label}</SelectItem>)}
        </SelectContent>
      </Select>
      <Select value={rows.filters.year || ALL} onValueChange={(value) => rows.changeFilters({ year: toFilter(value) })}>
        <SelectTrigger className="w-28" aria-label="Year">
          <SelectValue placeholder="Year" />
        </SelectTrigger>
        <SelectContent>
          <SelectItem value={ALL}>Any year</SelectItem>
          {years.map((year) => <SelectItem key={year} value={year}>{year}</SelectItem>)}
        </SelectContent>
      </Select>
      {rows.filters.month !== "" && rows.filters.year === "" ? <span className="text-xs text-muted-foreground">Choose a year too.</span> : null}
      <ClearButton rows={rows} />
    </>
  );
}
