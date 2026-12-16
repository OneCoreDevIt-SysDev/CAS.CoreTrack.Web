import type { ReactNode } from "react";
import type { UseQueryResult } from "@tanstack/react-query";
import { DataTable } from "@shared/components/common/DataTable";
import { Tabs, TabsContent, TabsList, TabsTrigger } from "@shared/components/ui/tabs";
import { PILL_CLASS, SELECTED_CLASS } from "@shared/coretrack/lib/pill";
import { cn } from "@shared/lib/cn";
import type { ApiError } from "@shared/api/httpClient";
import { LoadError } from "@features/scorecards/components/LoadError";
import { myEvrColumns, myEvrSortKey } from "@features/trainee-attendance/components/my-evrs/myEvrColumns";
import type { MyEvrsPage } from "@features/trainee-attendance/hooks/useMyEvrsPage";
import type { MyEvrsTab } from "@features/trainee-attendance/lib/myEvrs";
import type { EvrMyReportDto } from "@features/trainee-attendance/types";

interface ListProps {
  query: UseQueryResult<EvrMyReportDto[], ApiError>;
  list: MyEvrsPage["mineList"];
  page: MyEvrsPage;
  what: string;
  showTrainee: boolean;
  emptyMessage: string;
  toolbar?: ReactNode;
}

function List({ query, list, page, what, showTrainee, emptyMessage, toolbar }: ListProps) {
  return (
    <div className="min-w-0 space-y-3">
      {query.isError ? <LoadError error={query.error} what={what} onRetry={() => void query.refetch()} /> : null}
      <DataTable
        columns={myEvrColumns(page.actionsFor, showTrainee)} data={list.pageRows} isLoading={query.isLoading} total={list.total}
        page={list.table.page} pageSize={list.table.pageSize} onPageChange={list.table.onPageChange}
        sortColumn={list.table.sortColumn} sortDirection={list.table.sortDirection} onSort={list.table.onSort}
        sortKeyFor={myEvrSortKey} search={list.table.search} onSearchChange={list.onSearch}
        searchLabel="Search reference, name or sanction"
        emptyMessage={query.isError ? `Nothing to show until ${what} load.` : emptyMessage}
        toolbar={toolbar}
      />
    </div>
  );
}

/**
 * My EVRs' two tabs (old EmployeeEvrDashboard.jsx): "My EVRs (n)", the caller's own Issued and Signed EVRs, and
 * "To sign (n)", the ones waiting on them, with "Include EVRs I already signed". The tab bar scrolls on narrow screens.
 */
export function MyEvrsTabs({ page }: { page: MyEvrsPage }) {
  const mineCount = page.mine.data?.length ?? 0;
  const toSignCount = page.toSign.data?.length ?? 0;

  return (
    <Tabs value={page.tab} onValueChange={(value) => page.setTab(value as MyEvrsTab)} className="min-w-0">
      <div className="max-w-full overflow-x-auto pb-1">
        <TabsList variant="line" className="w-max">
          <TabsTrigger value="mine" className="px-2.5">My EVRs ({mineCount})</TabsTrigger>
          <TabsTrigger value="to-sign" className="px-2.5">To sign ({toSignCount})</TabsTrigger>
        </TabsList>
      </div>

      <TabsContent value="mine" className="min-w-0 pt-3">
        <List
          query={page.mine} list={page.mineList} page={page} what="your EVRs" showTrainee={false}
          emptyMessage="You have no issued EVRs. An EVR shows here once it is issued to you."
        />
      </TabsContent>

      <TabsContent value="to-sign" className="min-w-0 pt-3">
        <List
          query={page.toSign} list={page.toSignList} page={page} what="the EVRs to sign" showTrainee
          emptyMessage={page.includeSigned ? "No EVRs name you as a signer." : "Nothing is waiting for your signature."}
          toolbar={
            <button
              type="button" className={cn(PILL_CLASS, SELECTED_CLASS)} aria-pressed={page.includeSigned}
              data-selected={page.includeSigned || undefined} onClick={page.toggleIncludeSigned}
            >
              Include EVRs I already signed
            </button>
          }
        />
      </TabsContent>
    </Tabs>
  );
}
