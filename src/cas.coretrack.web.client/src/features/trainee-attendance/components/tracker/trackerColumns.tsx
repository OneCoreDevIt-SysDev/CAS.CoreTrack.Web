import type { ColumnDef } from "@tanstack/react-table";
import { RowActionsMenu, type RowAction } from "@shared/coretrack/components/RowActionsMenu";
import { LevelBadge, TrackerStatusBadge } from "@features/trainee-attendance/components/EvrBadges";
import { formatScore, latestEvrText, shortDate } from "@features/trainee-attendance/lib/format";
import { TRACKER_SORT_KEYS } from "@features/trainee-attendance/lib/tracker";
import type { EvrTraineeRowDto } from "@features/trainee-attendance/types";

/** Column id → the field it sorts by (client-side; see lib/tracker.ts). */
export const trackerSortKey = (columnId: string): string | undefined => TRACKER_SORT_KEYS[columnId];

const dash = <span className="text-muted-foreground">—</span>;
const num = (value: number) => <span className="tabular-nums">{value}</span>;

/**
 * (untitled actions), EID, Trainee, Department, Date hired, Day, Status, Absences, Lates, Late min, Level, Score,
 * Latest EVR: the old TraineeTrackerTable's columns, with its two inline buttons moved into the ⋯ menu.
 */
export function trackerColumns(actionsFor: (row: EvrTraineeRowDto) => RowAction[]): ColumnDef<EvrTraineeRowDto, unknown>[] {
  return [
    {
      id: "actions",
      header: () => <span className="sr-only">Actions</span>,
      cell: ({ row }) => <RowActionsMenu label={row.original.employeeName} actions={actionsFor(row.original)} />,
    },
    { id: "eid", header: "EID", cell: ({ row }) => row.original.eid || dash },
    { id: "employeeName", header: "Trainee", cell: ({ row }) => <span className="font-medium whitespace-nowrap">{row.original.employeeName}</span> },
    { id: "departmentName", header: "Department", cell: ({ row }) => row.original.departmentName || dash },
    { id: "dateHired", header: "Date hired", cell: ({ row }) => <span className="whitespace-nowrap">{shortDate(row.original.dateHired)}</span> },
    {
      id: "dayNumber", header: "Day",
      cell: ({ row }) => <span className="whitespace-nowrap tabular-nums">{row.original.dayNumber} / {row.original.windowDays}</span>,
    },
    {
      id: "trackerStatus", header: "Status",
      cell: ({ row }) => <TrackerStatusBadge status={row.original.trackerStatus} endReason={row.original.endReason} />,
    },
    { id: "absenceCount", header: "Absences", cell: ({ row }) => num(row.original.absenceCount) },
    { id: "lateCount", header: "Lates", cell: ({ row }) => num(row.original.lateCount) },
    { id: "lateMinutesTotal", header: "Late min", cell: ({ row }) => num(row.original.lateMinutesTotal) },
    {
      id: "currentLevel", header: "Level",
      cell: ({ row }) => (row.original.hasBeenEvaluated
        ? <LevelBadge level={row.original.currentLevel} />
        : <span className="whitespace-nowrap text-muted-foreground">Not evaluated</span>),
    },
    { id: "scorePercent", header: "Score", cell: ({ row }) => <span className="whitespace-nowrap">{formatScore(row.original)}</span> },
    { id: "latestEvr", header: "Latest EVR", cell: ({ row }) => <span className="whitespace-nowrap">{latestEvrText(row.original)}</span> },
  ];
}
