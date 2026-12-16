import { IconPlus } from "@tabler/icons-react";
import { PageHeader } from "@shared/components/common/PageHeader";
import { Button } from "@shared/components/ui/button";
import { AssignmentDialog } from "@features/trainee-attendance/components/dialogs/AssignmentDialog";
import { DeleteTeamDialog, RemoveFromTeamDialog } from "@features/trainee-attendance/components/dialogs/RosterRemoveDialogs";
import { RosterTeamDialog } from "@features/trainee-attendance/components/dialogs/RosterTeamDialog";
import { RosterAccessNotice } from "@features/trainee-attendance/components/roster/RosterAccessNotice";
import { TeamRosterTabs } from "@features/trainee-attendance/components/team-roster/TeamRosterTabs";
import { useTeamRosterPage } from "@features/trainee-attendance/hooks/useTeamRosterPage";
import { useTeamRosterRowActions } from "@features/trainee-attendance/hooks/useTeamRosterRowActions";

/**
 * Team Roster (prototype §2): each employee's team and team lead, and the teams themselves. These rows decide who
 * reaches whom in every module (ADR 0011). Tabs Employees (Edit Assignment | Remove from Team, or Assign to Team) and
 * Teams (Edit Team | Delete Team), and New team. Guarded by evr.roster (Admin, OM, BPM; ruling R27); the server also
 * requires reach All. Nothing is deleted outright: removing and deleting are soft on the server.
 */
export default function TeamRosterPage() {
  const page = useTeamRosterPage();
  const { employeeActions, teamActions } = useTeamRosterRowActions({
    canWrite: page.access.canWrite,
    onAssign: page.setAssigning,
    onRemove: page.setRemoving,
    onEditTeam: page.setEditingTeam,
    onDeleteTeam: page.setDeletingTeam,
  });

  return (
    <div className="min-w-0 space-y-6">
      <PageHeader
        title="Team Roster"
        description="Each employee's team and team lead. The team lead reaches the employee's records in every module."
        action={
          page.access.canWrite ? (
            <Button onClick={() => { page.setTab("teams"); page.setEditingTeam(null); }}><IconPlus aria-hidden />New team</Button>
          ) : null
        }
      />

      <RosterAccessNotice access={page.access} />
      {page.access.denied ? null : <TeamRosterTabs page={page} employeeActions={employeeActions} teamActions={teamActions} />}

      {page.assigning ? (
        <AssignmentDialog row={page.assigning} teams={page.teams.all} onClose={() => page.setAssigning(null)} />
      ) : null}
      <RemoveFromTeamDialog row={page.removing} onClose={() => page.setRemoving(null)} />
      {page.editingTeam !== undefined ? (
        <RosterTeamDialog team={page.editingTeam} onClose={() => page.setEditingTeam(undefined)} />
      ) : null}
      <DeleteTeamDialog team={page.deletingTeam} onClose={() => page.setDeletingTeam(null)} />
    </div>
  );
}
