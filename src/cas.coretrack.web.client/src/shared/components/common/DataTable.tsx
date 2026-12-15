import type { ReactNode } from "react";
import { flexRender, getCoreRowModel, useReactTable, type ColumnDef } from "@tanstack/react-table";
import { IconArrowDown, IconArrowUp, IconSelector } from "@tabler/icons-react";
import { Button } from "@shared/components/ui/button";
import { Input } from "@shared/components/ui/input";
import { Skeleton } from "@shared/components/ui/skeleton";
import {
  Table, TableBody, TableCell, TableHead, TableHeader, TableRow,
} from "@shared/components/ui/table";

interface DataTableProps<TData> {
  columns: ColumnDef<TData, unknown>[];
  data: TData[];
  isLoading: boolean;
  /** recordsFiltered from the server — what the pager counts. */
  total: number;
  search: string;
  onSearchChange: (value: string) => void;
  /**
   * Paging, supplied together by `useDataTable` when the server pages this
   * resource. Omit all three for a resource with no table endpoint: the pager
   * hides rather than rendering a control that cannot move.
   */
  page?: number;
  pageSize?: number;
  onPageChange?: (page: number) => void;
  /**
   * Sorting, likewise server-driven. Omit for an unsorted list; a column is
   * sortable only when `sortKeyFor` returns a name the server accepts.
   */
  sortColumn?: string;
  sortDirection?: "asc" | "desc";
  onSort?: (column: string) => void;
  /** Maps a column id to the server-side sortable column name. */
  sortKeyFor?: (columnId: string) => string | undefined;
  emptyMessage?: string;
  /** Extra controls beside the search box (filters, refresh). Wraps on small screens. */
  toolbar?: ReactNode;
  /** Accessible name of the search box. Default "Search". */
  searchLabel?: string;
  /** Extra classes for a row, e.g. a tint that repeats a value shown as text in one of its cells. */
  rowClassName?: (row: TData) => string | undefined;
}

/**
 * Server-side table. It never sorts or filters rows itself — it renders the page
 * the server returned and reports intent upward, so the pager cannot disagree
 * with the row count the way a client-side table silently does.
 */
export function DataTable<TData>({
  columns, data, isLoading, total, page, pageSize,
  sortColumn, sortDirection = "asc", search, sortKeyFor,
  onSearchChange, onSort, onPageChange,
  emptyMessage = "No records found.", toolbar, searchLabel = "Search", rowClassName,
}: DataTableProps<TData>) {
  // A resource the server does not page supplies neither handler nor page size;
  // the pager is then meaningless and the row count stands on its own.
  const paged = page !== undefined && pageSize !== undefined && onPageChange !== undefined;
  // TanStack Table's useReactTable returns functions that close over internal state and
  // cannot be safely auto-memoized, so the React Compiler lint rule skips optimizing this
  // component. That is the compiler correctly declining to memoize an incompatible API,
  // not a bug to fix.
  // eslint-disable-next-line react-hooks/incompatible-library
  const table = useReactTable({ data, columns, getCoreRowModel: getCoreRowModel(), manualPagination: true, manualSorting: true, manualFiltering: true, pageCount: paged ? Math.ceil(total / pageSize) : 1 });

  const from = total === 0 || !paged ? 0 : (page - 1) * pageSize + 1;
  const to = paged ? Math.min(page * pageSize, total) : total;
  const lastPage = paged ? Math.max(1, Math.ceil(total / pageSize)) : 1;

  return (
    <div className="space-y-3">
      <div className="flex flex-wrap items-center gap-2">
        <Input
          value={search}
          onChange={(event) => onSearchChange(event.target.value)}
          placeholder="Search…"
          aria-label={searchLabel}
          className="max-w-xs"
        />
        {toolbar}
      </div>

      <div className="rounded-md border">
        <Table>
          <TableHeader>
            {table.getHeaderGroups().map((headerGroup) => (
              <TableRow key={headerGroup.id}>
                {headerGroup.headers.map((header) => {
                  // Bound here rather than read inside onClick: the closure runs after
                  // this narrowing would otherwise be lost, and a sortable header is
                  // exactly one that has both a server column name and a handler.
                  const sort = onSort;
                  const key = sort ? sortKeyFor?.(header.column.id) : undefined;
                  const active = key !== undefined && key === sortColumn;
                  return (
                    <TableHead key={header.id}>
                      {key && sort ? (
                        <button
                          type="button"
                          className="inline-flex items-center gap-1 font-medium"
                          onClick={() => sort(key)}
                        >
                          {flexRender(header.column.columnDef.header, header.getContext())}
                          {!active ? <IconSelector className="h-3.5 w-3.5 opacity-50" />
                            : sortDirection === "asc" ? <IconArrowUp className="h-3.5 w-3.5" />
                            : <IconArrowDown className="h-3.5 w-3.5" />}
                        </button>
                      ) : (
                        flexRender(header.column.columnDef.header, header.getContext())
                      )}
                    </TableHead>
                  );
                })}
              </TableRow>
            ))}
          </TableHeader>

          <TableBody>
            {isLoading ? (
              Array.from({ length: 3 }).map((_, rowIndex) => (
                <TableRow key={`skeleton-${rowIndex}`}>
                  {columns.map((_column, cellIndex) => (
                    <TableCell key={`skeleton-${rowIndex}-${cellIndex}`}>
                      <Skeleton className="h-4 w-full" />
                    </TableCell>
                  ))}
                </TableRow>
              ))
            ) : table.getRowModel().rows.length === 0 ? (
              <TableRow>
                <TableCell colSpan={columns.length} className="h-24 text-center text-muted-foreground">
                  {emptyMessage}
                </TableCell>
              </TableRow>
            ) : (
              table.getRowModel().rows.map((row) => (
                <TableRow key={row.id} className={rowClassName?.(row.original)}>
                  {row.getVisibleCells().map((cell) => (
                    <TableCell key={cell.id}>
                      {flexRender(cell.column.columnDef.cell, cell.getContext())}
                    </TableCell>
                  ))}
                </TableRow>
              ))
            )}
          </TableBody>
        </Table>
      </div>

      <div className="flex items-center justify-between text-sm text-muted-foreground">
        <span>
          {total === 0 ? "No records"
            : paged ? `Showing ${from}–${to} of ${total}`
            : `${total} ${total === 1 ? "record" : "records"}`}
        </span>
        {paged ? (
          <div className="flex items-center gap-2">
            <Button variant="outline" size="sm" disabled={page <= 1} onClick={() => onPageChange(page - 1)}>
              Previous
            </Button>
            <span className="tabular-nums">Page {page} of {lastPage}</span>
            <Button variant="outline" size="sm" disabled={page >= lastPage} onClick={() => onPageChange(page + 1)}>
              Next
            </Button>
          </div>
        ) : null}
      </div>
    </div>
  );
}
