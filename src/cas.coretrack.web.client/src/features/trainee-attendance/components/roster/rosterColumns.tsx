import type { ColumnDef } from "@tanstack/react-table";
import { shortDate } from "@features/trainee-attendance/lib/format";
import { ROSTER_SORT_KEYS, regularizationText } from "@features/trainee-attendance/lib/roster";
import type { EvrRosterRowDto } from "@features/trainee-attendance/types";

/** Column id → the field it sorts by (client-side). */
export const rosterSortKey = (columnId: string): string | undefined => ROSTER_SORT_KEYS[columnId];

const dash = <span className="text-muted-foreground">—</span>;

/**
 * EID, Name, Position, Department, Team, Date hired, Regularization date: the old RosterTable. View only, so there is
 * no row menu. Team is the Team Roster team (ADR 0011), empty when the employee is not on a team yet.
 */
export function rosterColumns(today: string): ColumnDef<EvrRosterRowDto, unknown>[] {
  return [
    { id: "eid", header: "EID", cell: ({ row }) => row.original.eid || dash },
    { id: "name", header: "Name", cell: ({ row }) => <span className="font-medium whitespace-nowrap">{row.original.name}</span> },
    { id: "position", header: "Position", cell: ({ row }) => row.original.position || dash },
    { id: "departmentName", header: "Department", cell: ({ row }) => row.original.departmentName || dash },
    {
      id: "teamName", header: "Team",
      cell: ({ row }) => row.original.teamName || <span className="text-muted-foreground italic">Unassigned</span>,
    },
    { id: "dateHired", header: "Date hired", cell: ({ row }) => <span className="whitespace-nowrap">{shortDate(row.original.dateHired)}</span> },
    {
      id: "regularizationDate", header: "Regularization date",
      cell: ({ row }) => <span className="whitespace-nowrap">{regularizationText(row.original.regularizationDate, today)}</span>,
    },
  ];
}
