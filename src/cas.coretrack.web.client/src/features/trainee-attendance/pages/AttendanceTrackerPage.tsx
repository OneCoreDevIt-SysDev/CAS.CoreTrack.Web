import { IconPlayerPlay, IconPlus } from "@tabler/icons-react";
import { DataTable } from "@shared/components/common/DataTable";
import { PageHeader } from "@shared/components/common/PageHeader";
import { Button } from "@shared/components/ui/button";
import { LoadError } from "@features/scorecards/components/LoadError";
import { AddTraineeDialog } from "@features/trainee-attendance/components/dialogs/AddTraineeDialog";
import { RemoveTraineeDialog } from "@features/trainee-attendance/components/dialogs/RemoveTraineeDialog";
import { RunDetectionDialog } from "@features/trainee-attendance/components/dialogs/RunDetectionDialog";
import { LevelTiles } from "@features/trainee-attendance/components/tracker/LevelTiles";
import { TrackerFilters } from "@features/trainee-attendance/components/tracker/TrackerFilters";
import { trackerColumns, trackerSortKey } from "@features/trainee-attendance/components/tracker/trackerColumns";
import { useTrackerPage } from "@features/trainee-attendance/hooks/useTrackerPage";
import { useTrackerRowActions } from "@features/trainee-attendance/hooks/useTrackerRowActions";

/**
 * Attendance Tracker (prototype §2): where every trainee stands in their training window. Header actions Run
 * detection (evr.detect) and Add trainee (evr.enrol); level tiles that filter the table; the filters; the table with
 * its row menu View Trainee Detail | Remove from Tracker. Guarded by evr.view; the server scopes the rows.
 */
export default function AttendanceTrackerPage() {
  const page = useTrackerPage();
  const actionsFor = useTrackerRowActions({ canRemove: page.canAdd, onRemove: page.setRemoving });
  const { table, tracker } = page;

  return (
    <div className="min-w-0 space-y-6">
      <PageHeader
        title="Attendance Tracker"
        description="Absences, tardiness, level and attendance score for every trainee in their training window."
        action={
          page.canDetect || page.canAdd ? (
            <div className="flex flex-wrap justify-end gap-2">
              {page.canDetect ? (
                <Button variant="outline" onClick={() => page.setRunning(true)}><IconPlayerPlay aria-hidden />Run detection</Button>
              ) : null}
              {page.canAdd ? <Button onClick={() => page.setAdding(true)}><IconPlus aria-hidden />Add trainee</Button> : null}
            </div>
          ) : null
        }
      />

      <LevelTiles tiles={page.tiles} active={page.level} onSelect={page.selectLevel} isLoading={tracker.isLoading} />

      {tracker.isError ? <LoadError error={tracker.error} what="the trainees" onRetry={() => void tracker.refetch()} /> : null}

      <DataTable
        columns={trackerColumns(actionsFor)}
        data={page.pageRows}
        isLoading={tracker.isLoading}
        total={page.total}
        page={table.page}
        pageSize={table.pageSize}
        onPageChange={table.onPageChange}
        sortColumn={table.sortColumn}
        sortDirection={table.sortDirection}
        onSort={table.onSort}
        sortKeyFor={trackerSortKey}
        search={table.search}
        onSearchChange={(value) => { table.setSearch(value); table.onPageChange(1); }}
        searchLabel="Search trainees by name or EID"
        emptyMessage={tracker.data?.rows.length ? "No trainees match these filters." : "No trainees to show."}
        toolbar={
          <TrackerFilters
            filters={page.filters} departments={page.departments} teams={page.teams}
            onChange={page.changeFilters} onRefresh={page.refresh} isRefreshing={page.isRefreshing}
          />
        }
      />

      {page.adding ? <AddTraineeDialog onClose={() => page.setAdding(false)} /> : null}
      {page.running ? <RunDetectionDialog withPickers={page.canRoster} onClose={() => page.setRunning(false)} /> : null}
      <RemoveTraineeDialog trainee={page.removing} onClose={() => page.setRemoving(null)} />
    </div>
  );
}
