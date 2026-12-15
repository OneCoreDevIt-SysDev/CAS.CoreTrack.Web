import { useMemo, useState } from "react";
import { useDataTable } from "@shared/hooks/useDataTable";
import {
  NO_ROW_FILTERS, SFR3_DATA_KINDS, hasRowFilters, rowFilterParams, type Sfr3RowFilters,
} from "@features/sfr3/lib/dataTabs";
import type { Sfr3RowTableRequest, Sfr3RowType } from "@features/sfr3/types";

/**
 * Paging, sorting, search and the toolbar filters of one data tab. The request travels as a query string (GET
 * api/sfr3/metrics | aggregates); a filter change goes back to page 1. Newest period first, as the server defaults.
 */
export function useSfr3RowTable(kind: Sfr3RowType) {
  const table = useDataTable({ defaultSort: SFR3_DATA_KINDS[kind].defaultSort, defaultDirection: "desc" });
  const [filters, setFilters] = useState<Sfr3RowFilters>(NO_ROW_FILTERS);

  const request = useMemo<Sfr3RowTableRequest>(
    () => ({ ...table.request, ...rowFilterParams(filters) }),
    [table.request, filters],
  );

  function changeFilters(patch: Partial<Sfr3RowFilters>) {
    setFilters((current) => ({ ...current, ...patch }));
    table.onPageChange(1);
  }

  function clearFilters() {
    setFilters(NO_ROW_FILTERS);
    table.onPageChange(1);
  }

  function changeSearch(value: string) {
    table.setSearch(value);
    table.onPageChange(1);
  }

  return { kind, table, filters, request, filtered: hasRowFilters(filters) || table.search.trim() !== "", changeFilters, clearFilters, changeSearch };
}

export type Sfr3RowTable = ReturnType<typeof useSfr3RowTable>;
