import type { ColumnDef } from "@tanstack/react-table";
import { RowActionsMenu, type RowAction } from "@shared/coretrack/components/RowActionsMenu";
import { StatusBadge } from "@shared/coretrack/components/StatusBadge";
import { EMPLOYEE_SORT_KEYS, TEAM_SORT_KEYS } from "@features/trainee-attendance/lib/teamRoster";
import type { EvrEmployeeRosterDto, EvrRosterTeamDto } from "@features/trainee-attendance/types";

export const employeeSortKey = (columnId: string): string | undefined => EMPLOYEE_SORT_KEYS[columnId];
export const teamSortKey = (columnId: string): string | undefined => TEAM_SORT_KEYS[columnId];

const dash = <span className="text-muted-foreground">—</span>;
const menuColumn = <T,>(labelOf: (row: T) => string, actionsFor: (row: T) => RowAction[]): ColumnDef<T, unknown> => ({
  id: "actions",
  header: () => <span className="sr-only">Actions</span>,
  cell: ({ row }) => <RowActionsMenu label={labelOf(row.original)} actions={actionsFor(row.original)} />,
});

/** Who reaches the employee: their own lead, else the team's default lead (marked so). */
function leadCell(row: EvrEmployeeRosterDto) {
  if (row.teamLeadName || row.teamLeadId) return <span className="whitespace-nowrap">{row.teamLeadName ?? `Employee #${row.teamLeadId}`}</span>;
  if (!row.effectiveTeamLeadName) return dash;
  return (
    <span className="whitespace-nowrap">
      {row.effectiveTeamLeadName} <span className="text-xs text-muted-foreground">(team default)</span>
    </span>
  );
}

/** (untitled actions), Employee, Position, Department, Team, Team Lead: the old EmployeeRostersTable. */
export function employeeColumns(actionsFor: (row: EvrEmployeeRosterDto) => RowAction[]): ColumnDef<EvrEmployeeRosterDto, unknown>[] {
  return [
    menuColumn((row) => row.employeeName || `Employee #${row.employeeId}`, actionsFor),
    {
      id: "employeeName", header: "Employee",
      cell: ({ row }) => (
        <span className="flex items-center gap-2 whitespace-nowrap">
          <span className="font-medium">{row.original.employeeName || `Employee #${row.original.employeeId}`}</span>
          {/* Still assigned, but HRIS no longer has them active: shown so the assignment can be fixed. */}
          {row.original.isActiveEmployee ? null : <StatusBadge status="Not active in HRIS" tone="warning" />}
        </span>
      ),
    },
    { id: "position", header: "Position", cell: ({ row }) => row.original.position || dash },
    { id: "departmentName", header: "Department", cell: ({ row }) => row.original.departmentName || dash },
    {
      id: "teamName", header: "Team",
      cell: ({ row }) => row.original.teamName || <span className="text-muted-foreground italic">Unassigned</span>,
    },
    { id: "teamLeadName", header: "Team Lead", cell: ({ row }) => leadCell(row.original) },
  ];
}

/** (untitled actions), Team, Department, Default Team Lead, Members: the old RosterTeamsTable. */
export function teamColumns(actionsFor: (team: EvrRosterTeamDto) => RowAction[]): ColumnDef<EvrRosterTeamDto, unknown>[] {
  return [
    menuColumn((team) => team.teamName, actionsFor),
    { id: "teamName", header: "Team", cell: ({ row }) => <span className="font-medium whitespace-nowrap">{row.original.teamName}</span> },
    { id: "departmentName", header: "Department", cell: ({ row }) => row.original.departmentName || dash },
    {
      id: "defaultTeamLeadName", header: "Default Team Lead",
      cell: ({ row }) => row.original.defaultTeamLeadName
        || (row.original.defaultTeamLeadId ? `Employee #${row.original.defaultTeamLeadId}` : dash),
    },
    { id: "memberCount", header: "Members", cell: ({ row }) => <span className="tabular-nums">{row.original.memberCount}</span> },
  ];
}
