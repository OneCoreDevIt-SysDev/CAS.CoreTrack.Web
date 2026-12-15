import type { ColumnDef } from "@tanstack/react-table";
import {
  SFR3_TONE_ROW_CLASSES, aggregateTone, formatAggregateMonth, formatStartOfPeriod,
} from "@shared/coretrack/lib/sfr3";
import { formatScore } from "@features/sfr3/lib/format";
import type { Sfr3AggregateRowDto, Sfr3MetricRowDto } from "@features/sfr3/types";

/**
 * The old tables' columns (PerformanceMetricSection.jsx:72-128, ScorecardAggregateSection.jsx:34-87), read-only: no row
 * menu, because an imported row is never edited or deleted (BR-SFR3-007). Name is the imported system name.
 */

const dash = <span className="text-muted-foreground">—</span>;

/** A row with no employee id: the name matched nobody (or more than one person) on the roster (BR-SFR3-004). */
function employeeIdCell(id: number | undefined) {
  if (id !== undefined) return <span className="tabular-nums">{id}</span>;
  return (
    <span className="inline-flex rounded-full border border-amber-300 bg-amber-50 px-2 py-0.5 text-xs font-medium whitespace-nowrap text-amber-900 dark:border-amber-800 dark:bg-amber-950 dark:text-amber-100">
      Unmatched
    </span>
  );
}

/** As imported, never rounded into another band (79.999 stays 79.999); a row without a score shows the dash. */
const scoreCell = (score: number | undefined) => (score === undefined ? dash : <span className="tabular-nums">{formatScore(score)}</span>);

const nameCell = (name: string) => <span className="block min-w-36 font-medium">{name}</span>;

export const METRIC_COLUMNS: ColumnDef<Sfr3MetricRowDto, unknown>[] = [
  { accessorKey: "id", header: "ID", cell: ({ row }) => <span className="tabular-nums">{row.original.id}</span> },
  { accessorKey: "employeeId", header: "Employee ID", cell: ({ row }) => employeeIdCell(row.original.employeeId) },
  { accessorKey: "systemName", header: "Name", cell: ({ row }) => nameCell(row.original.systemName) },
  {
    accessorKey: "startOfPeriod",
    header: "Start Period",
    cell: ({ row }) => <span className="whitespace-nowrap tabular-nums">{formatStartOfPeriod(row.original.startOfPeriod)}</span>,
  },
  { accessorKey: "cadence", header: "Cadence" },
  { accessorKey: "performanceScore", header: "Performance Score", cell: ({ row }) => scoreCell(row.original.performanceScore) },
  { accessorKey: "team", header: "Team", cell: ({ row }) => <span className="whitespace-nowrap">{row.original.team}</span> },
  { accessorKey: "subTeam", header: "Sub Team", cell: ({ row }) => row.original.subTeam || dash },
  {
    accessorKey: "notes",
    header: "Notes",
    // Long notes stay on a few lines; the full text is in the title.
    cell: ({ row }) => (row.original.notes ? <span className="line-clamp-2 block min-w-48 max-w-sm break-words" title={row.original.notes}>{row.original.notes}</span> : dash),
  },
];

export const AGGREGATE_COLUMNS: ColumnDef<Sfr3AggregateRowDto, unknown>[] = [
  { accessorKey: "id", header: "ID", cell: ({ row }) => <span className="tabular-nums">{row.original.id}</span> },
  { accessorKey: "employeeId", header: "Employee ID", cell: ({ row }) => employeeIdCell(row.original.employeeId) },
  { accessorKey: "systemName", header: "Name", cell: ({ row }) => nameCell(row.original.systemName) },
  { accessorKey: "month", header: "Month", cell: ({ row }) => <span className="whitespace-nowrap">{formatAggregateMonth(row.original.month)}</span> },
  { accessorKey: "team", header: "Team", cell: ({ row }) => <span className="whitespace-nowrap">{row.original.team}</span> },
  { accessorKey: "subTeam", header: "Sub-Team", cell: ({ row }) => row.original.subTeam || dash },
  // Ruling R9: the imported Color is shown here only, as text (the row tint repeats it); it never sets a band.
  { accessorKey: "color", header: "Color", cell: ({ row }) => row.original.color || dash },
  { accessorKey: "performanceScore", header: "Performance Score", cell: ({ row }) => scoreCell(row.original.performanceScore) },
  { accessorKey: "scorecardCadence", header: "Scorecard Cadence" },
];

/** The old Scorecard Aggregate row tint from its Color (ScorecardAggregateTable.jsx:40-51); unknown colours stay plain. */
export function aggregateRowClass(row: Sfr3AggregateRowDto): string | undefined {
  const tone = aggregateTone(row.color);
  return tone ? SFR3_TONE_ROW_CLASSES[tone] : undefined;
}
