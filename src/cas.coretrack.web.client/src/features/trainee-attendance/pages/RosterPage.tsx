import { DataTable } from "@shared/components/common/DataTable";
import { PageHeader } from "@shared/components/common/PageHeader";
import { LoadError } from "@features/scorecards/components/LoadError";
import { RosterAccessNotice } from "@features/trainee-attendance/components/roster/RosterAccessNotice";
import { RosterFilters } from "@features/trainee-attendance/components/roster/RosterFilters";
import { rosterColumns, rosterSortKey } from "@features/trainee-attendance/components/roster/rosterColumns";
import { useRosterPage } from "@features/trainee-attendance/hooks/useRosterPage";

/**
 * Roster (prototype §2): the active employees of the operations departments, from HRIS, with their Team Roster team.
 * View only. Guarded by evr.roster (Admin, OM, BPM; ruling R27); the server also requires reach All (403 otherwise).
 */
export default function RosterPage() {
  const page = useRosterPage();
  const { table, roster } = page;

  return (
    <div className="min-w-0 space-y-6">
      <PageHeader title="Roster" description="Active employees in the operations departments, from HRIS. View only." />

      <RosterAccessNotice access={page.access} />
      {roster.isError ? <LoadError error={roster.error} what="the roster" onRetry={() => void roster.refetch()} /> : null}

      {page.access.denied ? null : (
        <DataTable
          columns={rosterColumns(page.today)}
          data={page.pageRows}
          isLoading={page.isLoading}
          total={page.total}
          page={table.page}
          pageSize={table.pageSize}
          onPageChange={table.onPageChange}
          sortColumn={table.sortColumn}
          sortDirection={table.sortDirection}
          onSort={table.onSort}
          sortKeyFor={rosterSortKey}
          search={table.search}
          onSearchChange={(value) => { table.setSearch(value); table.onPageChange(1); }}
          searchLabel="Search employees by name or EID"
          emptyMessage={page.emptyMessage}
          toolbar={
            <RosterFilters
              filters={page.filters} departments={page.departments} teams={page.teams}
              onChange={page.changeFilters} onRefresh={page.refresh} isRefreshing={page.isRefreshing}
            />
          }
        />
      )}
    </div>
  );
}
