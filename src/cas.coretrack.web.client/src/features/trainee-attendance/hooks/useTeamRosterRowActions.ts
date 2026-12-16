import { IconPencil, IconTrash, IconUserMinus, IconUserPlus } from "@tabler/icons-react";
import type { RowAction } from "@shared/coretrack/components/RowActionsMenu";
import { EVR_PERMISSIONS } from "@features/trainee-attendance/lib/permissions";
import { isAssigned } from "@features/trainee-attendance/lib/teamRoster";
import type { EvrEmployeeRosterDto, EvrRosterTeamDto } from "@features/trainee-attendance/types";

interface TeamRosterRowHandlers {
  /** evr.roster in a writable view (useRosterAccess().canWrite). */
  canWrite: boolean;
  onAssign: (row: EvrEmployeeRosterDto) => void;
  onRemove: (row: EvrEmployeeRosterDto) => void;
  onEditTeam: (team: EvrRosterTeamDto) => void;
  onDeleteTeam: (team: EvrRosterTeamDto) => void;
}

/**
 * The Team Roster's row menus (prototype §2). Employees: Edit Assignment | Remove from Team for an assigned employee,
 * Assign to Team for an unassigned one. Teams: Edit Team | Delete Team. Every action is an evr.roster write, so a
 * read-only view (an Admin preview) shows none. Remove and Delete open their own confirmation, which also shows the
 * server's refusal (BR-EVR-007: a team with members is not deleted).
 */
export function useTeamRosterRowActions({ canWrite, onAssign, onRemove, onEditTeam, onDeleteTeam }: TeamRosterRowHandlers) {
  const permission = EVR_PERMISSIONS.roster;

  const employeeActions = (row: EvrEmployeeRosterDto): RowAction[] => [
    { id: "assign", label: "Assign to Team", icon: IconUserPlus, permission, when: canWrite && !isAssigned(row), onSelect: () => onAssign(row) },
    { id: "edit", label: "Edit Assignment", icon: IconPencil, permission, when: canWrite && isAssigned(row), onSelect: () => onAssign(row) },
    {
      id: "remove", label: "Remove from Team", icon: IconUserMinus, destructive: true, opensDialog: true, permission,
      when: canWrite && isAssigned(row), onSelect: () => onRemove(row),
    },
  ];

  const teamActions = (team: EvrRosterTeamDto): RowAction[] => [
    { id: "edit", label: "Edit Team", icon: IconPencil, permission, when: canWrite, onSelect: () => onEditTeam(team) },
    {
      id: "delete", label: "Delete Team", icon: IconTrash, destructive: true, opensDialog: true, permission,
      when: canWrite, onSelect: () => onDeleteTeam(team),
    },
  ];

  return { employeeActions, teamActions };
}
