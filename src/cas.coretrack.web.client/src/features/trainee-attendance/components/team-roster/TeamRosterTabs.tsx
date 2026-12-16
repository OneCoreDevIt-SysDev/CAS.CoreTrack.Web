import { IconRefresh } from "@tabler/icons-react";
import { DataTable } from "@shared/components/common/DataTable";
import { Button } from "@shared/components/ui/button";
import { Tabs, TabsContent, TabsList, TabsTrigger } from "@shared/components/ui/tabs";
import { cn } from "@shared/lib/cn";
import type { RowAction } from "@shared/coretrack/components/RowActionsMenu";
import { LoadError } from "@features/scorecards/components/LoadError";
import { EmployeeRosterFilters } from "@features/trainee-attendance/components/team-roster/EmployeeRosterFilters";
import {
  employeeColumns, employeeSortKey, teamColumns, teamSortKey,
} from "@features/trainee-attendance/components/team-roster/teamRosterColumns";
import type { TeamRosterPage, TeamRosterTab } from "@features/trainee-attendance/hooks/useTeamRosterPage";
import type { EvrEmployeeRosterDto, EvrRosterTeamDto } from "@features/trainee-attendance/types";

interface TeamRosterTabsProps {
  page: TeamRosterPage;
  employeeActions: (row: EvrEmployeeRosterDto) => RowAction[];
  teamActions: (team: EvrRosterTeamDto) => RowAction[];
}

/**
 * The Team Roster's two tabs (old TeamRoster.jsx): Employees (n/m assigned), every operations employee with their team
 * and lead; Teams (n), with their department, default lead and member count. Both lists are filtered, sorted and paged
 * on the page. On narrow screens the tab bar scrolls sideways rather than wrapping.
 */
export function TeamRosterTabs({ page, employeeActions, teamActions }: TeamRosterTabsProps) {
  const { employees, teams } = page;
  const refresh = (
    <Button
      type="button" variant="outline" size="icon" onClick={page.refresh} disabled={page.isRefreshing}
      aria-label="Clear the filters and reload" title="Clear the filters and reload"
    >
      <IconRefresh aria-hidden className={cn(page.isRefreshing && "animate-spin")} />
    </Button>
  );
  const search = (tab: typeof employees | typeof teams) => (value: string) => { tab.table.setSearch(value); tab.table.onPageChange(1); };

  return (
    <Tabs value={page.tab} onValueChange={(value) => page.setTab(value as TeamRosterTab)} className="min-w-0">
      <div className="max-w-full overflow-x-auto pb-1">
        <TabsList variant="line" className="w-max">
          <TabsTrigger value="employees" className="px-2.5">Employees ({employees.assigned}/{employees.count} assigned)</TabsTrigger>
          <TabsTrigger value="teams" className="px-2.5">Teams ({teams.all.length})</TabsTrigger>
        </TabsList>
      </div>

      <TabsContent value="employees" className="min-w-0 space-y-3 pt-3">
        {employees.query.isError ? <LoadError error={employees.query.error} what="the employees" onRetry={() => void employees.query.refetch()} /> : null}
        <DataTable
          columns={employeeColumns(employeeActions)} data={employees.rows} isLoading={page.access.checking || employees.query.isLoading}
          total={employees.total} page={employees.table.page} pageSize={employees.table.pageSize} onPageChange={employees.table.onPageChange}
          sortColumn={employees.table.sortColumn} sortDirection={employees.table.sortDirection} onSort={employees.table.onSort}
          sortKeyFor={employeeSortKey} search={employees.table.search} onSearchChange={search(employees)}
          searchLabel="Search employee, department, team or lead" emptyMessage={employees.emptyMessage}
          toolbar={
            <EmployeeRosterFilters
              filters={employees.filters} departments={employees.departments} teams={employees.teamOptions}
              leads={employees.leads} onChange={employees.changeFilters} refresh={refresh}
            />
          }
        />
      </TabsContent>

      <TabsContent value="teams" className="min-w-0 space-y-3 pt-3">
        {teams.query.isError ? <LoadError error={teams.query.error} what="the teams" onRetry={() => void teams.query.refetch()} /> : null}
        <DataTable
          columns={teamColumns(teamActions)} data={teams.rows} isLoading={page.access.checking || teams.query.isLoading}
          total={teams.total} page={teams.table.page} pageSize={teams.table.pageSize} onPageChange={teams.table.onPageChange}
          sortColumn={teams.table.sortColumn} sortDirection={teams.table.sortDirection} onSort={teams.table.onSort}
          sortKeyFor={teamSortKey} search={teams.table.search} onSearchChange={search(teams)}
          searchLabel="Search teams" emptyMessage={teams.emptyMessage} toolbar={refresh}
        />
      </TabsContent>
    </Tabs>
  );
}
