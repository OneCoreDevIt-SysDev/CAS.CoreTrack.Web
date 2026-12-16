import { DataTable } from "@shared/components/common/DataTable";
import { PageHeader } from "@shared/components/common/PageHeader";
import { LoadError } from "@features/scorecards/components/LoadError";
import { TeamDialogsHost } from "@features/trainee-attendance/components/dialogs/TeamDialogs";
import { SelectToggle } from "@features/trainee-attendance/components/reports/BulkBar";
import { teamColumns, teamSortKey } from "@features/trainee-attendance/components/team/teamColumns";
import { TeamBulkBar, TeamFilters, TeamTiles } from "@features/trainee-attendance/components/team/TeamToolbar";
import { useTeamReportsPage } from "@features/trainee-attendance/hooks/useTeamReportsPage";

/**
 * Team Violation Reports (prototype §2; old TeamViolationReports.jsx): the EVRs of the trainees in the caller's team
 * reach. Quick-view tiles, the status filter, selection mode with the floating bar (Sign as head (n), Cancel (n)), and
 * the row menu View EVR Detail, Sign as Immediate Head, Open Memo | Cancel EVR. Guarded by evr.team; the server scopes
 * the rows (ADR 0011: the Team Roster's effective lead) and decides every action (403 / 404 / 409, its text shown).
 */
export default function TeamViolationReportsPage() {
  const page = useTeamReportsPage();
  const { table, reports, selection, dialogs } = page;
  const selecting = page.canSelect && selection.selecting;

  return (
    <div className="min-w-0 space-y-6 pb-20">
      <PageHeader
        title="Team Violation Reports"
        description="Attendance EVRs of the trainees on your team: sign the ones waiting for you as immediate head, open memos, or cancel issued EVRs."
        action={page.canSelect ? <SelectToggle selection={selection} /> : null}
      />

      {reports.isError ? <LoadError error={reports.error} what="the team's EVRs" onRetry={() => void reports.refetch()} /> : null}

      <TeamTiles rows={page.rows} view={page.view} onView={page.changeView} canSign={page.canSign} isLoading={reports.isLoading} />

      <DataTable
        columns={teamColumns({ actionsFor: page.actionsFor, selection: selecting ? selection : null, pageRows: page.pageRows, canView: page.canView })}
        data={page.pageRows}
        isLoading={reports.isLoading}
        total={page.total}
        page={table.page}
        pageSize={table.pageSize}
        onPageChange={table.onPageChange}
        sortColumn={table.sortColumn}
        sortDirection={table.sortDirection}
        onSort={table.onSort}
        sortKeyFor={teamSortKey}
        search={table.search}
        onSearchChange={(value) => { table.setSearch(value); table.onPageChange(1); }}
        searchLabel="Search name, EID, reference, team or lead"
        emptyMessage={page.emptyMessage}
        rowClassName={(row) => (selecting && selection.isSelected(row.reportId) ? "bg-muted/60" : undefined)}
        toolbar={<TeamFilters status={page.status} onStatus={page.changeStatus} onRefresh={page.refresh} isRefreshing={page.isRefreshing} />}
      />

      {selecting ? (
        <TeamBulkBar
          selection={selection}
          onSign={() => dialogs.open({ kind: "sign", rows: selection.signable })}
          onCancel={() => dialogs.open({ kind: "cancel", rows: selection.cancellable })}
        />
      ) : null}
      <TeamDialogsHost dialogs={dialogs} onApplied={selection.deselect} />
    </div>
  );
}
