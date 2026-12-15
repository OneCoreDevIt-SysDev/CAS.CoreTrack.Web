import type { ReactNode } from "react";
import type { ColumnDef } from "@tanstack/react-table";
import type { UseQueryResult } from "@tanstack/react-query";
import type { ApiError } from "@shared/api/httpClient";
import { DataTable } from "@shared/components/common/DataTable";
import type { DataTableResponse } from "@shared/types/api.types";
import { LoadError } from "@features/scorecards/components/LoadError";
import { DataTabActions } from "@features/sfr3/components/data/DataTabActions";
import { Sfr3DataDialogs } from "@features/sfr3/components/imports/Sfr3DataDialogs";
import { useSfr3DataDialogs } from "@features/sfr3/hooks/useSfr3DataDialogs";
import type { Sfr3RowTable } from "@features/sfr3/hooks/useSfr3RowTable";
import { SFR3_DATA_KINDS } from "@features/sfr3/lib/dataTabs";

interface Sfr3DataTabProps<TRow> {
  rows: Sfr3RowTable;
  query: UseQueryResult<DataTableResponse<TRow>, ApiError>;
  columns: ColumnDef<TRow, unknown>[];
  sortKeys: Record<string, string>;
  /** The old toolbar's filters, beside Search. */
  filters: ReactNode;
  rowClassName?: (row: TRow) => string | undefined;
}

/**
 * One data tab (old PerformanceMetricSection / ScorecardAggregateSection): the actions, then the server-paged,
 * server-sorted table of the current imported rows (GET with a query-string DataTableRequest), then its dialogs.
 */
export function Sfr3DataTab<TRow>({ rows, query, columns, sortKeys, filters, rowClassName }: Sfr3DataTabProps<TRow>) {
  const dialogs = useSfr3DataDialogs();
  const spec = SFR3_DATA_KINDS[rows.kind];
  const { table } = rows;

  return (
    <div className="min-w-0 space-y-3">
      <DataTabActions kind={rows.kind} dialogs={dialogs} />
      {query.isError ? <LoadError error={query.error} what={`the ${spec.label} rows`} onRetry={() => void query.refetch()} /> : null}
      <DataTable
        columns={columns}
        data={query.data?.data ?? []}
        isLoading={query.isLoading}
        total={query.data?.recordsFiltered ?? 0}
        page={table.page}
        pageSize={table.pageSize}
        sortColumn={table.sortColumn}
        sortDirection={table.sortDirection}
        search={table.search}
        sortKeyFor={(columnId) => sortKeys[columnId]}
        onSearchChange={rows.changeSearch}
        onSort={table.onSort}
        onPageChange={table.onPageChange}
        searchLabel={`Search ${spec.label} rows`}
        emptyMessage={rows.filtered ? "No rows match these filters." : `No ${spec.label} rows yet. Upload the SFR3 export to add them.`}
        toolbar={filters}
        rowClassName={rowClassName}
      />
      <Sfr3DataDialogs kind={rows.kind} dialogs={dialogs} />
    </div>
  );
}
